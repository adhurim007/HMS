# Puna me dy kompjuterë dhe telefon

GitHub (`https://github.com/adhurim007/HMS`) është kopja kryesore. Kompjuterët nuk lidhen drejtpërdrejt me njëri-tjetrin: secili merr ndryshimet nga GitHub dhe i dërgon ato përsëri atje.

| Pajisja | Shtegu |
|---|---|
| Kompjuteri personal | `C:\github\hms` |
| Kompjuteri i punës | `E:\GITHUB\Project\HRMSH` |
| Telefoni | GitHub Mobile + aplikacioni Claude (shih më poshtë) |

## Rregulli i artë

1. **Kur fillon punën** në cilindo kompjuter: `.\sync.ps1 start`
2. **Kur mbaron punën** (para se të largohesh nga kompjuteri): `.\sync.ps1 save -Message "çfarë bëra"`

Nëse e harron `save` në njërin kompjuter, ndryshimet mbeten vetëm atje dhe nuk do t'i shohësh në kompjuterin tjetër ose në telefon.

## Komandat

```powershell
.\sync.ps1 status                         # sa commit je para/prapa GitHub-it
.\sync.ps1 start                          # fetch + pull --rebase
.\sync.ps1 save                           # tregon ndryshimet, pyet, commit + pull + push
.\sync.ps1 save -Message "Raporti Z" -Yes # pa pyetje
```

Nëse Windows e bllokon skriptin (ExecutionPolicy), lejoje një herë për përdoruesin tënd:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

Skripti gjithashtu vendos `pull.rebase=true`, `rebase.autoStash=true` dhe `core.autocrlf=true`, që të dy kompjuterët të sillen njësoj.

## Konfigurimi një herë në kompjuterin e punës

```powershell
cd E:\GITHUB\Project\HRMSH
git remote -v                   # duhet të tregojë github.com/adhurim007/HMS.git
git fetch origin
git checkout main
git pull --rebase
.\sync.ps1 status
```

Pastaj, **një herë në çdo kompjuter**, konfigurimi lokal (user-secrets: çelësi JWT, lidhja me SQL Server-in, admini):

```powershell
.\setup-local.ps1                      # vetëm konfigurimi; pyet për instancën e SQL Server-it
.\setup-local.ps1 -Migrate -Demo       # edhe databaza me të gjitha migrimet dhe të dhënat demo
```

Pa këtë hap, API-ja ndalet me gabimin *"Jwt:Key must be configured … user-secrets file missing"*.

Nëse dosja nuk është ende repo git:

```powershell
git clone https://github.com/adhurim007/HMS.git E:\GITHUB\Project\HRMSH
```

Skedarët që nuk janë në git (p.sh. `appsettings.Development.json`, sekretet, databaza lokale) duhet të kopjohen me dorë ose të konfigurohen veç e veç në secilin kompjuter — ato nuk kalojnë përmes GitHub-it.

## Konfliktet

Nëse ke ndryshuar të njëjtin rresht në të dy kompjuterët, `start`/`save` ndalon dhe të tregon skedarët në konflikt:

1. Hap skedarët, zgjidh pjesët `<<<<<<<` / `>>>>>>>`.
2. `git add <skedari>`
3. `git rebase --continue` (ose `git rebase --abort` për t'u kthyer mbrapa)
4. `.\sync.ps1 save`

## Telefoni

- **GitHub Mobile** (Android/iOS): shiko commit-et, branch-et, pull request-et, bëj review dhe merge, menaxho issues.
- **Aplikacioni Claude** (Code):
  - *Remote Control*: sesioni i Claude Code në kompjuter (personal ose të punës) shfaqet në telefon dhe mund ta drejtosh prej andej — kompjuteri duhet të jetë i ndezur dhe aplikacioni Claude desktop i hapur.
  - *Sesione në cloud* (claude.ai/code): punojnë direkt mbi repon në GitHub pa kompjuter të ndezur; ndryshimet dalin si branch/PR që pastaj i merr në kompjuter me `.\sync.ps1 start`.
