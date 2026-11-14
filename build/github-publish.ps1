<#
.SYNOPSIS
  Публикация Plitka Widgets на GitHub по токену: создать репозиторий, закоммитить, запушить, (опционально) выпустить релиз.

.DESCRIPTION
  Что делает скрипт:
    1. Проверяет токен и его права (через GET /user).
    2. Если в репо не задан автор, ставит локально (только для этого репо) имя из GitHub и
       приватный адрес вида 12345+login@users.noreply.github.com — личная почта никуда не попадает.
    3. Проверяет, что в коммит не попали личные данные (Profiles\, сертификаты, логи).
    4. Коммитит всё незакоммиченное.
    5. Создаёт репозиторий на GitHub (если его ещё нет), ставит описание и темы.
    6. Пушит main. Токен НЕ сохраняется ни в remote URL, ни в git config, ни в диспетчере учётных данных:
       он передаётся только на время push через переменные окружения процесса.
    7. С -Release ставит тег v<версия из Directory.Build.props> и пушит его, это запускает
       .github/workflows/release.yml, который соберёт архивы, SHA256SUMS и создаст GitHub Release.

  Какой токен нужен:
    * Classic (ghp_…): права «repo» и «workflow» (без «workflow» GitHub отклонит пуш файлов .github/workflows).
    * Fine-grained (github_pat_…): Repository access = All repositories (нужно для создания репо);
      Permissions → Administration: Read and write, Contents: Read and write, Workflows: Read and write,
      Metadata: Read-only.

.PARAMETER Repo
  Имя репозитория на GitHub. По умолчанию PlitkaWidgets.

.PARAMETER Owner
  Организация, если репо нужен не в личном аккаунте. По умолчанию — владелец токена.

.PARAMETER Private
  Создать приватный репозиторий (по умолчанию публичный — для open source и бесплатной подписи SignPath нужен публичный).

.PARAMETER Release
  После пуша поставить тег v<версия> и запустить сборку релиза в GitHub Actions.

.PARAMETER Token
  Токен. Если не передан — берётся из $env:GITHUB_TOKEN, иначе спрашивается скрытым вводом.

.PARAMETER Message
  Сообщение коммита.

.PARAMETER DryRun
  Только проверить локальное состояние и показать план, без сети и без коммита.

.EXAMPLE
  ./build/github-publish.ps1
  ./build/github-publish.ps1 -Release
  ./build/github-publish.ps1 -Repo plitka-widgets -Private
  $env:GITHUB_TOKEN = 'ghp_...'; ./build/github-publish.ps1 -Release
#>
#Requires -Version 7.0
[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z0-9._-]{1,100}$')]
    [string]$Repo = 'PlitkaWidgets',
    [string]$Owner = '',
    [string]$Description = 'Стеклянные плитки-папки для рабочего стола Windows: как на Android/iOS, только в винде. WPF, .NET 10.',
    [string[]]$Topics = @('windows', 'windows-11', 'desktop', 'widgets', 'wpf', 'dotnet', 'folders', 'glassmorphism'),
    [switch]$Private,
    [switch]$Release,
    [string]$Token = '',
    [string]$Message = "Plitka Widgets 2.0`n`nCo-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>",
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$api = 'https://api.github.com'

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "    $text" -ForegroundColor Green }
function Write-Note([string]$text) { Write-Host "    $text" -ForegroundColor DarkGray }

