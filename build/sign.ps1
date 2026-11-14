<#
.SYNOPSIS
  Подпись PlitkaWidgets.exe доверенным сертификатом (Certum OSS, свой OV/EV и т.п.) с меткой времени RFC 3161.

.DESCRIPTION
  Сертификат берётся из хранилища текущего пользователя по отпечатку (в том числе со смарт-карты/токена).
  Самоподписанный сертификат здесь сознательно не поддерживается: для других компьютеров он бесполезен
  (см. docs/ANTIVIRUS.md).

.EXAMPLE
  ./build/sign.ps1 -Thumbprint 0123456789ABCDEF0123456789ABCDEF01234567
  ./build/sign.ps1 -Thumbprint ... -Path artifacts\PlitkaWidgets-2.0.0-portable-win-x64\PlitkaWidgets.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9A-Fa-f]{40}$')]
    [string]$Thumbprint,
    [string[]]$Path = (Get-ChildItem (Join-Path $PSScriptRoot '..\artifacts') -Recurse -Filter 'PlitkaWidgets.exe' -ErrorAction SilentlyContinue).FullName,
    [string]$TimestampUrl = 'http://time.certum.pl',
    [string]$Description = 'Plitka Widgets',
    [string]$Url = ''
)

$ErrorActionPreference = 'Stop'
if (-not $Path) { throw 'Нечего подписывать: сначала ./build/publish.ps1' }

$cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Thumbprint -eq $Thumbprint.ToUpperInvariant() }
if (-not $cert) { throw "Сертификат $Thumbprint не найден в Cert:\CurrentUser\My" }
if (-not ($cert.EnhancedKeyUsageList.ObjectId -contains '1.3.6.1.5.5.7.3.3')) { throw 'У сертификата нет назначения «Подписывание кода»' }

# signtool из Windows SDK (самая новая версия)
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object { [version]($_.Directory.Parent.Name) } -Descending | Select-Object -First 1
if (-not $signtool) { throw 'signtool.exe не найден: поставь Windows SDK' }

foreach ($file in $Path) {
    Write-Host "==> $file" -ForegroundColor Cyan
    $signArgs = @('sign', '/sha1', $cert.Thumbprint, '/fd', 'sha256', '/tr', $TimestampUrl, '/td', 'sha256', '/d', $Description)
    if ($Url) { $signArgs += @('/du', $Url) }
    & $signtool.FullName @signArgs $file
    if ($LASTEXITCODE -ne 0) { throw "signtool sign упал: $file" }
    & $signtool.FullName verify /pa /v $file | Select-String 'Successfully verified|Signing Certificate Chain|Issued to'
}
