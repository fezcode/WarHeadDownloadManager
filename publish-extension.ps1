<#
.SYNOPSIS
  Pack the WHDM Firefox extension and publish it on addons.mozilla.org (AMO).

.DESCRIPTION
  1. Packs extension/firefox into dist/whdm-firefox-<version>.xpi (forward-slash paths).
  2. Uploads it to AMO and waits for Mozilla's automatic validation.
  3. First run: creates the listing (name and summary from the manifest and extension/listing,
     category, MIT license, icon, screenshots, notes for reviewers).
     Later runs: submits the upload as a new version with release notes.

  Listed add-ons go through Mozilla's review before they appear on AMO.

  Credentials are AMO API keys (https://addons.mozilla.org/developers/addon/api/key/): the
  "JWT issuer" and "JWT secret". They are read from AMO_JWT_ISSUER / AMO_JWT_SECRET, or asked for
  without echo. They are never written to disk or printed.

.EXAMPLE
  .\publish-extension.ps1 -DryRun          # pack and show what would be sent, no upload
  .\publish-extension.ps1                  # publish to the public listing
  .\publish-extension.ps1 -ReleaseNotes "Faster detection of music players."
#>
param(
  [ValidateSet('listed', 'unlisted')]
  [string]$Channel = 'listed',
  [string]$ReleaseNotes,
  [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.Net.Http, System.IO.Compression, System.IO.Compression.FileSystem

$api      = 'https://addons.mozilla.org/api/v5'
$extDir   = Join-Path $PSScriptRoot 'extension\firefox'
$listing  = Join-Path $PSScriptRoot 'extension\listing'
$manifest = Get-Content (Join-Path $extDir 'manifest.json') -Raw | ConvertFrom-Json
$addonId  = $manifest.browser_specific_settings.gecko.id
$version  = $manifest.version

# ---- 1. Pack ------------------------------------------------------------------------------------
$distDir = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$xpi = Join-Path $distDir "whdm-firefox-$version.xpi"
if (Test-Path $xpi) { Remove-Item $xpi -Force }
$zip = [System.IO.Compression.ZipFile]::Open($xpi, 'Create')
try {
    Get-ChildItem $extDir -Recurse -File | ForEach-Object {
        $name = $_.FullName.Substring($extDir.Length + 1).Replace('\', '/')
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name)
    }
} finally { $zip.Dispose() }
Write-Host ("Packed {0} ({1} KB), {2} {3}" -f $xpi, [math]::Round((Get-Item $xpi).Length / 1KB), $addonId, $version) -ForegroundColor Cyan

$summary     = (Get-Content (Join-Path $listing 'summary.txt') -Raw).Trim()
$description = (Get-Content (Join-Path $listing 'description.txt') -Raw).Trim()
$reviewNotes = (Get-Content (Join-Path $listing 'reviewer-notes.txt') -Raw).Trim()
if (-not $ReleaseNotes) { $ReleaseNotes = "WHDM for Firefox $version." }
$screenshots = @(Get-ChildItem (Join-Path $listing 'screenshots') -Filter *.png | Sort-Object Name)
# captions.txt: "<file>`t<caption>" per line.
$captions = @{}
foreach ($line in Get-Content (Join-Path $listing 'captions.txt')) {
    $parts = $line -split "`t", 2
    if ($parts.Count -eq 2) { $captions[$parts[0].Trim()] = $parts[1].Trim() }
}

if ($summary.Length -gt 250) { throw "summary.txt is $($summary.Length) characters; AMO allows 250." }
if ($DryRun) {
    Write-Host "DryRun: would upload to the $Channel channel." -ForegroundColor Yellow
    Write-Host "  summary:     $summary"
    Write-Host "  screenshots: $($screenshots.Name -join ', ')"
    exit 0
}

# ---- Credentials (never stored) -----------------------------------------------------------------
$issuer = $env:AMO_JWT_ISSUER
if (-not $issuer) { $issuer = (Read-Host 'AMO JWT issuer').Trim() }
$secret = $env:AMO_JWT_SECRET
if (-not $secret) {
    $secure = Read-Host 'AMO JWT secret' -AsSecureString
    $secret = [System.Net.NetworkCredential]::new('', $secure).Password.Trim()
}
if (-not $issuer -or -not $secret) { throw 'Both the JWT issuer and the JWT secret are needed.' }

function ConvertTo-Base64Url([byte[]]$bytes) { [Convert]::ToBase64String($bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_') }

# AMO wants a fresh, short-lived HS256 token on every request.
function New-AmoToken {
    $now = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $header  = ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes('{"alg":"HS256","typ":"JWT"}'))
    $payload = ConvertTo-Base64Url ([Text.Encoding]::UTF8.GetBytes((@{ iss = $issuer; jti = [guid]::NewGuid().ToString(); iat = $now; exp = $now + 60 } | ConvertTo-Json -Compress)))
    $hmac = New-Object System.Security.Cryptography.HMACSHA256 (, [Text.Encoding]::UTF8.GetBytes($secret))
    $sig = ConvertTo-Base64Url ($hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes("$header.$payload")))
    "$header.$payload.$sig"
}

$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromMinutes(5)
$http.DefaultRequestHeaders.UserAgent.ParseAdd('whdm-publish/1.0')

function Invoke-Amo {
    param([string]$Method, [string]$Path, $Json, [System.Net.Http.HttpContent]$Content, [switch]$AllowNotFound)
    $req = New-Object System.Net.Http.HttpRequestMessage ([System.Net.Http.HttpMethod]::new($Method)), "$api$Path"
    $req.Headers.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue 'JWT', (New-AmoToken)
    if ($Json) { $req.Content = New-Object System.Net.Http.StringContent (($Json | ConvertTo-Json -Depth 10 -Compress), [Text.Encoding]::UTF8, 'application/json') }
    elseif ($Content) { $req.Content = $Content }
    $res = $http.SendAsync($req).GetAwaiter().GetResult()
    $text = $res.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    if ($AllowNotFound -and [int]$res.StatusCode -eq 404) { return $null }
    if (-not $res.IsSuccessStatusCode) { throw "AMO $Method $Path failed ($([int]$res.StatusCode)): $text" }
    if ($text) { $text | ConvertFrom-Json } else { $null }
}

function New-FileContent([string]$field, [string]$path, [string]$mime, [hashtable]$fields) {
    $form = New-Object System.Net.Http.MultipartFormDataContent
    $file = New-Object System.Net.Http.ByteArrayContent (, [IO.File]::ReadAllBytes($path))
    $file.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse($mime)
    $form.Add($file, $field, [IO.Path]::GetFileName($path))
    if ($fields) { foreach ($k in $fields.Keys) { $form.Add((New-Object System.Net.Http.StringContent $fields[$k]), $k) } }
    , $form   # the comma stops PowerShell from unrolling the (enumerable) form into its parts
}

# ---- 2. Upload and validate ---------------------------------------------------------------------
Write-Host "Uploading to the $Channel channel..." -ForegroundColor Cyan
$upload = Invoke-Amo POST '/addons/upload/' -Content (New-FileContent 'upload' $xpi 'application/x-xpinstall' @{ channel = $Channel })
for ($i = 0; -not $upload.processed -and $i -lt 90; $i++) {
    Start-Sleep -Seconds 2
    $upload = Invoke-Amo GET "/addons/upload/$($upload.uuid)/"
}
if (-not $upload.processed) { throw "AMO is still validating after 3 minutes; upload $($upload.uuid). Run again later." }
$v = $upload.validation
Write-Host ("Validation: {0} errors, {1} warnings, {2} notices" -f $v.errors, $v.warnings, $v.notices)
foreach ($msg in @($v.messages)) {
    if ($msg.type -in 'error', 'warning') { Write-Host ("  {0}: {1} ({2})" -f $msg.type, $msg.message, ($msg.file -join '')) -ForegroundColor Yellow }
}
if (-not $upload.valid) { throw 'AMO rejected the package; fix the errors above.' }

# ---- 3. Create the listing, or add a version ------------------------------------------------------
$existing = Invoke-Amo GET "/addons/addon/$([uri]::EscapeDataString($addonId))/" -AllowNotFound
if (-not $existing) {
    Write-Host 'Creating the listing...' -ForegroundColor Cyan
    $addon = Invoke-Amo POST '/addons/addon/' -Json @{
        categories   = @{ firefox = @('download-management', 'photos-music-videos') }
        slug         = 'warhead-download-manager'
        summary      = @{ 'en-US' = $summary }
        description  = @{ 'en-US' = $description }
        homepage     = @{ 'en-US' = 'https://github.com/fezcode/WarHeadDownloadManager' }
        version      = @{ upload = $upload.uuid; license = 'MIT'; approval_notes = $reviewNotes; release_notes = @{ 'en-US' = $ReleaseNotes } }
    }
    $slug = $addon.slug
    # The support link and icon cannot be set while creating; set them right after.
    try { Invoke-Amo PATCH "/addons/addon/$($addon.id)/" -Json @{ support_url = @{ 'en-US' = 'https://github.com/fezcode/WarHeadDownloadManager/issues' } } | Out-Null; Write-Host '  support link set' }
    catch { Write-Warning "Support link not set: $($_.Exception.Message)" }
    $icon = Join-Path $extDir 'icons\icon-128.png'
    try { Invoke-Amo PATCH "/addons/addon/$($addon.id)/" -Content (New-FileContent 'icon' $icon 'image/png' $null) | Out-Null; Write-Host '  icon set' }
    catch { Write-Warning "Icon not set: $($_.Exception.Message)" }
    $position = 0
    foreach ($shot in $screenshots) {
        $position++
        try {
            $preview = Invoke-Amo POST "/addons/addon/$($addon.id)/previews/" -Content (New-FileContent 'image' $shot.FullName 'image/png' @{ position = "$position" })
            # Captions can only be set once the image exists.
            if ($captions[$shot.Name]) {
                Invoke-Amo PATCH "/addons/addon/$($addon.id)/previews/$($preview.id)/" -Json @{ caption = @{ 'en-US' = $captions[$shot.Name] } } | Out-Null
            }
            Write-Host "  screenshot $($shot.Name)"
        }
        catch { Write-Warning "Screenshot $($shot.Name) not added: $($_.Exception.Message)" }
    }
} else {
    Write-Host "Adding version $version to the existing listing..." -ForegroundColor Cyan
    Invoke-Amo POST "/addons/addon/$($existing.id)/versions/" -Json @{
        upload = $upload.uuid; license = 'MIT'; approval_notes = $reviewNotes; release_notes = @{ 'en-US' = $ReleaseNotes }
    } | Out-Null
    $slug = $existing.slug
}

$secret = $null
Write-Host ''
Write-Host "Submitted WHDM for Firefox $version." -ForegroundColor Green
if ($Channel -eq 'listed') {
    Write-Host "  Listing (live after Mozilla's review): https://addons.mozilla.org/firefox/addon/$slug/"
    Write-Host "  Status: https://addons.mozilla.org/developers/addon/$slug/versions"
}
