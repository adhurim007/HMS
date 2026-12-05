<#
.SYNOPSIS
    Prepares this computer to run HMS locally: user-secrets (JWT key, connection string, admin account),
    optionally the database (all migrations) and demo data.

.DESCRIPTION
    User-secrets live outside the repository (%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json), so every computer
    needs them once. Values that already exist are kept unless -Force is given.

.EXAMPLE
    .\setup-local.ps1                                   # secrets only (asks for the SQL Server instance)
    .\setup-local.ps1 -SqlInstance ".\SQLEXPRESS" -Migrate -Demo
#>
param(
    # SQL Server instance on this computer, e.g. ".\SQLEXPRESS" or "(localdb)\MSSQLLocalDB".
    [string]$SqlInstance,
    [string]$Database = "HRMSH",
    [string]$AdminEmail = "admin@hrmsh.local",
    # Create/upgrade the database with all migrations.
    [switch]$Migrate,
    # Fill an empty database with demo data (doctors, patients, visits...).
    [switch]$Demo,
    # Overwrite values that already exist.
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$api = Join-Path $PSScriptRoot 'src\HrmsH.Api'
$infra = Join-Path $PSScriptRoot 'src\HrmsH.Infrastructure'

function Get-Secrets {
    $map = @{}
    $lines = & dotnet user-secrets list --project $api 2>$null
    foreach ($l in $lines) {
        $i = $l.IndexOf(' = ')
        if ($i -gt 0) { $map[$l.Substring(0, $i)] = $l.Substring($i + 3) }
    }
    return $map
}

function Set-Secret([string]$key, [string]$value) {
    & dotnet user-secrets set $key $value --project $api | Out-Null
    Write-Host "  set $key" -ForegroundColor Green
}

function New-Password([int]$length = 14) {
    $chars = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] $length
    $rng.GetBytes($bytes)
    $core = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
    return "$core#7a"   # meets the Identity policy: upper, lower, digit, symbol
}

Write-Host "HMS local setup" -ForegroundColor Cyan
Write-Host "  secrets file: $env:APPDATA\Microsoft\UserSecrets\<UserSecretsId>\secrets.json"
$secrets = Get-Secrets

# 1. JWT signing key (64 random characters).
if ($Force -or -not $secrets.ContainsKey('Jwt:Key') -or $secrets['Jwt:Key'].Length -lt 32) {
    $bytes = New-Object byte[] 48
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    Set-Secret 'Jwt:Key' ([Convert]::ToBase64String($bytes))
} else { Write-Host "  keep Jwt:Key" }

# 2. Connection string to the local SQL Server.
if ($Force -or -not $secrets.ContainsKey('ConnectionStrings:DefaultConnection')) {
    if (-not $SqlInstance) {
        $found = Get-Service | Where-Object { $_.Name -like 'MSSQL$*' -or $_.Name -eq 'MSSQLSERVER' } |
            ForEach-Object { if ($_.Name -eq 'MSSQLSERVER') { '.' } else { '.\' + $_.Name.Substring(6) } }
        if ($found) { Write-Host "  SQL Server instances on this computer: $($found -join ', ')" }
        $SqlInstance = Read-Host "  SQL Server instance (Enter for (localdb)\MSSQLLocalDB)"
        if (-not $SqlInstance) { $SqlInstance = '(localdb)\MSSQLLocalDB' }
    }
    # "lpc:" (shared memory) works even when TCP/IP and named pipes are disabled on an Express instance.
    $server = if ($SqlInstance.StartsWith('(localdb)') -or $SqlInstance.Contains(':')) { $SqlInstance } else { "lpc:$SqlInstance" }
    Set-Secret 'ConnectionStrings:DefaultConnection' "Server=$server;Database=$Database;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
} else { Write-Host "  keep ConnectionStrings:DefaultConnection" }

# 3. Super admin created on first start, and the shared password of the demo staff accounts.
if ($Force -or -not $secrets.ContainsKey('Seed:AdminEmail')) { Set-Secret 'Seed:AdminEmail' $AdminEmail }
if ($Force -or -not $secrets.ContainsKey('Seed:AdminPassword')) {
    $pw = New-Password
    Set-Secret 'Seed:AdminPassword' $pw
    Write-Host "  admin password: $pw   (also readable later with: dotnet user-secrets list --project src/HrmsH.Api)" -ForegroundColor Yellow
}
if ($Demo -and ($Force -or -not $secrets.ContainsKey('Seed:DemoPassword'))) {
    $pw = New-Password
    Set-Secret 'Seed:DemoPassword' $pw
    Write-Host "  demo staff password: $pw" -ForegroundColor Yellow
}

# 4. Database and demo data.
if ($Migrate) {
    Write-Host "Applying migrations..." -ForegroundColor Cyan
    & dotnet ef database update --project $infra --startup-project $api
    if ($LASTEXITCODE -ne 0) { throw "Migrations failed." }
}
if ($Demo) {
    Write-Host "Loading demo data..." -ForegroundColor Cyan
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    & dotnet run --project $api --no-launch-profile -- --seed-demo
}

Write-Host "Done. Start the API from Visual Studio (profile https) or: dotnet run --project src/HrmsH.Api --launch-profile https" -ForegroundColor Cyan
