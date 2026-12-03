# Plani i rifaktorimit: dizajni, raportet dhe modulet e reja (1.12.2026)

Kjo është analiza e gjendjes aktuale dhe plani për rifaktorimin e plotë të HMS-së. Plani mbulon:
- dizajnin modern;
- format dhe listat që punojnë në çdo pajisje;
- dashboard-et e reja;
- raportet me logo, header dhe footer;
- modulet që i mungojnë secilit rol.

Analiza bazohet në kodin e degës `feature/platform-improvements` (commit `273ded4`).

---

## 1. Gjendja aktuale: çfarë gjeta

### 1.1 Frontend-i
| Tema | Gjendja | Pasoja |
|---|---|---|
| Framework | **Angular 17**, Bootstrap 5.3, ng-bootstrap 16, tema **Velzon** (112 skedarë SCSS) | Angular 17 nuk mbështetet më (pa arnime sigurie). Pamja është ajo e paracaktuar e Velzon-it, pa identitet të vetin. |
| Madhësia | 46 faqe dhe 20 komponentë. Faqet më të mëdha (`appointments`, `visits`, `diagnostics`, `billing`, `doctors`) kanë 550–720 rreshta TS secila. | Logjika e UI-së përsëritet faqe pas faqeje. |
| Komponentë të përbashkët | Vetëm `patient-picker`, `icd10-picker` dhe grafikët. Nuk ka tabelë, fushë forme, header faqeje, "empty state", badge statusi apo dialog konfirmimi të përbashkët. | Elementet e njëjta janë kopjuar me dorë: 18 header faqesh, 49 spinner-a, 19 mesazhe "No … found", 33 badge statusi, 47 modale, 13 `confirm()` dhe 8 `alert()` të shfletuesit. |
| Telefon / tablet | 65 tabela, 56 prej tyre të mbështjella në `table-responsive` dhe me `table-nowrap`. **Vetëm 1** listë ka pamje me karta për telefon. Gjithsej janë 4 rregulla `@media`. | Në telefon listat lëvizin horizontalisht. Kolonat dhe butonat e veprimit dalin jashtë ekranit, kështu që sistemi praktikisht nuk përdoret dot në telefon. |
| Format | Format janë brenda faqes (`col-md-*`) ose në modale, dhe çdo faqe e bën ndryshe. | Mungon një model i njëjtë: validimi, butonat dhe gabimet shfaqen ndryshe nga faqja në faqe. |
| Gjuha | `TranslatePipe` ekziston, por **përdoret 0 herë**. 205 etiketa formash dhe 293 tituj kolonash janë të shkruar direkt në anglisht. Shqipja ka vetëm 96 çelësa, dhe vetëm për menunë. Skedarët `assets/i18n/*.json` janë të Velzon-it (ar, ch, de…) dhe nuk përdoren. | UI-ja është në praktikë vetëm në anglisht. |
| Dashboard-et | Janë sipas rolit (7 role), me KPI dhe grafikë SVG pa librari. | Përmbajtja është e mirë. Mungojnë dizajni, filtri i periudhës dhe kalimi nga grafiku te lista. |

### 1.2 Raportet (PDF / Excel)
- Ka **5 gjeneratorë PDF** (QuestPDF):
  - faturë, kupon, raport laboratori (`QuestPdfBillingDocumentRenderer`);
  - recetë;
  - letër daljeje;
  - porosi blerjeje;
  - qendra e raporteve (`ReportExporter`).
- **Secili e vizaton vetë header-in dhe footer-in**, me pak ndryshime mes tyre. Kodi është kopjuar 5 herë.
- **Asnjë raport nuk ka logo.** Spitali (`Hospital`) ka vetëm `Name`, `Code` dhe `Address`. Mungojnë:
  - logoja;
  - NUI/NRB;
  - telefoni, email-i dhe web-i;
  - llogaria bankare;
  - teksti i footer-it.

  Pa to, një raport nuk mund të duket profesional.
- Raporti SSRS `reports/VisitsPerDoctor.rdl` është jashtë sistemit dhe nuk përputhet me pamjen e re.

