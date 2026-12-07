<#
.SYNOPSIS
    Builds the online DEMO (web page + API in one site) as hms-demo.zip, ready for MonsterASP.NET or any IIS host with .NET 8.

.DESCRIPTION
    Asks for the host's SQL connection string and for two passwords; they are written only into the zip (never into git).
    On its first start the site creates its tables and, because it is a demo, invented patients.
    The zip contains passwords: do not share it, and delete it after uploading.

.EXAMPLE
    .\publish-demo.ps1
    .\publish-demo.ps1 -SkipConfig      # program update only: keeps the settings already on the server
#>
param([switch]$SkipConfig)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$out = Join-Path $root 'publish\site'
$zip = Join-Path $root 'publish\hms-demo.zip'

function Read-Hidden([string]$prompt) {
    $s = Read-Host $prompt -AsSecureString
    return (New-Object System.Net.NetworkCredential('', $s)).Password
}

function Read-NewPassword([string]$prompt) {
    while ($true) {
        $p = Read-Hidden $prompt
        if ($p.Length -ge 8 -and $p -cmatch '[A-Z]' -and $p -cmatch '[a-z]' -and $p -match '\d' -and $p -match '[^A-Za-z0-9]') { return $p }
        Write-Host '  Duhen se paku 8 shenja: shkronje e madhe, e vogel, numer dhe simbol.' -ForegroundColor Yellow
    }
}

$settings = $null
if (-not $SkipConfig) {
    Write-Host 'Te dhenat e demos (shkrimi nuk shfaqet ne ekran):' -ForegroundColor Cyan
    do { $conn = (Read-Hidden 'Connection string i databazes nga MonsterASP').Trim() } while (-not $conn)
    if ($conn -notmatch 'TrustServerCertificate') { $conn = $conn.TrimEnd(';') + ';TrustServerCertificate=True' }
    if ($conn -notmatch 'MultipleActiveResultSets') { $conn += ';MultipleActiveResultSets=True' }
    $adminEmail = Read-Host 'Emaili i administratorit (Enter = admin@demo.hrmsh)'
    if (-not $adminEmail) { $adminEmail = 'admin@demo.hrmsh' }
    $adminPassword = Read-NewPassword 'Fjalekalim i ri per administratorin'
    $demoPassword = Read-NewPassword 'Fjalekalim i ri per llogarite demo (mjeket, recepsioni...)'

    $bytes = New-Object byte[] 48
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($bytes)
    $settings = @{
        ConnectionStrings = @{ DefaultConnection = $conn }
        Jwt               = @{ Key = [Convert]::ToBase64String($bytes) }
        Reminders         = @{ Enabled = $false }   # the free plan sends no e-mail
        Seed              = @{ AdminEmail = $adminEmail; AdminPassword = $adminPassword; Demo = $true; DemoPassword = $demoPassword }
    }
}

Write-Host 'Po ndertohet faqja...' -ForegroundColor Cyan
Push-Location (Join-Path $root 'hrmsh-frontend')
try {
    if (-not (Test-Path 'node_modules')) { & npm.cmd ci; if ($LASTEXITCODE) { throw 'npm ci failed' } }
    & npx.cmd ng build --configuration production
    if ($LASTEXITCODE) { throw 'Angular build failed' }
}
finally { Pop-Location }

Write-Host 'Po ndertohet programi...' -ForegroundColor Cyan
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
& dotnet publish (Join-Path $root 'src\HrmsH.Api') -c Release -o $out -p:ServerGarbageCollection=false -p:ConcurrentGarbageCollection=false
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

# Settings of this computer never leave it.
Get-ChildItem $out -Filter 'appsettings.*.json' | Remove-Item -Force

# The host is Windows: leave out the libraries of other systems.
Get-ChildItem (Join-Path $out 'runtimes') -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -notlike 'win*' } | Remove-Item -Recurse -Force

New-Item -ItemType Directory -Force (Join-Path $out 'wwwroot') | Out-Null
Copy-Item (Join-Path $root 'hrmsh-frontend\dist\hrmsh-frontend\browser\*') (Join-Path $out 'wwwroot') -Recurse -Force

if ($settings) {
    $json = $settings | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $out 'appsettings.Production.json'), $json, (New-Object Text.UTF8Encoding $false))
}

if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
# Entry by entry, with forward slashes: Windows PowerShell's own zip writes backslashes, which some hosts unpack wrongly.
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in Get-ChildItem $out -Recurse -File) {
        $name = $f.FullName.Substring($out.Length + 1).Replace('\', '/')
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $name)
    }
}
finally { $archive.Dispose() }
Remove-Item $out -Recurse -Force

Write-Host ''
Write-Host "Gati: $zip ($([math]::Round((Get-Item $zip).Length / 1MB)) MB)" -ForegroundColor Green
if ($settings) { Write-Host 'Ky skedar permban fjalekalime: mos ia dergoni askujt dhe fshijeni pasi ta ngarkoni.' -ForegroundColor Yellow }
