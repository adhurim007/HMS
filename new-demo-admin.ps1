<#
.SYNOPSIS
    Forgotten administrator password of the online demo: prepares a NEW administrator account.
    Writes publish\appsettings.Production.json, to be uploaded over the one in wwwroot; the account is created when the site restarts.
#>
param([string]$Email = 'admin@demo.hrmsh')

$ErrorActionPreference = 'Stop'
$file = Join-Path $PSScriptRoot 'publish\appsettings.Production.json'
if (-not (Test-Path $file)) { throw "Mungon $file." }

function Read-Hidden([string]$prompt) {
    $s = Read-Host $prompt -AsSecureString
    return (New-Object System.Net.NetworkCredential('', $s)).Password
}

while ($true) {
    $p = Read-Hidden "Fjalekalimi i ri per $Email (nuk shfaqet)"
    if (-not ($p.Length -ge 8 -and $p -cmatch '[A-Z]' -and $p -cmatch '[a-z]' -and $p -match '\d' -and $p -match '[^A-Za-z0-9]')) {
        Write-Host '  Duhen se paku 8 shenja: shkronje e madhe, e vogel, numer dhe simbol.' -ForegroundColor Yellow
        continue
    }
    if ((Read-Hidden 'Shkruajeni edhe nje here') -cne $p) { Write-Host '  Nuk jane te njejta, provoni perseri.' -ForegroundColor Yellow; continue }
    break
}

$settings = Get-Content $file -Raw -Encoding UTF8 | ConvertFrom-Json
$settings.Seed.AdminEmail = $Email
$settings.Seed.AdminPassword = $p
[IO.File]::WriteAllText($file, ($settings | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
Write-Host "Gati: $file" -ForegroundColor Green