function Invoke-Git {
    # Вызов git в папке репо; падает, если git вернул ошибку.
    $out = & git -C $root @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "git $($args -join ' '):`n$($out -join "`n")" }
    return $out
}

function Test-Git {
    # Вызов git без исключения: возвращает $true, если код выхода 0.
    & git -C $root @args *> $null
    return $LASTEXITCODE -eq 0
}

# ---------- 0. Окружение ----------
if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw 'git не найден в PATH' }
if (-not (Test-Path (Join-Path $root '.git'))) {
    Write-Step 'git init'
    if (-not $DryRun) { Invoke-Git init -b main | Out-Null }
}

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | Where-Object { $_['Version'] } | Select-Object -First 1)['Version'].InnerText
$tag = "v$version"

# ---------- 1. Защита от утечки личных данных ----------
Write-Step 'Проверка, что в репо не попадут личные данные'
Invoke-Git add -A | Out-Null
$staged = @(Invoke-Git diff --cached --name-only)
$tracked = @(Invoke-Git ls-files)
$forbidden = @($staged + $tracked | Sort-Object -Unique | Where-Object {
        $_ -match '(^|/)Profiles/' -or $_ -match '\.(pfx|p12|snk|key)$' -or $_ -match '(^|/)(plitka|startup)\.log' -or
        $_ -match '(^|/)(bin|obj|artifacts)/' -or $_ -match '\.exe$'
    })
if ($forbidden.Count -gt 0) {
    Invoke-Git reset -q | Out-Null
    throw "В коммит попадают файлы, которым не место на GitHub:`n  $($forbidden -join "`n  ")`nПроверь .gitignore."
}
Write-Ok "ок, файлов к коммиту: $($staged.Count)"

if ($DryRun) {
    $hasHead = Test-Git rev-parse --verify -q HEAD
    Write-Step 'DryRun: план'
    Write-Note "коммит: $(if ($staged.Count -gt 0) { "да ($($staged.Count) файлов)" } elseif (-not $hasHead) { 'нечего коммитить' } else { 'нет изменений' })"
    Write-Note "репозиторий: $(if ($Owner) { $Owner } else { '<владелец токена>' })/$Repo, $(if ($Private) { 'приватный' } else { 'публичный' })"
    Write-Note "push: main$(if ($Release) { " + тег $tag (запустит release.yml)" })"
    return
}

# ---------- 2. Токен ----------
if (-not $Token) { $Token = $env:GITHUB_TOKEN }
if (-not $Token) {
    $secure = Read-Host 'GitHub token (ввод скрыт)' -AsSecureString
    $Token = [Net.NetworkCredential]::new('', $secure).Password
}
if (-not $Token) { throw 'Токен не задан' }

$headers = @{
    Authorization          = "Bearer $Token"
    Accept                 = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
    'User-Agent'           = 'PlitkaWidgets-publish'
}

function Invoke-GitHub([string]$Method, [string]$Path, $Body = $null) {
    $p = @{ Method = $Method; Uri = "$api$Path"; Headers = $headers }
    if ($null -ne $Body) {
        # Тело в UTF-8 байтах: кириллица в описании не ломается ни в PowerShell 7, ни в 5.1.
        $p.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5 -Compress))
        $p.ContentType = 'application/json; charset=utf-8'
    }
    Invoke-RestMethod @p
}

function Get-StatusCode($err) {
    if ($err.Exception.PSObject.Properties['Response'] -and $err.Exception.Response) { return [int]$err.Exception.Response.StatusCode }
    return 0
}

$gitEnvKeys = @('GIT_CONFIG_COUNT', 'GIT_CONFIG_KEY_0', 'GIT_CONFIG_VALUE_0', 'GIT_CONFIG_KEY_1', 'GIT_CONFIG_VALUE_1', 'GIT_TERMINAL_PROMPT')

try {
    # ---------- 3. Кто владелец токена ----------
    Write-Step 'Проверка токена'
    try {
        $resp = Invoke-WebRequest -Uri "$api/user" -Headers $headers -UseBasicParsing
    }
    catch {
        $code = Get-StatusCode $_
        if ($code -eq 401) { throw 'GitHub не принял токен (401 Bad credentials): опечатка, истёк срок или токен отозван.' }
        if ($code -eq 403) { throw 'GitHub отказал (403): у токена нет доступа к API или сработал лимит запросов.' }
        throw
    }
    $me = $resp.Content | ConvertFrom-Json
    Write-Ok "токен принадлежит $($me.login)"

    $scopesHeader = $resp.Headers['X-OAuth-Scopes']
    if ($scopesHeader) {
        $scopes = (@($scopesHeader) -join ',').Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ }
        Write-Note "права classic-токена: $($scopes -join ', ')"
        if ($scopes -notcontains 'repo' -and $scopes -notcontains 'public_repo') { throw 'У токена нет права «repo» (или «public_repo»)' }
        if ($Private -and $scopes -notcontains 'repo') { throw 'Для приватного репо нужно право «repo», а не только «public_repo»' }
        if ($scopes -notcontains 'workflow') { throw 'У токена нет права «workflow»: GitHub не примет пуш файлов .github/workflows' }
    }
    else {
        Write-Note 'fine-grained токен: права проверятся при создании репо и пуше'
    }

    $targetOwner = if ($Owner) { $Owner } else { $me.login }

    # ---------- 4. Автор коммитов ----------
    # Если автор не задан ни глобально, ни в репо — берём имя из GitHub и приватный noreply-адрес.
    $curName = (& git -C $root config user.name) 2>$null
    $curMail = (& git -C $root config user.email) 2>$null
    if (-not $curName -or -not $curMail) {
        $curName = if ($me.name) { $me.name } else { $me.login }
        $curMail = "$($me.id)+$($me.login)@users.noreply.github.com"
        Invoke-Git config --local user.name $curName | Out-Null
        Invoke-Git config --local user.email $curMail | Out-Null
        Write-Step 'Автор коммитов'
        Write-Ok "для этого репо: $curName <$curMail>"
    }
    else {
        Write-Note "автор коммитов: $curName <$curMail>"
    }

    # ---------- 5. Коммит ----------
    Write-Step 'Коммит'
    $hasHead = Test-Git rev-parse --verify -q HEAD
    $pending = @(Invoke-Git diff --cached --name-only)
    if ($pending.Count -gt 0) {
        $msgFile = [IO.Path]::GetTempFileName()
        try {
            [IO.File]::WriteAllText($msgFile, $Message, [Text.UTF8Encoding]::new($false))
            Invoke-Git commit -q -F $msgFile | Out-Null
        }
        finally {
            Remove-Item $msgFile -ErrorAction SilentlyContinue
        }
        Write-Ok "закоммичено файлов: $($pending.Count) — $(Invoke-Git log -1 --format='%h %s')"
    }
    elseif (-not $hasHead) {
        throw 'Нечего коммитить: репо пустой'
    }
    else {
        Write-Note "изменений нет, HEAD = $(Invoke-Git log -1 --format='%h %s')"
    }
    Invoke-Git branch -M main | Out-Null

    # ---------- 6. Репозиторий на GitHub ----------
    Write-Step "Репозиторий $targetOwner/$Repo"
    $remoteRepo = $null
    try {
        $remoteRepo = Invoke-GitHub GET "/repos/$targetOwner/$Repo"
        Write-Note "уже существует: $($remoteRepo.html_url)"
    }
    catch {
        if ((Get-StatusCode $_) -ne 404) { throw }
    }

    if (-not $remoteRepo) {
        $body = @{
            name          = $Repo
            description   = $Description
            private       = [bool]$Private
            has_wiki      = $false
            has_projects  = $false
            auto_init     = $false
        }
        $path = if ($Owner -and $Owner -ne $me.login) { "/orgs/$Owner/repos" } else { '/user/repos' }
        $remoteRepo = Invoke-GitHub POST $path $body
        Write-Ok "создан: $($remoteRepo.html_url)"
    }

    try {
        Invoke-GitHub PUT "/repos/$targetOwner/$Repo/topics" @{ names = $Topics } | Out-Null
        Write-Note "темы: $($Topics -join ', ')"
    }
    catch {
        Write-Warning "Темы не выставились: $($_.Exception.Message)"
    }

    if (-not $Private) {
        try {
            # Приватные сообщения об уязвимостях (на них ссылается SECURITY.md).
            Invoke-GitHub PUT "/repos/$targetOwner/$Repo/private-vulnerability-reporting" | Out-Null
        }
        catch {
            Write-Note 'приватные отчёты об уязвимостях не включились — можно включить в Settings → Security'
        }
    }

    # ---------- 7. Push ----------
    Write-Step 'Push'
    $url = "https://github.com/$targetOwner/$Repo.git"
    if (Test-Git remote get-url origin) { Invoke-Git remote set-url origin $url | Out-Null }
    else { Invoke-Git remote add origin $url | Out-Null }

    # Токен живёт только в окружении этого процесса на время push; credential helper отключён,
    # поэтому ничего не попадает ни в .git/config, ни в диспетчер учётных данных Windows.
    $basic = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("x-access-token:$Token"))
    $env:GIT_CONFIG_COUNT = '2'
    $env:GIT_CONFIG_KEY_0 = 'http.https://github.com/.extraheader'
    $env:GIT_CONFIG_VALUE_0 = "AUTHORIZATION: basic $basic"
    $env:GIT_CONFIG_KEY_1 = 'credential.helper'
    $env:GIT_CONFIG_VALUE_1 = ''
    $env:GIT_TERMINAL_PROMPT = '0'

    Invoke-Git push -u origin main | ForEach-Object { Write-Note $_ }
    Write-Ok 'main запушен'

    if ($Release) {
        Write-Step "Релиз $tag"
        if (-not (Test-Git rev-parse -q --verify "refs/tags/$tag")) {
            Invoke-Git tag -a $tag -m "Plitka Widgets $version" | Out-Null
        }
        Invoke-Git push origin "refs/tags/$tag" | ForEach-Object { Write-Note $_ }
        Write-Ok "тег $tag запушен — сборка релиза: https://github.com/$targetOwner/$Repo/actions"
        if ($Private) {
            Write-Note 'в приватном репо аттестация сборки пропускается (она доступна только публичным репо на бесплатном плане)'
        }
    }

    Write-Host ''
    Write-Host "Готово: https://github.com/$targetOwner/$Repo" -ForegroundColor Green
}
finally {
    foreach ($k in $gitEnvKeys) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue }
    $Token = $null
    $headers = $null
    $basic = $null
}
