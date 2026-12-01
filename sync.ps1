<#
.SYNOPSIS
  Sinkronizon projektin HMS mes kompjuterit personal, kompjuterit te punes dhe GitHub-it.

.DESCRIPTION
  GitHub (origin) eshte burimi i vetem i se vertetes. Cdo kompjuter:
    1. ne fillim te punes:  .\sync.ps1 start   -> merr ndryshimet e fundit nga GitHub
    2. ne fund te punes:    .\sync.ps1 save    -> ruan (commit) dhe dergon (push) ne GitHub
  .\sync.ps1 status  -> tregon sa je para/prapa GitHub-it pa ndryshuar asgje.

  Shtigjet e njohura:
    Kompjuteri personal : C:\github\hms
    Kompjuteri i punes  : E:\GITHUB\Project\HRMSH

.EXAMPLE
  .\sync.ps1 start
  .\sync.ps1 save -Message "Shto raportin e arkes"
  .\sync.ps1 save -Yes          # pa pyetje konfirmimi
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [ValidateSet('start', 'save', 'status')]
    [string]$Action = 'status',

    [string]$Message,

    [switch]$Yes
)

# 'Continue' sepse git shkruan progresin ne stderr; gabimet i kapim me $LASTEXITCODE.
$ErrorActionPreference = 'Continue'
trap { Write-Host "GABIM: $_" -ForegroundColor Red; exit 1 }

$KnownPaths = @{
    'C:\github\hms'             = 'Kompjuteri personal'
    'E:\GITHUB\Project\HRMSH'   = 'Kompjuteri i punes'
}
$ExpectedRemote = 'https://github.com/adhurim007/HMS.git'

function Invoke-Git {
    # Ekzekuton git dhe ndalon nese deshton.
    $out = & git @args 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') deshtoi:`n$($out | Out-String)"
    }
    return $out
}

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }

# --- 1. Gjej rrenjen e repos dhe kompjuterin -------------------------------
Set-Location $PSScriptRoot
$root = (Invoke-Git rev-parse --show-toplevel | Select-Object -First 1) -replace '/', '\'
$machine = $KnownPaths.Keys | Where-Object { $_ -ieq $root } | ForEach-Object { $KnownPaths[$_] }
if (-not $machine) { $machine = "Kompjuter i panjohur ($env:COMPUTERNAME)" }
Write-Host "Projekti: $root  [$machine]" -ForegroundColor DarkGray

# --- 2. Kontrolle te konfigurimit ------------------------------------------
$remote = (& git remote get-url origin 2>$null)
if (-not $remote) {
    Write-Step "Shtoj remote origin -> $ExpectedRemote"
    Invoke-Git remote add origin $ExpectedRemote | Out-Null
} elseif ($remote -notmatch 'adhurim007/HMS') {
    Write-Warning "origin tregon ne '$remote', jo ne $ExpectedRemote."
}
# Fundet e rreshtave njesoj ne te dy kompjuteret (Windows).
if ((& git config core.autocrlf) -ne 'true') { Invoke-Git config core.autocrlf true | Out-Null }
# Pull gjithmone me rebase qe historia te mbetet e paster.
Invoke-Git config pull.rebase true | Out-Null
Invoke-Git config rebase.autoStash true | Out-Null

$branch = (Invoke-Git rev-parse --abbrev-ref HEAD | Select-Object -First 1)
if ($branch -eq 'HEAD') { throw 'Je ne "detached HEAD". Kalo ne nje branch para se te sinkronizosh.' }

# Nese ka rebase/merge te pambaruar, mos vazhdo.
$gitDir = (Invoke-Git rev-parse --git-dir | Select-Object -First 1)
if ((Test-Path "$gitDir\rebase-merge") -or (Test-Path "$gitDir\rebase-apply") -or (Test-Path "$gitDir\MERGE_HEAD")) {
    throw "Ka nje rebase/merge te pambaruar. Zgjidh konfliktet, pastaj 'git rebase --continue' (ose 'git rebase --abort')."
}

function Get-Upstream {
    $u = & git rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return $u
}

function Show-AheadBehind {
    $u = Get-Upstream
    if (-not $u) {
        Write-Host "Branch-i '$branch' nuk ekziston ende ne GitHub (do krijohet me 'save')." -ForegroundColor Yellow
        return
    }
    $counts = (Invoke-Git rev-list --left-right --count "HEAD...$u" | Select-Object -First 1) -split '\s+'
    Write-Host ("Branch: {0}  |  {1} commit para GitHub-it, {2} prapa" -f $branch, $counts[0], $counts[1])
}

function Pull-Latest {
    Write-Step 'Marr ndryshimet nga GitHub (fetch)'
    Invoke-Git fetch origin --prune | Out-Null
    if (Get-Upstream) {
        Write-Step "Perditesoj '$branch' (pull --rebase)"
        $out = & git pull --rebase --autostash 2>&1
        if ($LASTEXITCODE -ne 0) {
            Write-Host ($out | Out-String) -ForegroundColor Red
            throw "Pull deshtoi (ndoshta konflikt). Zgjidh skedaret ne konflikt, 'git add <skedari>', pastaj 'git rebase --continue'."
        }
        $out | ForEach-Object { Write-Host "   $_" -ForegroundColor DarkGray }
    } elseif (& git ls-remote --heads origin $branch) {
        Write-Step "Lidh '$branch' me origin/$branch"
        Invoke-Git branch --set-upstream-to "origin/$branch" | Out-Null
        Invoke-Git pull --rebase --autostash | Out-Null
    }
}

switch ($Action) {
    'status' {
        Invoke-Git fetch origin --prune | Out-Null
        Show-AheadBehind
        & git status --short
    }

    'start' {
        Pull-Latest
        Show-AheadBehind
        Write-Host 'Gati per pune.' -ForegroundColor Green
    }

    'save' {
        $changes = & git status --porcelain
        if ($changes) {
            Write-Step 'Ndryshimet qe do ruhen:'
            & git status --short
            if (-not $Yes) {
                $answer = Read-Host 'Ti ruaj (commit) te gjitha keto? [p/J] (p = po)'
                if ($answer -notmatch '^(p|po|y|yes)$') { Write-Host 'U anulua.'; return }
            }
            if (-not $Message) {
                $Message = "WIP nga $machine - $(Get-Date -Format 'yyyy-MM-dd HH:mm')"
            }
            Invoke-Git add -A | Out-Null
            Invoke-Git commit -m $Message | Out-Null
            Write-Host "Commit: $Message" -ForegroundColor Green
        } else {
            Write-Host 'Asnje ndryshim lokal per te ruajtur.' -ForegroundColor DarkGray
        }

        Pull-Latest

        Write-Step "Dergoj '$branch' ne GitHub (push)"
        if (Get-Upstream) { Invoke-Git push | Out-Null }
        else { Invoke-Git push -u origin $branch | Out-Null }
        Show-AheadBehind
        Write-Host 'Gjithcka u sinkronizua me GitHub.' -ForegroundColor Green
    }
}
