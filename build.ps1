<#
.SYNOPSIS
  Publish WHDM (WarHead Download Manager) as a self-contained Windows build into dist/<rid>,
  and pack the Firefox extension into dist/whdm-firefox.xpi.

.EXAMPLE
  .\build.ps1
  .\build.ps1 -Rid win-x64 -Config Release
#>
param(
  [string]$Rid    = "win-x64",
  [string]$Config = "Release"
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$project = Join-Path $PSScriptRoot "src\WHDM\WHDM.csproj"

# Publish cannot overwrite a running exe; it would fail part-way and leave a stale build behind.
$running = Get-Process -Name WHDM -ErrorAction SilentlyContinue |
           Where-Object { $_.Path -and $_.Path.StartsWith($PSScriptRoot, [StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    Write-Host "Stopping $(@($running).Count) WHDM instance(s) running from this repository..." -ForegroundColor Yellow
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

$pubDir = Join-Path $PSScriptRoot "dist\$Rid"
if (Test-Path $pubDir) { Remove-Item $pubDir -Recurse -Force }

# WinUI 3 with a self-contained Windows App SDK cannot be single-file: keep the whole folder together.
Write-Host "Publishing WHDM for $Rid ($Config)..." -ForegroundColor Cyan
dotnet publish $project -c $Config -r $Rid --self-contained -p:PublishSingleFile=false -p:DebugType=embedded -o $pubDir --nologo
if ($LASTEXITCODE -ne 0) { Write-Host "PUBLISH FAILED" -ForegroundColor Red; exit $LASTEXITCODE }

foreach ($required in @("WHDM.exe", "WHDM.dll", "WHDM.pri", "Assets\WHDM.ico")) {
    if (-not (Test-Path (Join-Path $pubDir $required))) { throw "Publish reported success but $required is missing." }
}
if (-not (Get-ChildItem $pubDir -Recurse -Filter *.xbf)) { throw "Publish is missing the compiled XAML (*.xbf)." }

# Firefox extension: an unpacked copy next to the exe (the app's "Open extension folder" finds it),
# plus an .xpi, which must use forward-slash paths inside the zip.
$ext = Join-Path $PSScriptRoot "extension\firefox"
Copy-Item $ext (Join-Path $pubDir "extension") -Recurse
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$xpi = Join-Path $PSScriptRoot "dist\whdm-firefox.xpi"
if (Test-Path $xpi) { Remove-Item $xpi -Force }
$zip = [System.IO.Compression.ZipFile]::Open($xpi, 'Create')
try {
    Get-ChildItem $ext -Recurse -File | ForEach-Object {
        $name = $_.FullName.Substring($ext.Length + 1).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name)
    }
} finally { $zip.Dispose() }

$files = Get-ChildItem $pubDir -Recurse -File
Write-Host "`nDone." -ForegroundColor Green
Write-Host "  App:       $pubDir\WHDM.exe"
Write-Host ("  Payload:   {0} files, {1} MB" -f $files.Count, [math]::Round(($files | Measure-Object Length -Sum).Sum / 1MB, 1))
Write-Host "  Extension: $xpi"
