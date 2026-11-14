<#
.SYNOPSIS
  Сборка релизных архивов Plitka Widgets.

.DESCRIPTION
  portable — всё внутри (самодостаточный .NET), ставить ничего не надо.
  lite     — маленький exe, нужен установленный .NET 10 Desktop Runtime.
  В artifacts\ кладутся папки, zip-архивы и SHA256SUMS.txt.

.EXAMPLE
  ./build/publish.ps1
  ./build/publish.ps1 -Flavor portable -Rid win-arm64
#>
[CmdletBinding()]
param(
    [ValidateSet('portable', 'lite', 'all')]
    [string]$Flavor = 'all',
    [ValidateSet('win-x64', 'win-arm64')]
    [string[]]$Rid = @('win-x64'),
    [string]$Configuration = 'Release',
    [string]$OutDir = (Join-Path $PSScriptRoot '..\artifacts'),
    [switch]$NoZip
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$project = Join-Path $root 'src\PlitkaWidgets\PlitkaWidgets.csproj'
$OutDir = [IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Force $OutDir | Out-Null

[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version

$flavors = if ($Flavor -eq 'all') { @('portable', 'lite') } else { @($Flavor) }
$produced = @()

foreach ($r in $Rid) {
    foreach ($f in $flavors) {
        $name = "PlitkaWidgets-$version-$f-$r"
        $dest = Join-Path $OutDir $name
        if (Test-Path $dest) { Remove-Item -Recurse -Force $dest }

        $selfContained = if ($f -eq 'portable') { 'true' } else { 'false' }
        Write-Host "==> $name" -ForegroundColor Cyan
        dotnet publish $project -c $Configuration -r $r --self-contained $selfContained `
            -p:PublishSingleFile=true -o $dest --nologo
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish упал ($name)" }

        Copy-Item (Join-Path $root 'LICENSE') $dest
        Copy-Item (Join-Path $root 'dist\ЧИТАЙ МЕНЯ.txt') $dest

        $exe = Get-Item (Join-Path $dest 'PlitkaWidgets.exe')
        $total = (Get-ChildItem $dest -File | Measure-Object Length -Sum).Sum
        Write-Host ("    exe {0:N1} МБ, папка {1:N1} МБ, файлов {2}" -f ($exe.Length / 1MB), ($total / 1MB), (Get-ChildItem $dest -File).Count)

        if (-not $NoZip) {
            $zip = "$dest.zip"
            if (Test-Path $zip) { Remove-Item $zip }
            Compress-Archive -Path (Join-Path $dest '*') -DestinationPath $zip -CompressionLevel Optimal
            $produced += Get-Item $zip
        }
    }
}

if ($produced.Count -gt 0) {
    $sums = $produced | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name }
    $sums | Set-Content -Encoding ascii (Join-Path $OutDir 'SHA256SUMS.txt')
    Write-Host "`nSHA256SUMS.txt:" -ForegroundColor Cyan
    $sums | ForEach-Object { Write-Host "    $_" }
}
