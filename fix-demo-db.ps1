<#
.SYNOPSIS
    Corrects the database password of the online demo: writes publish\appsettings.Production.json, to be uploaded over the one on the server.
#>
param([string]$Database = 'db85898')

$ErrorActionPreference = 'Stop'
$zip = Join-Path $PSScriptRoot 'publish\hms-demo.zip'
$target = Join-Path $PSScriptRoot 'publish\appsettings.Production.json'
if (-not (Test-Path $zip)) { throw 'Mungon publish\hms-demo.zip: nisni publish-demo.ps1.' }

while ($true) {
    $s = Read-Host 'Ngjitni fjalekalimin e databazes dhe shtypni Enter (nuk shfaqet)' -AsSecureString
    $p = (New-Object System.Net.NetworkCredential('', $s)).Password.Trim()
    if ($p -match 'Password=([^;]+)') { $p = $Matches[1].Trim() }   # the whole connection string was pasted
    if ($p.Length -ge 4 -and $p -notmatch '^[*•]+$') { break }
    Write-Host '  Ky nuk eshte fjalekalimi (bosh ose yje). Kopjojeni me ikonen prane tij.' -ForegroundColor Yellow
}

$b = New-Object System.Data.SqlClient.SqlConnectionStringBuilder
$b['Data Source'] = "$Database.databaseasp.net"
$b['Initial Catalog'] = $Database
$b['User ID'] = $Database
$b['Password'] = $p
$b['Encrypt'] = $true
$b['TrustServerCertificate'] = $true
$b['MultipleActiveResultSets'] = $true

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    $entry = $archive.GetEntry('appsettings.Production.json')
    if (-not $entry) { throw 'Paketa nuk ka cilesime: nisni publish-demo.ps1 pa -SkipConfig.' }
    $reader = New-Object IO.StreamReader($entry.Open(), [Text.Encoding]::UTF8)
    $settings = $reader.ReadToEnd() | ConvertFrom-Json
    $reader.Dispose()
}
finally { $archive.Dispose() }

$settings.ConnectionStrings.DefaultConnection = $b.ConnectionString
[IO.File]::WriteAllText($target, ($settings | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
Write-Host "Gati: $target" -ForegroundColor Green
