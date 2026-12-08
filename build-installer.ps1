<#
.SYNOPSIS
  Build the WHDM Windows installer (Setup.exe) with Forge.

.DESCRIPTION
  Publishes the app with build.ps1 (unless -SkipBuild), checks that every version
  location agrees with the published binary, validates forge.toml and stamps the
  payload into dist/installer/WHDM-Setup-<version>.exe.

  Forge is the sibling ../Forge project; build it first with 'gobake build' there.

.EXAMPLE
  .\build-installer.ps1
  .\build-installer.ps1 -SkipBuild
#>
param(
  [string]$Rid      = "win-x64",
  [string]$Config   = "Release",
  [string]$ForgeDir = "..\Forge",
  [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

if (-not (Test-Path $ForgeDir)) { throw "Forge not found at $ForgeDir. Clone fezcode/Forge next to this repository." }
$forgeRoot = Resolve-Path $ForgeDir
$forge     = Join-Path $forgeRoot "build\forge.exe"
$outDir    = Join-Path $PSScriptRoot "dist\installer"

# 1. Publish.
if (-not $SkipBuild) {
    Write-Host "[1/4] Publishing WHDM ($Rid, $Config)..." -ForegroundColor Cyan
    & (Join-Path $PSScriptRoot "build.ps1") -Rid $Rid -Config $Config
    if ($LASTEXITCODE -ne 0) { throw "build.ps1 failed (exit $LASTEXITCODE)" }
} else {
    Write-Host "[1/4] Skipping publish (-SkipBuild)" -ForegroundColor DarkGray
}

# 2. The installer must not advertise one version and install another: check the
# published binary as well as the source files.
Write-Host "`n[2/4] Checking versions..." -ForegroundColor Cyan
& (Join-Path $PSScriptRoot "version.ps1") -RequireBuild -Rid $Rid
if ($LASTEXITCODE -ne 0) {
    throw "Version mismatch. If only dist/$Rid disagrees, run .\build.ps1; otherwise use .\version.ps1 -Set x.y.z"
}

# 3. Forge 2 toolkit.
Write-Host "`n[3/4] Checking Forge..." -ForegroundColor Cyan
foreach ($relative in @('build/forge.exe', 'build/stub.exe', 'build/wizard/Forge.Wizard.exe', 'build/wizard/libSkiaSharp.dll', 'build/wizard/libHarfBuzzSharp.dll')) {
    $required = Join-Path $forgeRoot $relative
    if (-not (Test-Path -LiteralPath $required)) { throw "Missing $required. Run 'gobake build' in $forgeRoot first." }
}

# forge.exe is a GUI-subsystem binary: PowerShell's call operator neither waits for it nor
# sets $LASTEXITCODE, so a real failure would read as success. Start-Process -Wait does both.
function Invoke-Forge {
    param([string[]]$ForgeArgs)
    $p = Start-Process -FilePath $forge -ArgumentList $ForgeArgs -Wait -PassThru -NoNewWindow
    if ($p.ExitCode -ne 0) { throw "forge $($ForgeArgs -join ' ') failed (exit $($p.ExitCode))" }
}

Invoke-Forge @("--version")

# 4. Validate, then build.
Write-Host "`n[4/4] Building Setup.exe..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
Invoke-Forge @("validate", "forge.toml")
Invoke-Forge @("build", "--out", $outDir)

$setup = Get-ChildItem $outDir -Filter "WHDM-Setup-*.exe" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $setup) { throw "Setup.exe not found in $outDir after the build." }

# A console-subsystem Setup flashes a terminal window at users.
$bytes    = [System.IO.File]::ReadAllBytes($setup.FullName)
$peOffset = [BitConverter]::ToInt32($bytes, 0x3C)
$subsys   = [BitConverter]::ToUInt16($bytes, $peOffset + 24 + 68)
$subName  = switch ($subsys) { 2 { "GUI" } 3 { "CONSOLE" } default { "OTHER($subsys)" } }

Write-Host ""
Write-Host "Done: $($setup.FullName)" -ForegroundColor Green
Write-Host ("  size:      {0} MB" -f [math]::Round($setup.Length / 1MB, 1))
Write-Host ("  subsystem: {0}" -f $subName)
if ($subsys -ne 2) { Write-Warning "Setup is not a GUI executable; a console window will appear for users." }