### 1.3 Backend-i (shkurt)
- Arkitektura (Clean Architecture + MediatR) është e mirë. Ka 109 teste.
- Probleme që lidhen me këtë plan:
  - **Lejet janë të shkruara në kod** (lista rolesh në `app.routes.ts` dhe në `[Authorize(Roles=…)]`). Administratori nuk mund të vendosë "kush sheh çfarë" pa programues.
  - **Stoku i farmacisë nuk ndahet sipas objektit**, sepse seritë nuk kanë `FacilityId` (shih §21.4 te raporti i 30.11).
  - **Kolona decimale pa saktësi:** `InvoiceItem.UnitCost/LineCost` dhe `PharmacyPurchaseInvoiceItem.UnitPurchasePrice/LineTotal` ruhen si `decimal(18,2)`.
  - **Licenca e MediatR 14:** në prodhim kërkon licencë komerciale (Lucky Penny Software).

---

## 2. Drejtimi i dizajnit

**Synimi:** një pamje e pastër, e qetë dhe "klinike". Duhet të lexohet shpejt dhe të funksionojë njësoj në desktop, tablet dhe telefon.

1. **Sistem dizajni i vetin ("HMS UI")** mbi Bootstrap 5, në vend të pamjes së Velzon-it:
   - *Tokens* në CSS variables: ngjyrat (primare teal/blu mjekësore, ngjyrat e statusit), hapësirat, rrezet, hijet dhe tipografia (font Inter).
   - Modaliteti i errët (dark mode) mbetet, por ndërtohet mbi të njëjtat tokens.
   - Velzon hiqet gradualisht. Ky hap ul edhe bundle-in, që sot kalon kufirin prej 800 kB.
2. **Layout i ri:**
   - **Sidebar:** grupohet sipas rolit, mund të palohet dhe ruan gjendjen.
   - **Top bar:** ka kërkimin global (Ctrl+K), zgjedhjen e objektit, njoftimet dhe profilin.
   - **Telefon:** sidebar-i bëhet "drawer" dhe shtohet një **shirit navigimi poshtë** me 4–5 veprimet kryesore të rolit (p.sh. recepsioni: Pacientët, Terminet, Radha, Arka).
   - **PWA:** sistemi instalohet në telefon si aplikacion, me ikonë dhe ekran fillestar.
3. **Rregullat e listave:**
   - **Desktop:** tabelë me renditje, filtra, zgjedhje kolonash, veprime në grup dhe eksport.
   - **Telefon:** e njëjta listë shfaqet si **karta** (emri, statusi dhe 2–3 fusha kryesore), me veprimet në menunë "⋯".
   - Kudo: pagination ose "Shfaq më shumë", skeleton gjatë ngarkimit, "empty state" me veprim, dhe filtrat e ruajtur te URL-ja.
4. **Rregullat e formave:**
   - Format hapen në **panel anësor** (drawer) në desktop dhe në **ekran të plotë** në telefon.
   - Fushat grupohen në seksione. Format e gjata ndahen në hapa (stepper).
   - Gabimi i validimit shfaqet nën fushë.
   - Butonat "Ruaj/Anulo" mbeten gjithmonë të dukshëm.
   - Nëse forma ka ndryshime të paruajtura, sistemi të pyet para se ta mbyllë.
   - `confirm()` dhe `alert()` zëvendësohen me dialog dhe njoftime (toast) të sistemit.
5. **Gjuha:** të gjitha tekstet kalojnë në çelësa përkthimi. **Shqipja bëhet gjuha kryesore**, anglishtja e dyta.

---

## 3. Rifaktorimi i frontend-it

| # | Puna | Detaje |
|---|---|---|
| F1 | **Përditësimi i Angular-it** 17 → versioni aktual i mbështetur | Hap pas hapi me `ng update` (17→18→19→…). Kalimi te `@if/@for`, signals dhe `inject()`. Duhet bërë **para** rifaktorimit, që kodi i ri të mos rishkruhet dy herë. |
| F2 | **Biblioteka e komponentëve** `shared/ui` | `hms-page-header`, `hms-data-table` (tabelë / karta automatikisht), `hms-filter-bar`, `hms-form-field`, `hms-drawer`, `hms-confirm` + `ToastService`, `hms-status-badge`, `hms-empty-state`, `hms-skeleton`, `hms-stat-card`, `hms-tabs`, `hms-stepper`, `hms-avatar`, `hms-timeline`. |
| F3 | **Layout-i i ri** | Sidebar, top bar, shiriti poshtë për telefon, PWA. Menytë mbeten dinamike nga `MenusController`. |
| F4 | **i18n** | Çelësat sq/en për të gjitha faqet, në skedarë JSON sipas modulit. Fshirja e skedarëve të Velzon-it që nuk përdoren. |
| F5 | **Migrimi faqe pas faqeje** | Sipas përdorimit: Pacientët → Terminet → Vizitat → Faturimi/Arka → Farmacia → Laboratori → Shtrimi → Admin → Raportet → Portali. Faqet mbi 500 rreshta ndahen në komponentë. |
| F6 | **Dashboard-et e reja** | Kartat KPI me trendin dhe krahasimin me periudhën e kaluar, filtri i periudhës, grafikë të njëtrajtshëm, klikimi në grafik hap listën e filtruar, dhe "puna ime sot" në krye. |

---

## 4. Raportet moderne (PDF dhe Excel)

1. **Të dhënat e markës së spitalit** (migrim i ri dhe faqe administrimi *Cilësimet e spitalit*):
   - logoja (PNG/SVG);
   - emri ligjor, NUI/NRB, adresa, telefoni, email-i, web-i;
   - llogaria bankare;
   - ngjyra kryesore;
   - teksti i footer-it.

   Mund të mbishkruhen për çdo objekt (facility).
2. **Një layout i përbashkët** `HmsDocumentLayout` për QuestPDF, të cilin e përdorin të 5 gjeneratorët:
   - **Header:** logoja majtas; emri i spitalit dhe objektit, adresa dhe kontaktet; djathtas titulli i dokumentit, numri dhe data.
   - **Shirit me të dhënat e pacientit:** emri, MRN, mosha/gjinia, sigurimi.
   - **Trupi:** tabela me rreshta të alternuar, totalet të theksuara, seksione me tituj.
   - **Footer:** të dhënat ligjore dhe bankare, "Shtypur nga X më dd.MM.yyyy HH:mm", **Faqja X nga Y**, dhe **kod QR** për verifikimin e dokumentit.
   - Vendi për nënshkrimin dhe vulën, aty ku duhet (receta, letra e daljes, raporti mjekësor).
3. **Rregullat e Excel-it:** rreshti i logos dhe titullit, periudha dhe filtrat e përdorur, kolonat me formatin e duhur dhe rreshti i totaleve.
4. **Raportet që zëvendësohen:** `VisitsPerDoctor.rdl` (SSRS) kalon te qendra e raporteve, që të gjitha raportet të kenë të njëjtën pamje.

---

## 5. Modulet e reja sipas rolit

Prioriteti: **P1** = vlerë e lartë dhe e nevojshme për përdorimin e përditshëm; **P2** = e rëndësishme; **P3** = më vonë.

### 5.1 Administratori (HospitalAdmin / Manager)
| Moduli | P | Përshkrimi |
|---|---|---|
| Cilësimet e spitalit dhe markës | **P1** | Logoja, të dhënat ligjore dhe bankare, footer-i i raporteve. Formati i numrave të faturave dhe recetave, monedha dhe TVSH. |
| Rolet dhe lejet (matrica) | **P1** | Lejet sipas modulit dhe veprimit (sheh / krijon / ndryshon / fshin / aprovon), të caktuara për rol. Zëvendësojnë rolet e shkruara në kod. |
| Orari i stafit dhe turnet | P2 | Turnet e infermierëve dhe mjekëve, pushimet, kujdestaritë dhe pamja e kalendarit. |
| Dhomat, shtretërit dhe pajisjet | P2 | Regjistri i dhomave dhe pajisjeve, statusi dhe mirëmbajtja. |
| Shabllonet e njoftimeve | P2 | Tekstet e SMS-ve dhe email-eve (rikujtim termini, rezultati gati, faturë). |
| Siguria e llogarive | P2 | Seancat aktive, hyrjet e dështuara, rivendosja e fjalëkalimit, 2FA opsionale. |
| Ditari i auditimit (i përmirësuar) | P3 | Filtrat, krahasimi "para / pas" dhe eksporti. |

### 5.2 Doktori
| Moduli | P | Përshkrimi |
|---|---|---|
| Raporti mjekësor dhe pushimi mjekësor | **P1** | Raporti mjekësor ose vërtetimi për punë/shkollë, me datat, diagnozën ICD-10 dhe PDF me nënshkrim dhe QR. |
| Referimet (letra e referimit) | **P1** | Referimi te një specialist ose institucion tjetër, me arsyen, urgjencën, ndjekjen e statusit dhe PDF. |
| Alergjitë dhe lista e problemeve (të strukturuara) | **P1** | Sot alergjitë janë tekst i lirë. Duhen kthyer në listë të strukturuar, me alarm kur përshkruhet një bar i rrezikshëm. |
| Shabllonet dhe të preferuarat | P2 | Diagnozat dhe barnat që mjeku përdor më shpesh, dhe shabllonet e anamnezës sipas departamentit. |
| Përmbledhja e pacientit në një faqe | P2 | Alergjitë, diagnozat aktive, terapia aktuale, vizitat dhe rezultatet e fundit, dhe vitalet. |
| Radiologjia / imazheria | P3 | Porositë dhe raportet e imazherisë. Moduli ishte hequr (`RemoveRadiologyModule`) dhe mund të rikthehet në formë më të thjeshtë. |

### 5.3 Infermieri
| Moduli | P | Përshkrimi |
|---|---|---|
| Triazhi në pranim | **P1** | Niveli i urgjencës (p.sh. Manchester / ESI, 1–5) që lidhet me radhën. Radha rendit sipas triazhit. |
| Detyrat e turnit dhe dorëzimi i turnit | P2 | Lista e detyrave për çdo pacient të shtruar (barnat, vitalet, kujdesi) dhe raporti i dorëzimit (SBAR). |
| Bilanci i lëngjeve | P3 | Hyrjet dhe daljet e lëngjeve për 24 orë te kartela e shtrimit. |

### 5.4 Recepsioni
| Moduli | P | Përshkrimi |
|---|---|---|
| Kalendari i termineve (drag & drop) | **P1** | Pamje ditore dhe javore sipas mjekut, me oraret e lira dhe zhvendosje me tërheqje. |
| Pacientët e dyfishtë: zbulimi dhe bashkimi | **P1** | Paralajmërim kur krijohet një pacient i ngjashëm (emri, datëlindja, telefoni) dhe bashkimi i dy kartelave. |
| Foto e pacientit dhe karta me QR | P2 | Identifikim më i shpejtë në pranim. |
| Rikujtimet me SMS | P2 | Sot rikujtimet dërgohen vetëm me email. |
| Lista e pritjes | P3 | Pacientët që presin të lirohet një orar. |

### 5.5 Farmacia
| Moduli | P | Përshkrimi |
|---|---|---|
| Stoku sipas objektit | **P1** | `FacilityId` te seritë. Pa këtë, spitalet me disa objekte nuk e dinë stokun real të secilit. |
| Inventarizimi | **P1** | Numërimi fizik, diferencat, aprovimi dhe rregullimi i stokut, me raport PDF. |
| Transferet mes objekteve | P2 | Kërkesa → dërgimi → pranimi, me gjurmimin e serive. |
| Kthimet te furnitori dhe shlyerja e të skaduarave | P2 | Arsyeja, sasia dhe vlera, me ndikim në raportin e kostos. |
| Kontrolli i alergjive dhe ndërveprimeve gjatë dhënies | P2 | Paralajmërim kur bari bie ndesh me alergjitë e pacientit ose me terapinë aktuale. |
| Skanimi i barkodit | P2 | Në shitje, pranim dhe inventarizim, edhe nga kamera e telefonit. |
| Regjistri i substancave të kontrolluara | P3 | Hyrjet dhe daljet e narkotikëve me nënshkrim. |

### 5.6 Laboratori
| Moduli | P | Përshkrimi |
|---|---|---|
| Etiketat e mostrave me barkod | **P1** | Etiketa printohet kur merret mostra, dhe mostra gjurmohet. |
| Njoftimi për vlerat kritike | P2 | Njoftim i menjëhershëm te mjeku që e ka porositur analizën. |
| Kontrolli i cilësisë (QC) | P3 | Regjistrimi i kontrolleve ditore. |

### 5.7 Financa
| Moduli | P | Përshkrimi |
|---|---|---|
| Notat e kreditit dhe rimbursimet | **P1** | Sot fatura nuk mund të korrigjohet pasi lëshohet. |
| Zbritjet me aprovim | P2 | Zbritja në përqindje ose shumë, me kufij sipas rolit dhe aprovim. |
| Shpenzimet | P2 | Kategoritë, furnitorët dhe pagesat. Bashkë me të ardhurat japin fitimin. |
| Mbyllja ditore dhe eksporti për kontabilitet | P2 | Përmbledhja e ditës dhe eksporti CSV/Excel për programin e kontabilitetit. |
| Fiskalizimi | P2 | Duhet verifikuar çfarë kërkon ligji për pajisjet fiskale për spitalet/klinikat private dhe si lidhet arka me to. |

### 5.8 Pacienti (portali)
| Moduli | P | Përshkrimi |
|---|---|---|
| Mesazhet me mjekun ose klinikën | P2 | Mesazhe të sigurta, me njoftim. |
| Anëtarët e familjes | P2 | Prindi menaxhon terminet dhe rezultatet e fëmijëve. |
| Njoftimet (email / SMS / push) | P2 | Termini u konfirmua, rezultati është gati, faturë e re. |
| Pagesat online | P3 | Pagesa e pjesës së pacientit. |

### 5.9 SuperAdmin
| Moduli | P | Përshkrimi |
|---|---|---|
| Regjistrimi i spitalit të ri (wizard) | P2 | Spitali, objekti i parë, administratori, marka dhe modulet aktive. |
| Modulet aktive sipas spitalit | P2 | Ndezja ose fikja e moduleve (p.sh. pa shtrim, pa sigurime). |
| Gjendja e sistemit | P3 | Versioni, migrimet, gabimet e fundit, hapësira. |

---

## 6. Plani sipas fazave

| Faza | Përmbajtja | Rezultati |
|---|---|---|
| **0. Themelet** | Përditësimi i Angular-it (F1), tokens dhe biblioteka `shared/ui` (F2), layout-i i ri (F3), infrastruktura i18n (F4). **Prototip vizual për aprovim** para se të prekim faqet. | Sistemi duket i ri dhe faqet e vjetra vazhdojnë të punojnë brenda layout-it të ri. |
| **1. Faqet kryesore** | Pacientët, Terminet, Vizitat, Faturimi, Arka: tabela/karta, format në drawer, shqip. | Puna e përditshme bëhet edhe nga telefoni. |
| **2. Dashboard-et** | Të 7 dashboard-et sipas rolit, me dizajnin e ri, filtrat dhe kalimin te listat. | — |
| **3. Raportet** | Cilësimet e markës, layout-i i përbashkët QuestPDF, rindërtimi i 5 gjeneratorëve, Excel-i, zëvendësimi i SSRS. | Çdo PDF me logo, header, footer, faqe X/Y dhe QR. |
| **4. Modulet P1** | Lejet, raporti mjekësor, referimet, alergjitë, triazhi, kalendari, dyfishët, stoku sipas objektit, inventarizimi, barkodi i laboratorit, notat e kreditit. | — |
| **5. Faqet e tjera dhe P2** | Farmacia, laboratori, shtrimi, admini, portali në dizajnin e ri, dhe modulet P2. | — |

**Rregullat gjatë punës:**
- Çdo fazë mbyllet me build, teste dhe kontroll vizual në desktop dhe telefon (375 px).
- Migrimet e databazës grumbullohen në skriptin `migrate-*.sql` për serverin.
- API-ja nuk niset kundër databazës së punës pa vendimin tënd.

---

## 7. Vendimet që duhen marrë

1. **Ngjyra dhe stili.** Propozimi: teal/blu mjekësore, kënde të rrumbullakosura, pamje e ajrosur. Nëse ka logo ose ngjyra të markës, ato e përcaktojnë paletën.
2. **Shqipja si gjuhë kryesore.** Duhet anglishtja si gjuhë e dytë, apo mjafton vetëm shqipja?
3. **Rendi i fazave.** Rekomandimi: Faza 0 → 1 → 3 (raportet) → 2 → 4. Raportet dalin para dashboard-eve sepse u shkojnë pacientëve dhe institucioneve.
4. **MediatR:** blerja e licencës apo kalimi te një zgjidhje pa licencë (p.sh. ndërmjetës i vogël i vetin), para prodhimit.
