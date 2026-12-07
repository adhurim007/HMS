# Raporti i përmirësimeve: HMS, 30.11.2026

Branch-i: `feature/platform-improvements`. Ndërtohet mbi `fix/security-hardening`.

## 1. Logjika e biznesit: gabimet e rregulluara

| Problemi | Çfarë ndodhte | Rregullimi |
|---|---|---|
| Nuk kishte transaksione | Shitja në farmaci e ruante faturën para se të kontrollonte stokun. Kur stoku s'mjaftonte, në DB mbetej një faturë bosh. | `TransactionBehavior` (MediatR) mbështjell çdo `*Command` në një transaksion. Nëse diçka dështon, nuk ruhet asgjë. Komandat e brendshme përdorin transaksionin e jashtëm. |
| Shiteshin barna të skaduara | `FefoStockAllocator` merrte edhe batch-et me afat të kaluar. | Merren vetëm batch-et me `ExpiryDate >= sot`. Mesazhi tregon sasinë e kërkuar dhe atë në dispozicion. |
| Pagesë më e madhe se borxhi | `AddPayment` pranonte çdo shumë. | Shuma s'mund ta kalojë `Total − Paguar`. |
| Çmimi vinte nga klienti | Te faturat, `UnitPrice` merrej nga browser-i edhe për shërbimet e katalogut. | Për shërbimet e katalogut çmimi merret nga `ServiceItem.Price`. Rreshtat me barna refuzohen, sepse duhet të kalojnë nga shitja në farmaci që zbret stokun. |
| Pjesa e doktorit llogaritej gabim | "Vizita e n-të e ditës" numërohej nga revenue shares, jo nga vizitat. Përqindja aplikohej mbi gjithë faturën, bashkë me analizat. | Renditja llogaritet nga vizitat e doktorit atë ditë. Përqindja aplikohet vetëm mbi shërbimet e vizitës. Tani merren parasysh edhe `ValidFrom`/`ValidTo`. |
| N+1 query te faturat | Bëheshin 2 query për çdo rresht. | Të gjitha rreshtat ngarkohen me një query për secilin lloj. |
| Shitja në farmaci pa njësi | Fatura dhe lëvizjet e stokut s'kishin `FacilityId`. | Vendoset njësia aktive. |
| Audit-i | `EntityId = 0` për regjistrimet e reja. Soft delete shënohej "Updated". | Log-u shkruhet pasi dihet ID-ja. Soft delete regjistrohet si "Deleted". |

## 2. Konkurrenca dhe integriteti i të dhënave

- `RowVersion` (rowversion në SQL Server) te `Invoice`, `InstallmentItem`, `StockBatch` dhe `CashRegisterSession`. Dy përdorues që ndryshojnë njëkohësisht të njëjtën faturë ose stok nuk e mbishkruajnë më njëri-tjetrin.
- `DbUpdateConcurrencyException` kthehet si **409**: "The record was changed by another user. Reload and try again."
- Versionet e EF Core u njësuan në 8.0.11 në të gjitha projektet.

## 3. Performanca

- **Indekse të reja:**
  - `Visits(FacilityId, VisitDate)`
  - `Appointments(DoctorId, ScheduledStart)`
  - `Invoices(PatientId, InvoiceDate)` dhe `Invoices(Status, InvoiceDate)`
  - `Payments(PaymentDate)`
  - `Patients(FullName)` dhe `Patients(Phone)`
  - `StockBatches(ProductId, ExpiryDate)` për FEFO
- **Kompresim** Brotli/Gzip i përgjigjeve JSON.
- **Dashboard-i** bënte 5 kërkesa HTTP që ngarkonin lista të plota. Tani bën **1 kërkesë** (`GET /api/dashboard/summary`) me agregime në SQL.
- **Komponentët e rinj** përdorin `OnPush`, signals dhe `takeUntilDestroyed`, pa memory leak.

## 4. Siguria (shtesë mbi branch-in e mëparshëm)

- Rate limiting në login: 10 prova në minutë për IP, mbi lockout-in e Identity.
- Health check: `GET /health`.
- **Guard sipas rolit në Angular.** Faqet e faturimit, farmacisë dhe administrimit nuk hapen për rolet që s'kanë qasje; përdoruesi kthehet në dashboard.
- Zona orare e klinikës konfigurohet te `App:TimeZone` (parazgjedhur `Europe/Belgrade`). "Sot" në dashboard llogaritet sipas orës lokale, jo UTC.

## 5. Module dhe funksione të reja

### 5.1 Arka (turnet e arkëtarit): `/cash-register`
- **Hapja:** arkëtari hap turnin me një shumë fillestare (float).
- **Lidhja e pagesave:** çdo pagesë e regjistruar në faturim ose te këstet lidhet automatikisht me turnin e hapur të atij përdoruesi.
- **Gjatë turnit shihen:**
  - totali i arkëtuar,
  - pagesat cash,
  - ndarja sipas metodës (Cash/Card/Transfer),
  - lista e pagesave,
  - "Pritet në arkë", d.m.th. float + cash.
- **Mbyllja:**
  - Arkëtari fut shumën e numëruar dhe sheh menjëherë nëse ka tepricë ose mungesë.
  - Diferenca dhe shënimet ruhen.
  - Raporti i turnit mund të printohet.
  - Turnin e mbyll vetëm kush e ka hapur, ose një admin.
- **Historiku:** filtrim sipas datës dhe "vetëm turnet e mia", detajet e çdo turni dhe printim.
- **API:** `GET /api/cash-register/current`, `GET /api/cash-register/sessions`, `GET /api/cash-register/sessions/{id}`, `POST /api/cash-register/open`, `POST /api/cash-register/sessions/{id}/close`.
- **Menuja:** "Cash register" / "Arka" shtohet automatikisht nga seeder-i, edhe në instalimet ekzistuese, për rolet SuperAdmin, HospitalAdmin, Manager, Finance, Reception dhe Pharmacist.

### 5.2 Dashboard-i i ri sipas rolit
- **Për të gjithë:**
  - përshëndetje dhe data,
  - butona për veprimet e shpejta,
  - terminet e sotme (në pritje / të kryera), vizitat e sotme, shkalla e paraqitjes,
  - pacientët (+ të rinjtë sot),
  - porositë e laboratorit të hapura dhe urgjente.
- **Financa / recepsioni:**
  - grafik me të ardhurat e 14 ditëve të fundit,
  - të ardhurat e sotme sipas metodës,
  - borxhi i papaguar dhe numri i faturave të papaguara,
  - njoftim nëse arkëtari s'ka turn të hapur.
- **Farmacia:** batch-et e skaduara që janë ende në stok, ato që skadojnë brenda 30 ditëve, dhe recetat që presin dhënien.
- **Doktori:** lista e termineve të tij për sot, me lidhje te kartela e pacientit.

### 5.3 Kërkimi global: Ctrl+K (ose `/`)
- Kërkon pacientët sipas emrit, MRN-së ose telefonit, dhe faturat sipas numrit (p.sh. `INV-000123` ose `123`).
- Lëvizja bëhet me shigjeta, Enter e hap rezultatin, Esc e mbyll.
- Faturat i shohin vetëm rolet e financës dhe recepsionit.

## 6. Arkitektura dhe cilësia

- **Teste:** u shtua projekti `tests/HrmsH.Application.Tests` (xUnit + EF InMemory) me **10 teste, të gjitha kalojnë**. Mbulojnë:
  - FEFO dhe barnat e skaduara,
  - pagesën mbi borxhin,
  - çmimin nga serveri,
  - refuzimin e barnave te faturat,
  - faturimin e dyfishtë dhe pjesën e doktorit,
  - Arkën: hapjen, lidhjen e pagesave, mbylljen me diferencë dhe të drejtat,
  - kontrollin e qasjes te njësitë.
- **CI:** `.github/workflows/ci.yml` bën build dhe teston backend-in dhe frontend-in në çdo push/PR.
- **`apiErrorMessage()`** në frontend: një vend i vetëm që i kthen gabimet e API-së në mesazhe të lexueshme (validim, 403, 429, rrjet).
- **Migrimi i ri:** `CashRegisterConcurrencyAndIndexes`.

## 7. Hapat për t'i vënë në punë

1. Rishiko migrimin `src/HrmsH.Infrastructure/Migrations/*_CashRegisterConcurrencyAndIndexes.cs`. API e aplikon automatikisht në startup.
2. Nise API-në dhe frontend-in. Pas startup-it, menuja "Arka" shfaqet vetë.
3. Teste manuale të rekomanduara:
   - hap një turn, regjistro një pagesë cash dhe një me kartë, mbyll turnin me numërim;
   - provo një pagesë më të madhe se borxhi (duhet të refuzohet);
   - shit një barnë që ka vetëm batch të skaduar (duhet të refuzohet).

## 8. Çfarë mbetet për fazën tjetër

- **`LaboratoryController` dhe `PrescriptionsController`** kanë ende logjikë brenda controller-it. Duhen zhvendosur te MediatR.
- **Faqet e mëdha** (appointments, visits, billing) duhen ndarë në komponentë më të vegjël.
- **PDF** për faturat, recetat dhe raportet e laboratorit (QuestPDF).
- **Module të tjera:**
  - radha dhe check-in në sallën e pritjes (SignalR),
  - rikujtime me SMS/email për terminet,
  - portali i pacientit,
  - sigurimet shëndetësore,
  - furnitorët dhe porositë e blerjes,
  - shtretërit dhe shtrimi (IPD),
  - kodet ICD-10.
- **Budget-i i bundle-it** në frontend tejkalohet me 58 kB (858 kB nga 800 kB); është vetëm paralajmërim. Mund të ulet duke hequr asset-et e Velzon që s'përdoren.

## 9. Faza 2: pacientët sipas spitalit (multi-tenant)

- **`Patient.HospitalId`** është e lidhur me `Hospitals` përmes FK-së.
- **Filtër global në `HrmsDbContext`:** `Patients`, `Visits`, `Appointments`, `Invoices`, `LaboratoryOrders` dhe `Prescriptions` filtrohen automatikisht sipas spitalit të përdoruesit. Visits, Appointments etj. filtrohen përmes spitalit të pacientit, kështu që vlen për çdo query, edhe për ato në controller.
  - **SuperAdmin** sheh të gjitha spitalet.
  - **Përdoruesi pa spital** nuk sheh asnjë të dhënë pacienti (mbyllje e sigurt).
  - Kur s'ka përdorues të loguar (startup, seeding, migrime), filtri nuk aplikohet.
- **Krijimi i pacientit:** pacienti merr spitalin e përdoruesit. Për SuperAdmin merret spitali i njësisë së zgjedhur, ose spitali i vetëm kur ka vetëm një. Përndryshe kërkohet të zgjidhet një njësi.
- **MRN** është tani unik **brenda spitalit**: `(HospitalId, MedicalRecordNumber)`. Dy spitale mund të kenë të njëjtin numër.
- **Migrimi `PatientHospitalScope` plotëson të dhënat ekzistuese:**
  1. Pacientët marrin spitalin e njësisë ku janë parë së fundmi (vizitë, termin, faturë ose porosi laboratori).
  2. Pacientët që s'janë parë asnjëherë marrin spitalin e vetëm, kur ka vetëm një.
  3. Përdoruesit pa spital marrin spitalin e njësisë së tyre, ose spitalin e vetëm. SuperAdmin-ët mbeten pa spital.
- **Teste:** u shtuan 3 teste për izolimin. Gjithsej **13 teste, të gjitha kalojnë**.

**Para nisjes:** nëse instalimi ka **më shumë se një spital**, kontrollo pacientët dhe përdoruesit që mbeten me `HospitalId IS NULL` pas migrimit dhe caktoju spitalin me dorë. Pacientët pa spital nuk i shohin përdoruesit e spitaleve, por vetëm SuperAdmin-i.

## 10. Faza 3: radha, PDF-të, validimet dhe siguria

### 10.1 Moduli i ri: Radha e pritjes (`/queue` dhe `/queue-display`)
- **Check-in:**
  - Recepsioni kërkon pacientin, zgjedh departamentin dhe prioritetin (Normal, I moshuar/me aftësi të kufizuara, Urgjent) dhe lëshon biletën, p.sh. `PED-007`.
  - Numrat rifillojnë çdo ditë, për çdo njësi dhe prefiks departamenti.
  - Bileta mund të printohet.
  - I njëjti pacient nuk mund të futet dy herë në radhë njëkohësisht.
  - Kur check-in-i bëhet nga një termin, termini kalon në "Confirmed".
- **Thirrja:** doktori ose infermierja cakton dhomën dhe shtyp "Call next patient". Thirret më parë urgjenti, pastaj i moshuari, pastaj sipas radhës së ardhjes.
- **Statuset:** Called → In service → Completed, ose No-show / Cancel / Kthim në radhë. Kalimet e palejuara refuzohen.
- **Tabela e radhës:** rifreskohet çdo 10 s dhe tregon kohën e pritjes. Pritjet mbi 30 min shënohen me të kuqe. Statistikat: në pritje, në shërbim, të shërbyer, mesatarja e pritjes.
- **Ekrani për TV-në (`/queue-display`):**
  - shfaqet në ekran të plotë;
  - tregon numrin e thirrur, dhomën, thirrjet e fundit dhe numrat në vijim;
  - ka tingull dhe njoftim me zë (shqip ose anglisht, `?lang=en`);
  - **nuk shfaq asnjëherë emrat e pacientëve**.
- **Izolimi:** biletat filtrohen sipas spitalit (filtri global) dhe njësisë aktive.
- **Menuja:** "Radha" / "Queue" shtohet automatikisht.

### 10.2 PDF: fatura dhe kupon pagese
- `GET /api/invoices/{id}/pdf` jep faturën në A4: koka e spitalit dhe njësisë, të dhënat e pacientit, rreshtat, totali, pagesat dhe borxhi.
- `GET /api/payments/{id}/receipt` jep kuponin e pagesës në A5: shuma, metoda, borxhi pas pagesës dhe vendet për nënshkrim.
- Në faqen e faturimit ka butona "Print / PDF". Pas regjistrimit të pagesës del butoni "Print receipt".
- Gabimet e pagesës (p.sh. shuma mbi borxhin) shfaqen tani në ekran. Më parë humbnin pa u parë.
- Gjenerimi bëhet me **QuestPDF** (licenca Community, falas për organizata me të ardhura nën 1 milion USD në vit).

### 10.3 Validime
- **Pacienti:**
  - formati i telefonit;
  - datëlindja jo në të ardhmen dhe jo më shumë se 130 vjet më parë;
  - MRN vetëm me shkronja, numra, `-`, `/` dhe `.`;
  - emri të paktën 2 karaktere;
  - gjatësia maksimale e alergjive, sëmundjeve kronike dhe adresës;
  - vlerat pediatrike pozitive.
- **Grupi i gjakut:** në frontend është tani listë zgjedhjeje. Vlerat e vjetra (p.sh. "0 rh+") normalizohen në "O+".
- **Terminet:** pacienti nuk mund të rezervohet dy herë në orare që mbivendosen, as te doktorë të ndryshëm.
- **Dashboard-i:** terminet e "sotme" llogariten sipas orës lokale të klinikës.

### 10.4 Siguria
- Security headers në çdo përgjigje: `X-Content-Type-Options`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`.
- Për `/api`: `Cache-Control: no-store` (të dhënat e pacientëve nuk ruhen në cache) dhe CSP e mbyllur.
- HSTS jashtë ambientit Development.

### 10.5 Teste
- **21 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - numërimin dhe prioritetin e radhës;
  - kalimet e statusit;
  - ekranin pa emra pacientësh;
  - gjenerimin e PDF-ve;
  - validimet e pacientit.

### Migrimet e reja
- `QueueTickets`. API e aplikon automatikisht në startup.

## 11. Faza 4: timeline, raporti i laboratorit, stoku minimal, rikujtimet, dark mode

### 11.1 Timeline e pacientit (tab i ri te kartela e pacientit, hapet i pari)
- **Një pamje kronologjike** me vizitat, terminet, porositë e laboratorit, recetat, faturat dhe pagesat. Ngjarjet grupohen sipas muajit dhe filtrohen sipas llojit.
- **Në krye shfaqen:**
  - alergjitë (në të kuqe),
  - numri i vizitave dhe vizita e fundit,
  - rezultatet jonormale të laboratorit,
  - borxhi i papaguar,
  - sëmundjet kronike.
- **Ngjyrat:** porositë e laboratorit me rezultate kritike shënohen me të kuqe, ato me rezultate jonormale me të verdhë.
- **Të dhënat financiare** (faturat, pagesat, borxhi) i shohin vetëm financa, recepsioni dhe adminët. Doktori sheh vetëm historinë klinike.
- **API:** `GET /api/patients/{id}/timeline`.

### 11.2 Raporti PDF i laboratorit
- `GET /api/laboratory/orders/{id}/report`. Përmban:
  - të dhënat e pacientit, mjekun referues dhe indikacionin klinik;
  - kampionin (koha e marrjes, barkodi);
  - tabelën e rezultateve, me vlerat jonormale të theksuara (↑ High, ↓ Low, ‼ Critical);
  - validimin dhe vendin për nënshkrim.
- Porositë e pavalidueshme ende dalin me shiritin **"PRELIMINARY"**.
- **Rregullim sigurie:** printimi i vjetër në faqen e laboratorit ndërtonte HTML me `document.write` nga vlera të pa-escape-uara (rrezik XSS) dhe tregonte vetëm ID-në e pacientit. U zëvendësua me PDF-në nga serveri.

### 11.3 Farmacia: niveli minimal i stokut
- **Fusha e re "Reorder level"** te produkti, me validim (≥ 0). Edhe çmimi i shitjes duhet tani të jetë ≥ 0.
- **Lista e produkteve** tregon sasinë në stok, duke llogaritur vetëm batch-et e paskaduara, dhe etiketën **"Low"** kur sasia bie në nivelin minimal ose poshtë tij.
- **Dashboard-i i farmacisë** tregon numrin e produkteve nën nivelin minimal.

### 11.4 Rikujtimet për terminet (email)
- **Puna në sfond** (`AppointmentReminderWorker`):
  - çdo 10 minuta krijon rikujtime për terminet e nesërme (në pritje ose të konfirmuara) të pacientëve që kanë email;
  - i dërgon ato përmes SMTP-së.
- **Outbox (`OutboundMessages`):** çdo mesazh ruhet para dërgimit.
  - Për një termin nuk krijohet kurrë rikujtim i dyfishtë (indeks unik).
  - Dështimet riprovohen deri në 3 herë, pastaj mesazhi shënohet "Failed" bashkë me gabimin.
  - Nëse kanali s'është i konfiguruar, mesazhi shënohet "Skipped".
- **Teksti i mesazhit** është në shqip: data, ora, mjeku, vendi dhe udhëzimi për anulim.
- **Monitorimi:** `GET /api/messages` (adminët) dhe `POST /api/messages/run-reminders` për ekzekutim manual.
- **Është i çaktivizuar si parazgjedhje**, sepse dërgon email te pacientët. Për ta aktivizuar:
  ```
  dotnet user-secrets set "Reminders:Enabled" "true" --project src/HrmsH.Api
  dotnet user-secrets set "Messaging:Smtp:Host" "smtp.example.com" --project src/HrmsH.Api
  dotnet user-secrets set "Messaging:Smtp:From" "klinika@example.com" --project src/HrmsH.Api
  dotnet user-secrets set "Messaging:Smtp:User" "..." --project src/HrmsH.Api
  dotnet user-secrets set "Messaging:Smtp:Password" "..." --project src/HrmsH.Api
  ```
- **SMS:** ndërfaqja `IMessageSender` është gati për kanalin SMS (p.sh. Infobip/Twilio); mjafton të shtohet një implementim i ri.

### 11.5 Dark mode
- **Butoni ☾/☀** në topbar e ndërron temën.
- **Ruajtja:** zgjedhja ruhet në browser. Herën e parë merret tema e sistemit operativ.

### 11.6 Teste dhe migrime
- **26 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - renditjen e timeline-it dhe fshehjen e parave për doktorin;
  - rikujtimet: vetëm një për termin, dërgimi, "Skipped", riprovat dhe "Failed";
  - PDF-në e laboratorit;
  - stokun pa batch-et e skaduara dhe etiketën "Low".
- **Migrimi i ri:** `RemindersAndReorderLevel`.


## 12. Faza 5: analiza e moduleve dhe dy module të reja klinike

### 12.1 Analiza: çfarë i mungonte sistemit
Sistemi mbulonte vetëm pacientët ambulantorë: terminet, vizitat, laboratorin, farmacinë, faturimin dhe radhën.
- **Shtrimi:** nuk kishte asgjë për pacientët e shtruar (repartet, shtretërit, pranimin, daljen).
- **Roli "Nurse":** ekzistonte, por nuk kishte pothuajse asnjë funksion klinik.
- **Shenjat vitale:** nuk regjistroheshin fare, as paralajmërimi i hershëm për përkeqësimin e pacientit.

Kandidatët e vlerësuar, sipas vlerës dhe kompleksitetit:

| Moduli | Vlera | Kompleksiteti | Vendimi |
|---|---|---|---|
| Shtrimi (reparte, shtretër, pranim/transferim/dalje) | Shumë e lartë: e kthen sistemin nga klinikë në spital | Mesatar | **U ndërtua** |
| Shenjat vitale + NEWS2 (paralajmërim i hershëm) | Shumë e lartë klinikisht; i jep punë infermierit | I ulët–mesatar | **U ndërtua** |
| Sigurimet shëndetësore / palë paguese | E lartë financiarisht | Mesatar–i lartë (rregulla sipas sigurimit) | Faza tjetër |
| Furnitorët dhe porositë e blerjes | Mesatare (plotëson farmacinë) | Mesatar | Faza tjetër |
| Kodet ICD-10 për diagnozat | Mesatare (raportim, statistika) | I ulët, por kërkon dataset-in zyrtar | Faza tjetër |
| Portali i pacientit | E lartë për marketingun | I lartë (autentikim i veçantë, siguri) | Më vonë |
| Telemedicinë | Mesatare | I lartë | Më vonë |

### 12.2 Moduli i ri: Shtrimi (`/inpatient`, menuja "Shtrimi")
- **Tabela e shtretërve:**
  - çdo repart dhe shtrat me ngjyrë sipas statusit: i lirë, i zënë, në pastrim, jashtë shërbimit;
  - te shtrati i zënë: emri i pacientit, dita e shtrimit, mjeku dhe pika e fundit NEWS2;
  - shtretërit me NEWS2 ≥ 7 pulsojnë me të kuqe, ata me 5–6 kanë kornizë të verdhë.
- **Statistika:** përqindja e zënies, të zënë, të lirë, në pastrim, jashtë shërbimit.
- **Filtra:** të gjithë, vetëm të lirët, vetëm alarmet NEWS2.
- **Pranimi:** kliko një shtrat të lirë, kërko pacientin, zgjidh mjekun, arsyen dhe diagnozën.
  - Nuk lejohet pranimi i dyfishtë i të njëjtit pacient.
  - Nuk lejohet pranimi në shtrat të zënë; kjo garantohet edhe në DB me indeks unik.
- **Transferimi:** te një shtrat i lirë, edhe në repart tjetër. Shtrati i vjetër kalon në "pastrim" dhe çdo lëvizje ruhet në historik (`BedMovements`).
- **Dalja:**
  - zgjidhet mënyra e daljes (në shtëpi, transferim në spital tjetër, me vullnetin e vet, vdekje) dhe shkruhet përmbledhja;
  - **opsionalisht krijohet automatikisht fatura e qëndrimit** (net × tarifa e repartit);
  - dalja lejohet vetëm për doktorin dhe adminët.
- **Pas pastrimit:** shtrati shënohet "gati" me një klik.
- **Menaxhimi (adminët):** krijim reparti (kodi, kati, tarifa për natë) dhe shtim shtretërish në grup (p.sh. `INT-1` … `INT-8`).
- **Izolimi:** pranimet filtrohen sipas spitalit (filtri global), dhe repartet/shtretërit kontrollohen sipas qasjes në njësi.
- **Dashboard:** njoftim me numrin e pacientëve të shtruar dhe sa prej tyre kanë NEWS2 ≥ 5 dhe kanë nevojë për vlerësim urgjent.

### 12.3 Moduli i ri: Shenjat vitale + NEWS2 (tab "Vital signs" te kartela e pacientit)
- **Formulari i regjistrimit:**
  - frymëmarrja, SpO₂, oksigjeni shtesë, temperatura, tensioni, pulsi, vetëdija (ACVPU);
  - pesha, gjatësia, BMI, dhimbja 0–10, glukoza, shënime.
- **NEWS2** (National Early Warning Score 2, Royal College of Physicians 2017):
  - llogaritet automatikisht në server;
  - në formular shihet paraprakisht ndërsa infermieri shkruan vlerat;
  - rreziku: i ulët / i ulët–mesatar (një parametër me 3) / mesatar (5–6) / i lartë (≥ 7).
- **Validimi i vlerave fiziologjike:** p.sh. temperatura 370 refuzohet si gabim shkrimi, tensioni sistolik duhet të jetë më i lartë se diastoliku, dhe matjet në të ardhmen refuzohen.
- **Lidhja me shtrimin:** matjet lidhen automatikisht me shtrimin aktual të pacientit.
- **Grafikët e trendit** për NEWS2, pulsin, tensionin, SpO₂, temperaturën dhe frymëmarrjen, plus tabela e historikut.
- **Të drejtat:** regjistrojnë doktori, infermieri dhe adminët; lexojnë të gjithë stafi.
- **Navigimi:** nga tabela e shtretërve, butoni "Patient card & vital signs" hap direkt tab-in e vitaleve.

### 12.4 Teste dhe migrime
- **44 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - NEWS2: rastet e njohura dhe kufijtë e frymëmarrjes;
  - pranimi → transferimi → dalja, me faturë për 3 net;
  - refuzimin e pranimit të dyfishtë, në shtrat të zënë dhe pa qasje në njësi;
  - tabelën e shtretërve me NEWS2;
  - BMI-në dhe lidhjen automatike me shtrimin;
  - validimin e vlerave fiziologjike;
  - izolimin mes spitaleve.
- **Migrimi i ri:** `InpatientAndVitalSigns`, me tabelat Wards, Beds, Admissions, BedMovements dhe VitalSigns.

### 12.5 Rekomandimet për fazën tjetër
1. **Sigurimet shëndetësore:** pagesa e ndarë mes pacientit dhe sigurimit, rregullat e mbulimit dhe raportet për sigurimin.
2. **Furnitorët dhe porositë e blerjes:** porosi automatike nga produktet nën nivelin minimal.
3. **Kodet ICD-10** te diagnozat e vizitave dhe të shtrimit, pastaj statistikat e sëmundshmërisë.
4. **Shtrimi:** plani i terapisë dhe administrimi i barnave te shtrati (MAR), shënimet ditore të infermierit dhe PDF-ja e letrës së daljes (Epikriza).


## 13. Faza 6: dashboard modern për secilin rol

### 13.1 Si funksionon
- **Backend:** një motor i vetëm, `GET /api/dashboard/role?role=...`. Për çdo rol kthen KPI (me krahasim me periudhën e kaluar dhe trend), grafikë dhe lista pune.
- **Lista e dashboard-eve:** `GET /api/dashboard/roles` kthen ato që përdoruesi ka të drejtë t'i hapë. Serveri refuzon një rol që përdoruesi s'e ka.
- **Ndërruesi i roleve:** përdoruesi me disa role (p.sh. SuperAdmin, ose Doctor + Nurse) i ndërron me një shirit sipër. Zgjedhja ruhet në browser.
- **Rifreskimi:** automatik çdo 2 minuta, plus butoni "Refresh".
- **Filtrat:** çdo e dhënë respekton spitalin (filtri global) dhe njësinë e zgjedhur në topbar.
- **Shkurtoret:** çdo rol ka kartat e moduleve që përdor më shpesh.

### 13.2 Përmbajtja sipas rolit

| Roli | KPI | Grafikë | Lista pune | Shkurtore |
|---|---|---|---|---|
| **Menaxhimi** | të ardhurat e muajit (+/- ndaj muajit të kaluar, trend), vizitat e muajit, pacientët e rinj, shkalla e mungesave, zënia e shtretërve | të ardhurat 30 ditë (zonë), vizitat në ditë (shtylla), rezultatet e termineve (donut), pagesat sipas metodës (donut), vizitat sipas departamentit, mjekët më aktivë | – | pacientët, shtretërit, faturimi, raportet, stafi, audit log |
| **Doktori** | terminet e mia sot, pacientët që më presin, vizitat e mia të muajit, pacientët e mi të shtruar, pjesa ime e të ardhurave | vizitat e mia në ditë, rezultatet e termineve të mia, diagnozat e mia më të shpeshta | orari im i sotëm | thirr pacientin, terminet, vizitat, recetat, laboratori, të shtruarit |
| **Infermieri** | të shtruarit, NEWS2 ≥ 5 (kritike), vëzhgimet e vonuara (> 8 orë), vitalet e sotme, salla e pritjes | pacientët sipas rrezikut NEWS2 (ngjyrat e statusit), vëzhgimet 14 ditë | lista e pacientëve sipas rrezikut (NEWS2 më i lartë i pari) | shtretërit, radha, vitalet, laboratori, terminet |
| **Recepsioni** | terminet e sotme, të vonuarit, në pritje, pacientët e rinj, pagesat e sotme | terminet sipas orës, statusi i radhës, rezervimet për 7 ditët e ardhshme | ardhjet e pritura (të vonuarit të parët) | pacient i ri, termin, check-in, faturim, arka, ekrani TV |
| **Financa** | të arkëtuarat sot dhe këtë muaj (+/-), borxhi, shkalla e arkëtimit, turnet e hapura | arkëtimet 30 ditë, sipas metodës, **borxhi sipas moshës** (0–30 / 31–60 / 61–90 / 90+ ditë, me ngjyrat e statusit), diferencat e arkës | faturat më të mëdha të papaguara | faturimi, arka, këstet, raportet, tarifat |
| **Farmacia** | shitjet sot, marzha bruto 30 ditë, recetat për t'u dhënë, produktet nën minimum, batch-et e skaduara | shitjet 30 ditë, produktet më të shitura | "porosit tani" dhe "skadojnë brenda 60 ditëve" | shitja, recetat, stoku, blerjet, produktet |
| **Laboratori** | porositë e hapura, urgjentet, të validuarat sot, koha mesatare porosi → validim, rezultatet kritike | porositë sipas fazës, porositë 14 ditë, analizat më të kërkuara | porositë urgjente | workflow-i, porositë, katalogu |

### 13.3 Grafikët (komponentë të rinj, pa librari të jashtme)
- **Pa varësi të reja:** `hms-area-chart`, `hms-bar-chart`, `hms-hbar-chart`, `hms-donut-chart` dhe `hms-sparkline` janë SVG e Angular të pastër, pa asnjë paketë npm.
- **Ngjyrat:** paleta kategorike është **validuar me skript** për daltonizëm dhe kontrast, si në temën e çelur ashtu edhe në të errët. Për dark mode ka hapa të veçantë ngjyrash, jo thjesht përmbysje.
- **Ngjyrat e statusit** (good / warning / serious / critical) përdoren vetëm për gjendje: mosha e borxhit, rreziku NEWS2, diferencat e arkës.
- **Ndërveprimi dhe aksesueshmëria:**
  - tooltip me vijë vertikale te grafiku me zonë, i navigueshëm me shigjetat e tastierës;
  - tooltip për çdo shtyllë (edhe me fokus nga tastiera);
  - donut me legjendë që tregon vlerën dhe përqindjen;
  - shiritat horizontalë me vlerën shkruar pranë.
- **Pamja tabelare:** çdo grafik kohor ka butonin "Show as table".

### 13.4 Verifikimi
- **Me të dhëna reale:** API-ja u nis me një databazë të veçantë LocalDB (`HRMSH_Preview`), e mbushur me 80 pacientë, 229 vizita, 259 termine, 10 të shtruar, 70 porosi laboratori, shitje farmacie dhe turne arke. **Të 7 dashboard-et u testuan kundër SQL Server-it**, gjë që vërteton se query-t përkthehen saktë në SQL.
- **Në browser** u kontrolluan menaxhimi, financa, farmacia dhe infermieri, në light dhe dark mode. U gjetën dhe u rregulluan:
  - totali në qendër të donut-it dilte jashtë rrethit; tani formatohet kompakt;
  - etiketat e fundit të boshtit X mbivendoseshin;
  - kartat e grafikëve në të njëjtin rresht kishin lartësi të ndryshme;
  - **në dark mode**, shiritat e roleve, shkurtoret dhe tooltip-et mbeteshin të bardha (`--vz-card-bg` nuk është i definuar në root); tani përdorin `--vz-secondary-bg`, dhe sidebar-i bëhet i errët;
  - **te recepsioni**, lista e ardhjeve fshihte pacientët e vonuar; tani ata dalin të parët.
- **Teste:** **50 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - të drejtat sipas rolit;
  - të ardhurat e muajit dhe seritë 30-ditore;
  - moshën e borxheve;
  - renditjen e pacientëve sipas rrezikut te infermieri;
  - dashboard-in e doktorit të lidhur me profilin e tij;
  - ardhjet e vonuara te recepsioni.
- **Nuk u pa vizualisht:** dashboard-et e doktorit, recepsionit dhe laboratorit (të dhënat e tyre u kontrolluan vetëm përmes API-së).


## 14. Faza 7: ICD-10, barnat e të shtruarve (MAR), shënimet e infermierit dhe Epikriza

### 14.1 Katalogu ICD-10
- **Tabela `Icd10Codes`** (Klasifikimi Ndërkombëtar i Sëmundjeve, WHO).
  - Mbushet automatikisht me **105 kodet më të përdorura** në mjekësinë familjare dhe në repartet e përgjithshme: hipertension, diabet, pneumoni, infeksione urinare, fraktura etj.
  - Adminët importojnë listën e plotë zyrtare me `POST /api/icd10/import`. Formati: "KODI;Titulli;Titulli shqip" për rresht. Kodet ekzistuese përditësohen, rreshtat e gabuar anashkalohen.
- **Kërkimi:** `GET /api/icd10?q=...` kërkon sipas kodit (`J18`) ose sipas fjalës (`pneumonia`), dhe kodet që përputhen dalin të parat.
- **Kodet te diagnozat** (opsionale, por të validuara: kodi duhet të ekzistojë në katalog):
  - diagnoza e pranimit,
  - diagnoza përfundimtare në dalje,
  - diagnoza e vizitës.
- **Zgjedhësi `hms-icd10-picker`:** kërkim i shpejtë me tastierë. Përdoret te pranimi dhe te dalja; zgjedhja e kodit plotëson tekstin e diagnozës kur ai është bosh.

### 14.2 Barnat e të shtruarve dhe administrimi i tyre (MAR)
- **Porositë e barnave** (vetëm doktori):
  - barna, doza, rruga (PO, IV, IM, SC, inhalim etj.) dhe oraret (p.sh. `06:00,14:00,22:00`, me butona të shpejtë 1×/2×/3×/4× në ditë);
  - ose PRN ("sipas nevojës"), plus udhëzimet.
- **MAR-i ditor** tregon çdo dozë me statusin e vet:
  - **e dhënë** ✓, **duhet dhënë tani** (±60 min), **e vonuar**, **e refuzuar / e mbajtur**, **e ardhshme**;
  - çdo status ka ikonë dhe orë, jo vetëm ngjyrë.
- **Regjistrimi i dozës** (infermieri ose doktori): "Given", "Refused" ose "Held", me shënim të detyrueshëm për refuzimin dhe mbajtjen.
  - Sistemi nuk lejon regjistrimin e një doze që s'është ende në kohë, të një ore që s'është në orar, apo regjistrimin e dyfishtë (garantohet edhe në DB me indeks unik).
- **Doza PRN** regjistrohet me butonin "Give dose".
- **Ndalimi i porosisë:** doktori e ndal me arsye. Në dalje, të gjitha porositë aktive mbyllen automatikisht.
- **Lundrimi:** MAR-i mund të shihet për çdo ditë (‹ ›) dhe rifreskohet çdo minutë.
- **Dashboard-i i infermierit** ka KPI-në e re "Medication doses due", që tregon edhe sa janë të vonuara.

### 14.3 Shënimet e infermierit
- **Kategoritë:** vëzhgim, kujdes, dorëzim turni, incident.
- **Të dhënat:** autori dhe ora ruhen automatikisht.
- **Kur mbyllet:** pas daljes së pacientit, shënimet nuk mund të ndryshohen më.

### 14.4 Kartela e shtrimit (`/inpatient/admissions/{id}`)
- **Hapja:** nga tabela e shtretërve, me butonin "Open inpatient record".
- **Koka:** pacienti, dita e shtrimit, reparti dhe shtrati, mjeku, alergjitë (banner i kuq), diagnoza e pranimit me kod ICD-10 dhe NEWS2-ja e fundit.
- **Tab-et:** barnat (MAR), shënimet e infermierit, shenjat vitale dhe historiku i lëvizjeve mes shtretërve.

### 14.5 Letra e daljes (Epikriza) në PDF
- **Endpoint:** `GET /api/inpatient/admissions/{id}/discharge-letter`. Para daljes letra del si **DRAFT**.
- **Përmbajtja:**
  - pacienti, alergjitë dhe të dhënat e qëndrimit;
  - diagnozat përfundimtare dhe të pranimit me kod ICD-10;
  - arsyeja e shtrimit dhe ecuria klinike;
  - **barnat gjatë qëndrimit**;
  - **rezultatet jonormale të laboratorit** gjatë qëndrimit;
  - shenjat vitale në dalje;
  - mënyra e daljes dhe **rekomandimet**;
  - vendi për nënshkrimin e mjekut.
- **Formulari i daljes** ka tani edhe diagnozën përfundimtare (me ICD-10) dhe rekomandimet.

### 14.6 Gabime të gjetura gjatë verifikimit
- **Mesazhet e gabimit nuk shfaqeshin askund në aplikacion.** `ExceptionHandlingMiddleware` e kthente JSON-in në PascalCase (`Message`, `Errors`), ndërsa frontend-i lexonte `message` / `errors`. Prandaj përdoruesi shihte vetëm "Something went wrong" në vend të mesazhit të validimit (p.sh. "Payment amount exceeds the outstanding balance"). Tani middleware përdor camelCase si pjesa tjetër e API-së. **Ky rregullim vlen për të gjitha format.**
- **Dozat e regjistruara para fillimit të porosisë** dilnin në MAR. Tani pranohet vetëm 15 minuta tolerancë.
- **Warning-u për "savepoints/MARS"** në çdo transaksion u hoq, sepse transaksioni i komandës kthehet i tëri mbrapsht në rast gabimi.

### 14.7 Verifikimi
- **Teste:** **59 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - ICD-10: kërkimin, validimin dhe importin;
  - oraret e MAR-it dhe statuset e dozave;
  - refuzimin e dozave të pakohshme dhe të dyfishta;
  - arsyen e detyrueshme për refuzimin;
  - mbylljen e porosive dhe ruajtjen e kodeve në dalje;
  - fshehjen e të dhënave të spitaleve të tjera;
  - PDF-në e Epikrizës.
- **Me SQL Server (LocalDB):** të gjitha endpoint-et u provuan me sukses: kërkimi ICD-10, porositë, MAR-i, regjistrimi i dozave (duplikati u refuzua me 409), PRN, shënimet, Epikriza (PDF 76 KB) dhe dashboard-i i infermierit.
- **Në browser:** u provua kartela e shtrimit (MAR me doza të dhëna, të vonuara dhe në kohë), regjistrimi i një doze të refuzuar dhe shfaqja e gabimit të validimit brenda modalit.
- **Migrimi i ri:** `Icd10AndInpatientCare`.


## 15. Faza 8: sigurimet shëndetësore (palë paguese e tretë)

### 15.1 Konfigurimi (menuja "Sigurimet" → "Insurers & plans")
- **Siguruesit:** emri, kodi, kontakti dhe **afati i pagesës** (p.sh. paguan brenda 30 ditëve). Një sigurues mund të jetë i përbashkët për të gjitha spitalet ose vetëm për një spital.
- **Planet** e çdo siguruesi:
  - **përqindja e mbulimit veç për shërbimet, laboratorin dhe barnat**;
  - **bashkëpagesa** fikse për faturë;
  - **limiti vjetor** për polica (opsional).

### 15.2 Policat e pacientit (kartela e pacientit → "Insurance")
- **Të dhënat:** recepsioni ose financa shton policën: plani, numri i policës, mbajtësi dhe afati i vlefshmërisë.
- **Polica primare:** vetëm një polica mund të jetë primare.
- **Vlefshmëria:** te çdo policë shfaqet nëse është e vlefshme sot.

### 15.3 Ndarja e faturës
- **Paneli "Insurance"** te detajet e faturës tregon totalin, **sa paguan siguruesi** dhe **sa paguan pacienti**, si dhe sa është paguar nga secili.
- **Llogaritja e pjesës së siguruesit:**
  - mbulimi llogaritet për çdo rresht sipas llojit (shërbim, laborator ose barna);
  - zbritet bashkëpagesa;
  - shuma kufizohet me pjesën e mbetur të limitit vjetor, ku numërohen edhe kërkesat e tjera të vitit.
- **Kontrollet:**
  - polica duhet të jetë e pacientit dhe e vlefshme në datën e faturës;
  - plani dhe siguruesi duhet të jenë aktivë;
  - nuk lejohet aplikimi nëse pacienti ka paguar tashmë më shumë se pjesa e tij.
- **Pagesa nga pacienti:**
  - pacienti **mund të paguajë vetëm pjesën e vet**;
  - fusha e pagesës plotësohet automatikisht me pjesën e mbetur të pacientit;
  - mesazhi i gabimit tregon shumën e saktë.
- **Pas dërgimit:** kur kërkesa dërgohet te siguruesi, mbulimi i faturës nuk mund të ndryshohet më.

### 15.4 Cikli i kërkesave (claims)
- **Draft:** krijohet automatikisht kur aplikohet sigurimi, me numër `CLM-2026-000123`.
- **Dërgimi:** financa i zgjedh kërkesat draft dhe i dërgon në grup ("Submit").
- **Vendimi i siguruesit:**
  - miratim i plotë, i pjesshëm ose refuzim (me arsye të detyrueshme);
  - **shuma e pamiratuar kalon automatikisht te pjesa e pacientit**.
- **Pagesa nga siguruesi:**
  - regjistrohet me referencën e bankës;
  - nuk mund ta kalojë shumën e miratuar;
  - ruhet si pagesë me metodën "Insurance", e lidhur me kërkesën;
  - kërkesa kalon në "Paid" dhe fatura përditëson statusin.
- **Vonesat:** kërkesat **e vonuara** (përtej afatit të pagesës së siguruesit) shënohen me të kuqe dhe mund të filtrohen.
- **Eksporti CSV** (UTF-8, hapet saktë në Excel me shkronjat shqipe) për t'ia dërguar siguruesit.

### 15.5 Dashboard-i i financës
- **KPI e re:** "Owed by insurers" (sa detyrohen siguruesit), me numrin e kërkesave të vonuara ose të draft-eve për t'u dërguar.
- **Donut i ri:** "Insurance claims", shuma sipas statusit.

### 15.6 Verifikimi
- **Teste:** **64 teste, të gjitha kalojnë.** Të rejat mbulojnë:
  - llogaritjen e pjesës së siguruesit (mbulimi sipas llojit, bashkëpagesa, limiti vjetor);
  - **ciklin e plotë**: aplikimi, pagesa e pacientit e kufizuar, dërgimi, bllokimi i ndryshimeve, miratimi i pjesshëm, kalimi i diferencës te pacienti, pagesa e siguruesit dhe fatura e paguar plotësisht;
  - refuzimin me arsye;
  - policën e huaj ose të skaduar;
  - eksportin CSV;
  - izolimin mes spitaleve.
- **Me SQL Server:**
  - u krijuan siguruesit dhe planet, policat për 3 pacientë dhe u aplikuan në fatura (p.sh. 70 € × 80% − 5 € = 51 € siguruesi);
  - pagesa mbi pjesën e pacientit u refuzua me mesazh të saktë;
  - u provuan dërgimi, vendimi i pjesshëm, pagesa e siguruesit dhe refuzimi pa arsye (u bllokua);
  - eksporti CSV dhe KPI-ja e financës dolën saktë.
- **Në browser:** u kontrollua faqja e kërkesave dhe paneli i sigurimit te fatura. U gjet dhe u rregullua një problem: fusha e pagesës dilte me totalin e faturës në vend të pjesës së pacientit.
- **Migrimi i ri:** `HealthInsurance`.

### 15.7 Çfarë mbetet
- **Këstet:** pagesat me këste nuk e kufizojnë ende shumën te pjesa e pacientit; kufizohen vetëm te borxhi total i faturës.
- **PDF-ja e faturës** nuk e tregon ende ndarjen pacient / sigurues.
- **Pagesa nga siguruesi për shumë kërkesa njëherësh** (një transfertë bankare për disa kërkesa) do të ishte hapi i natyrshëm i radhës.

## 16. Faza 9: plotësimi i modulit të sigurimeve

- **Këstet sipas pjesës së pacientit:** plani i kësteve dhe pagesat e kësteve kufizohen tani te **pjesa e pacientit**. Pjesa e siguruesit paguhet vetëm përmes kërkesës (claim). Mesazhi i gabimit tregon shumën e saktë që mbetet.
- **PDF-ja e faturës me sigurim** tregon:
  - te totalet: "Covered by insurance", "Patient share" dhe "Patient balance due";
  - një kuti "Health insurance" me siguruesin, planin, numrin e policës, numrin dhe statusin e kërkesës, si dhe sa ka paguar secila palë.
- **Pagesa e grupuar nga siguruesi (remittance):**
  - butoni "Insurer transfer" te faqja e kërkesave regjistron **një transfertë bankare për disa kërkesa njëherësh**;
  - shuma shpërndahet automatikisht mbi kërkesat e miratuara të atij siguruesi, nga vendimi më i vjetër te më i riu;
  - mund të jepet edhe shpërndarja manuale (API: `POST /api/insurance/remittances` me `allocations`);
  - pjesa që nuk përputhet me asnjë kërkesë raportohet ("not matched"), në vend që të humbasë.
- **Verifikimi:**
  - **67 teste**, të gjitha kalojnë (të reja: këstet, pagesa e grupuar me renditjen nga më e vjetra, PDF-ja me ndarjen);
  - me SQL Server, një transfertë 75 € u shpërnda mbi 2 kërkesa (70 €) dhe 5 € u raportuan si të pashpërndara;
  - PDF-ja e faturës me sigurim u gjenerua pa gabime (80 KB). **Faqja e PDF-së nuk u pa vizualisht**, sepse mungojnë mjetet për ta kthyer në imazh.

## 17. Faza 10: prokurimi i farmacisë (furnitorët, porositë e blerjes, pranimi i mallit)

Deri tani malli hynte në stok vetëm përmes faturës së blerjes. Kjo nuk lidhej me ndonjë furnitor të regjistruar ose me ndonjë porosi. Tani farmacia e ka gjithë ciklin.

- **Furnitorët:**
  - për secilin furnitor ruhen emri, kodi, personi kontaktues, telefoni, email-i, adresa dhe **koha e dorëzimit** (në ditë);
  - një furnitor mund të jetë i përbashkët ose i një spitali të caktuar.
- **Sugjerimet për porosi:**
  - për çdo produkt nën nivelin e ripërmbushjes, sasia e sugjeruar është `2 × niveli i ripërmbushjes − stoku − sasia e porositur`;
  - si çmim sugjerohet kostoja e fundit e blerjes;
  - sasitë që janë në porosi të hapura zbriten, që i njëjti produkt të mos porositet dy herë.
- **Porositë e blerjes (PO-VVVV-NNNNN):**
  - një porosi kalon nëpër këto gjendje: Draft → Ordered → Partially received → Received, ose Cancelled;
  - kur porosia dërgohet, data e pritjes llogaritet nga koha e dorëzimit e furnitorit;
  - porositë që e kanë kaluar datën e pritjes shënohen si **me vonesë**.
- **Pranimi i mallit:**
  - malli mund të pranohet i plotë ose pjesërisht, me numër serie, datë skadence dhe çmim për çdo rresht;
  - pranimi krijon automatikisht faturën e blerjes dhe seritë në stok;
  - fatura e blerjes lidhet tani me furnitorin, me porosinë dhe me objektin;
  - sistemi refuzon:
    - pranimin e më shumë mallit se sa ka mbetur pa ardhur;
    - **mallin me afat të skaduar**;
    - pagesën më të madhe se totali i faturës.
  - nëse furnitori nuk e dorëzon pjesën e mbetur, porosia mund të mbyllet.
- **PDF-ja e porosisë** përmban:
  - kokën e spitalit, të dhënat e furnitorit, rreshtat dhe totalin;
  - hapësirë për nënshkrime, që porosia t'i dërgohet furnitorit.
- **Siguria:** porositë dhe furnitorët filtrohen sipas spitalit, njësoj si pjesa tjetër e sistemit.
- **Ndërfaqja:**
  - faqja e re **Farmacia → Porositë e blerjes** (`/pharmacy/orders`) ka tre skeda:
    - Sugjerimet: zgjidhen produktet dhe porosia krijohet me një klik;
    - Porositë: filtrim sipas statusit, veprimet, PDF-ja dhe pranimi;
    - Furnitorët;
  - dashboard-i i farmacisë ka KPI-në e re "Porositë në pritje" (me numrin e atyre me vonesë), si dhe një shkurtore te porositë.
- **Verifikimi:**
  - **71 teste**, të gjitha kalojnë; 4 janë të reja: sugjerimet, cikli i plotë i dërgimit, pranimit dhe mbylljes, validimet dhe PDF-ja;
  - me SQL Server:
    - sugjerimet dolën saktë (p.sh. Amoxicillin me stok 12 dhe nivel 30 → 48 copë);
    - porosia e parë kishte vlerë 373.14 € dhe data e pritjes u vendos 3 ditë pas dërgimit;
    - pranimi i tepërt u refuzua me 409, ndërsa malli i skaduar me 400;
    - pranimi i pjesshëm e futi mallin në stok dhe e hoqi produktin nga sugjerimet;
    - PDF-ja e porosisë doli 77 KB;
  - build-i i frontend-it për production kaloi pa gabime.
  - **Faqja nuk u kontrollua vizualisht në browser**, sepse paneli i browser-it nuk ishte i disponueshëm në këtë fazë.
- **Migrimi i ri:** `PharmacyProcurement`. Ai shton tabelat `Suppliers`, `PurchaseOrders` dhe `PurchaseOrderLines`, si dhe kolonat `SupplierId` dhe `PurchaseOrderId` te faturat e blerjes.

## 18. Faza 11: laboratori dhe recetat kalojnë në arkitekturën MediatR (me rregullime gabimesh)

`LaboratoryController` (534 rreshta) dhe `PrescriptionsController` (424 rreshta) ishin dy controller-at e fundit të mëdhenj që e mbanin logjikën brenda vetes. Kjo pikë ishte e hapur që nga seksioni 8. Tani të dy janë vetëm "përkthyes" HTTP → MediatR. Rregullat janë te `Application/Diagnostics/Laboratory` dhe `Application/Clinical/Prescriptions`. Kështu fitojnë transaksionin automatik, validimin (FluentValidation), orën e testueshme (`IDateTime`) dhe testet. Rrugët dhe forma e JSON-it nuk ndryshuan, ndaj frontend-i vazhdon të punojë pa ndryshime në API.

### 18.1 Gabime reale që u gjetën dhe u rregulluan
- **Laboratori:**
  - porosia shënohej "Completed" **pas rezultatit të parë**, edhe pse testet e tjera s'kishin rezultat; tani bëhet "Completed" vetëm kur çdo test ka rezultat, deri atëherë mbetet "In process";
  - rezultatet mund të ndryshoheshin **edhe pas validimit**; tani bllokohen dhe ndryshimi bëhet vetëm përmes "Re-test";
  - re-test-i tani e fshin validimin dhe datën e dorëzimit të mëparshme, që raporti të mos dalë "i validuar" me rezultate të reja;
  - kampioni i dytë e kthente porosinë nga "In process" prapa te "Sample collected"; kjo nuk ndodh më;
  - **barkodi i kampionit** tani duhet të jetë unik;
  - ora e marrjes së kampionit nuk lejohet në të ardhmen ose para porosisë;
  - stafi i zgjedhur (marrësi i kampionit, ai që fut rezultatin, validuesi) duhet të ekzistojë dhe të jetë aktiv;
  - porosia nuk mund të shënohet "e paguar" dy herë;
  - porosia mund të krijohet vetëm për pacientë të spitalit të përdoruesit, me vizitë që i përket atij pacienti, dhe ruan objektin (`FacilityId`), që më parë mbetej bosh.
- **Recetat:**
  - **Dhënia e barnave nuk funksiononte fare.** Te faza e sigurisë, faturimi i barnave u lejua vetëm përmes shitjes së farmacisë, ndërsa endpoint-i i recetave vazhdonte ta krijonte faturën drejtpërdrejt dhe merrte gabim. Tani dhënia kalon përmes `CreatePharmacySaleCommand`, pra me FEFO, lëvizje stoku dhe COGS në një vend të vetëm.
  - Dhënia është **atomike**: stoku kontrollohet për çdo bar para se të shkruhet diçka, dhe e gjithë komanda ekzekutohet në një transaksion. Nëse mungon stoku për ilaçin e tretë, asgjë nuk ndryshon.
  - Nuk lejohet të jepet **më shumë se sa është përshkruar**. Lejohet dhënia e pjesshme (p.sh. 10 nga 21), dhe rreshtat shënohen si të faturuar (`IsBilled`).
  - Receta **nuk mund të ndryshohet pasi është dhënë** ose anuluar; më parë mund të ndryshohej.
  - Ilaçet e panjohura refuzohen me mesazh; më parë hidheshin pa zë. Edhe sasitë 0 ose negative refuzohen.

### 18.2 Të reja
- **Flamurimi automatik i rezultateve:** vlera numerike krahasohet me intervalin e referencës dhe del automatikisht "High" ose "Low". Pranohen formatet `3.9-5.5`, `3,5 – 5,1`, `<200` dhe `>40`. Flamuri që zgjedh tekniku vetë (High/Low/Critical) ka gjithmonë përparësi.
- **PDF-ja e recetës (A5):**
  - përmban kokën e spitalit, pacientin, diagnozën e vizitës, listën "Rp." me dozimin dhe udhëzimet, si dhe vendin për nënshkrimin e mjekut;
  - receta e dhënë del si "COPY – already dispensed", ndërsa e anuluara si "CANCELLED";
  - endpoint-i: `GET /api/prescriptions/{id}/pdf`.
- **Faqja e recetave:**
  - "Print (PDF)" zëvendëson `window.print()`;
  - sasia për t'u dhënë mund të ndryshohet për çdo rresht;
  - para dhënies kërkohet konfirmim, dhe pas saj del numri i faturës së krijuar;
  - butoni "Dispense" fshihet për recetat e dhëna ose të anuluara;
  - statuset kanë ngjyra;
  - kërkimi pret 300 ms pasi ndalon shkrimi, në vend që të dërgojë një kërkesë për çdo shkronjë.
- **Faqja e laboratorit:** gabimet e serverit (barkod i përsëritur, rezultate që mungojnë etj.) më parë **injoroheshin pa zë**; tani shfaqen në një mesazh mbi panelin e porosisë.

### 18.3 Verifikimi
- **85 teste**, të gjitha kalojnë; 14 janë të reja:
  - cikli i laboratorit, kampionët, izolimi mes spitaleve dhe flamurimi (7 raste);
  - receta: mjeku tjetër, ilaçi i panjohur, FEFO, kufiri i sasisë, mungesa e stokut pa ndryshime në DB dhe PDF-ja.
- Me SQL Server (LocalDB), nga fillimi deri në fund:
  - pas rezultatit të parë statusi mbeti "In process", dhe glukoza 7.9 me intervalin 3.9–5.5 u flamurua automatikisht "High";
  - barkodi i përsëritur, stafi joaktiv dhe ndryshimi pas validimit u refuzuan me 409;
  - receta me 2 barna u krijua; PDF-ja e recetës doli 64 KB dhe raporti i laboratorit 69 KB;
  - dhënia e 15 + 10 copëve krijoi faturën INV-000334 (105.50 €), dhe stoku ra saktë (Paracetamol 150 → 135, Amoxicillin 60 → 50);
  - ndryshimi i recetës pas dhënies dhe dhënia e dytë u refuzuan.
- Build-i i frontend-it për production kaloi pa gabime. **Faqet nuk u kontrolluan vizualisht në browser.**
- **Nuk ka migrim të ri** në këtë fazë. Skripti `migrate-2026-11-30.sql` që u përgatit për serverin mbetet i vlefshëm.

## 19. Faza 12: ndarja e faqeve të mëdha në komponentë

Edhe kjo pikë ishte e hapur që nga seksioni 8. Tri faqet më të mëdha u ndanë në komponentë të vegjël, secili me një përgjegjësi të vetme. Gjatë ndarjes u gjetën dhe u rregulluan edhe një gabim dhe një problem sigurie.

| Faqja | Para | Pas | Çfarë u nxor |
|---|---|---|---|
| Vizitat (HTML) | 1021 | 592 | Formularët sipas specialitetit |
| Terminet (TS / HTML) | 903 / 830 | 720 / 562 | Zgjedhësi i pacientit, kalendari mujor |
| Faturimi (TS / HTML) | 766 / 476 | 627 / 373 | Katalogu i shërbimeve (faqe më vete) |

### 19.1 Komponentët e rinj
- **Vizitat** (`features/visits/clinical-forms/`):
  - `VisitPediatricsFormComponent` përmban vitalet, BMI-në që llogaritet ndërsa shkruhet dhe raportin pediatrik;
  - `VisitGynecologyFormComponent` ka tri skeda (raporti, kolposkopia, spermiogrami) dhe e mban vetë skedën aktive; kthehet te "Raporti" kur hapet një vizitë tjetër;
  - `VisitSummaryFieldsComponent` përmban ankesën, shënimet dhe diagnozën; më parë këto ishin të kopjuara tri herë (General, Dentistry, default).
- **`shared/PatientPickerComponent`**: kërkimi i pacientit me pritje 300 ms, rezultatet dhe regjistrimi i shpejtë i pacientit të ri.
  - Te faqja e termineve ky bllok ishte **i kopjuar dy herë**, një herë te formulari dhe një herë te modali i kalendarit, me rreth 120 rreshta logjikë në faqe. Tani është një komponent i vetëm që mund të ripërdoret edhe në faqe të tjera.
  - Pas zgjedhjes, fusha tregon "Emri (MRN)".
  - Gabimet e regjistrimit shfaqen poshtë formularit, në vend të `alert()`.
- **`AppointmentsCalendarComponent`**: rrjeti mujor, që shfaq terminet e mjekut ose oraret e lira për recepsionin. Komponenti vetëm shfaq; të dhënat i ngarkon faqja.
- **`ServiceCatalogPage`**: katalogu i shërbimeve, që më parë ishte një "mënyrë" brenda faqes së faturimit, tani është faqe më vete.
  - Faqja e faturave nuk e ngarkon më listën e katalogut, gjë që kursen një kërkesë sa herë hapet.
  - Kërkimi ka pritje 300 ms.
  - Gabimet e serverit shfaqen në faqe.

### 19.2 Gabimi i rregulluar: terminet dilnin një ditë më herët në kalendar
Kalendari i mjekut i krahasonte datat me `toISOString()`, që përdor kohën UTC. Mesnata lokale (UTC+1) në UTC bie në ditën e mëparshme, prandaj terminet e 5 dhjetorit shfaqeshin te 4 dhjetori. Tani të gjitha çelësat e ditëve llogariten sipas datës lokale (`localDateKey`). Kjo vlen edhe për oraret e lira të recepsionit. Dita e sotme theksohet në kalendar.

### 19.3 Siguria: çmimet e shërbimeve
Te `ServicesController`, krijimi, ndryshimi dhe fshirja e shërbimeve (pra **çmimet**) lejoheshin edhe për rolet **Reception dhe Doctor**, sepse trashëgonin rolet e klasës. Tani i lejohen vetëm SuperAdmin, HospitalAdmin, Manager dhe Finance. Caktimi i shërbimeve për departamente dhe mjekë lejohet vetëm për SuperAdmin, HospitalAdmin dhe Manager, njësoj si faqja `admin/services-config`. Rruga `admin/service-catalog` në frontend nuk kishte fare `roleGuard`; tani e ka.

### 19.4 Verifikimi
- Build-i i frontend-it për production kaloi pa gabime. Paralajmërimi i madhësisë së bundle-it ishte aty edhe më parë.
- Të 85 testet e backend-it kalojnë.
- **Faqet nuk u kontrolluan vizualisht në browser.** Hyrja automatike në preview u bllokua nga politika e lejeve, dhe nuk u anashkalua. Rekomandohet një provë e shpejtë me dorë:
  - vizita pediatrike (BMI) dhe gjinekologjike (skedat);
  - termini i ri me kërkim dhe regjistrim pacienti;
  - kalendari i mjekut (terminet në ditën e duhur);
  - katalogu i shërbimeve.
- Nuk ka migrim të ri.

## 20. Faza 13: controller-at e mbetur kalojnë në MediatR (me rregullime sigurie)

Pesë controller-at që ende e mbanin logjikën brenda vetes u bënë "përkthyes" të hollë HTTP → MediatR:

| Controller | Para | Pas |
|---|---|---|
| `DoctorsController` | 354 | 111 |
| `PatientsController` | 225 | 75 |
| `ServicesController` | 206 | 108 |
| `AppointmentsController` | 176 | 73 |
| `VisitsController` | 122 | 71 |

### 20.1 Rregulla "mjeku sheh vetëm të dhënat e veta" në një vend
- Rregulli ishte i kopjuar rreth **15 herë** në controller-a, dhe secila kopje ndryshonte pak nga tjetra. Tani gjendet në një shërbim të vetëm, `ICurrentClinician`, dhe zbatohet brenda handler-ave. Kështu vlen për çdo thirrje, jo vetëm për ato që vijnë nga HTTP.
- **Gabimi i parë, "fail-open":** një llogari me rolin Doctor pa profil stafi i shihte **të gjithë pacientët dhe të gjitha terminet**, sepse kontrolli e anashkalonte rastin kur nuk gjendej stafi. Tani llogaria merr 403 me mesazhin "Your account is not linked to a staff profile".
- **Gabimi i dytë, rolet e kombinuara:** një përdorues me rolet Doctor + Reception shihte në frontend pamjen e recepsionit, por backend-i ia kufizonte listën vetëm te terminet e veta. Tani "vetëm mjek" do të thotë rolin Doctor **pa** SuperAdmin, HospitalAdmin, Manager ose Reception, njësoj si në frontend.
- **Profili, orari, cilësimet e vizitës dhe oraret e lira të mjekut** shënohen me `IDoctorOwnedRequest`, dhe rregullin e zbaton një pipeline behavior (`DoctorOwnershipBehavior`). Më parë profili (specialiteti, licenca) **nuk kontrollohej fare**, kështu që çdo mjek mund ta ndryshonte profilin e një kolegu.

### 20.2 Gabime dhe rreziqe të tjera që u rregulluan
- **Krijimi i mjekut me llogari** ishte në tri hapa të veçantë: llogaria, stafi, profili. Nëse dështonte hapi i dytë, mbetej një llogari jetime. Tani është një komandë e vetme në një transaksion. Identity përdor të njëjtin DbContext, prandaj edhe llogaria kthehet mbrapsht. Kjo u verifikua në SQL Server: një fjalëkalim i dobët nuk la asnjë mbetje.
- **Caktimi i shërbimeve për departamente dhe mjekë:** departamentet dhe stafi nuk filtrohen sipas spitalit, kështu që një HospitalAdmin mund të lexonte ose të mbishkruante caktimet e **një spitali tjetër** duke hamendësuar ID-të. Tani spitali kontrollohet në mënyrë eksplicite dhe ID-të e huaja japin 404. Edhe ID-të e shërbimeve që nuk ekzistojnë refuzohen. Ruajtja bëhet me "diff": rreshtat që nuk ndryshojnë mbeten, në vend që të fshihen dhe të krijohen sërish.
- **Fshirja e vizitave:**
  - më parë mund ta bënin edhe recepsioni, infermierët dhe laboratori; tani vetëm SuperAdmin, HospitalAdmin, Manager dhe mjeku për vizitat e veta;
  - vizita nuk fshihet nëse ka shërbime të faturuara, recetë të dhënë ose porosi laboratori;
  - në frontend butoni fshihet për rolet e tjera, dhe arsyeja e refuzimit shfaqet në ekran.
- **Statusi i terminit:** një termin "Completed" ose "Cancelled" mund të kthehej në "Pending". Tani këto statuse janë përfundimtare. Edhe vlerat e panjohura të statusit refuzohen, dhe një termin përfundimtar nuk mund të ndryshohet më.
- **Lista e pacientëve për mjekun:** më parë ngarkonte në memorie të gjitha ID-të e pacientëve dhe i dërgonte në SQL si listë `IN (...)`, gjë që bëhej e rëndë me shumë pacientë. Tani është një nën-query (`EXISTS`) në SQL. Kjo u verifikua në SQL Server.
- **Faqosja:** `PageSize` nuk kishte kufi, kështu që `?pageSize=1000000` ngarkonte gjithçka. Tani kufiri është 1000, që është sa kërkojnë listat e referencës në frontend. Oraret e lira të mjekut kufizohen në 62 ditë për një kërkesë.

### 20.3 Verifikimi
- **95 teste**, të gjitha kalojnë; 10 janë të reja:
  - kufizimi i mjekut, edhe kur kërkon me `doctorId` të një tjetri;
  - rolet e kombinuara;
  - "fail-closed" për llogarinë pa staf;
  - termini, vizita dhe orari i një mjeku tjetër;
  - statuset përfundimtare;
  - vizita e faturuar;
  - kufiri i faqes;
  - departamenti i spitalit tjetër dhe ruajtja me "diff";
  - krijimi i mjekut vetëm në spitalin e vet.
- Me SQL Server (LocalDB), nga fillimi deri në fund:
  - u krijua një mjek testues me llogari dhe u hyrë me të;
  - pa asnjë termin, ai shihte 0 pacientë dhe 0 termine, edhe kur kërkonte `doctorId=1`;
  - termini që rezervoi u kalua automatikisht te vetja, dhe pas kësaj pacienti u shfaq në listën e tij;
  - termini i një mjeku tjetër, orari i tij dhe fshirja e vizitës së tij u refuzuan me 403;
  - termini "Completed" nuk u rihap dot;
  - ID-të e panjohura të departamentit dhe të shërbimit u refuzuan.
- Build-i i frontend-it për production kaloi pa gabime. Nuk ka migrim të ri.

### 20.4 Çfarë mbetet
- **`DiagnosticsController`, `DoctorRevenueSharesController`, `MessagesController` dhe `ProfileController`** kanë ende pak logjikë brenda vetes. Janë të vegjël dhe me rrezik të ulët.
- **Stafi dhe departamentet nuk filtrohen globalisht sipas spitalit**, ashtu siç filtrohen pacientët. Te caktimi i shërbimeve kjo u mbyll me kontrolle eksplicite, por listat e mjekëve dhe të departamenteve duhen parë si hap më vete.
- **Detajet e pacientit dhe të vizitës (vendosur më 1 dhjetor 2026):** mbeten **të hapura** për mjekët e të njëjtit spital, që kolegët të shohin shënimet e njëri-tjetrit dhe të mos ndërpritet vazhdimësia e kujdesit. Listat janë të kufizuara te pacientët e mjekut, ndërsa hapja me ID jo. Filtri i spitalit vlen gjithmonë. Vendimi është shënuar edhe në kod, te `GetPatientByIdQueryHandler` dhe `GetVisitByIdQueryHandler`, që të mos "rregullohet" gabimisht më vonë.

## 21. Faza 14: qendra e raporteve (Excel, PDF dhe raporti Z i arkës)

Deri tani sistemi kishte vetëm tri faqe raportesh, të cilat nuk ishin as në menu, dhe asnjë eksport. Tani menyja **Raportet** (`/reports`) hap një qendër të vetme, ku çdo përdorues sheh vetëm raportet që i lejon roli i vet.

### 21.1 Raportet
| Raporti | Përmbajtja | Kush e sheh |
|---|---|---|
| **Të ardhurat** | Shuma e faturuar sipas ditës, llojit (shërbime/laborator/farmaci) ose artikullit; pjesa e siguruesve | Admin, Manager, Finance |
| **Arkëtimet** | Paratë e arkëtuara sipas metodës ose ditës, të ndara mes pacientëve dhe siguruesve | Admin, Manager, Finance |
| **Borxhet e pacientëve sipas vjetërsisë** | Pjesa e pacientit që është ende e papaguar, në grupet 0–30, 31–60, 61–90 dhe mbi 90 ditë, në një datë të zgjedhur | Admin, Manager, Finance |
| **Shitjet dhe marzhi i farmacisë** | Të ardhurat, kostoja e mallit (nga seritë FEFO) dhe marzhi për çdo bar | + Farmacisti |
| **Vlera e stokut** | Stoku me çmim kostoje dhe shitjeje, skadenca më e afërt, sasia e skaduar | + Farmacisti |
| **Sëmundshmëria (ICD-10)** | Diagnozat e vizitave dhe të daljeve nga spitali, sipas gjinisë dhe grupmoshës (0–14, 15–64, 65+) | + Mjeku |
| **Shfrytëzimi i shtretërve** | Shkalla e zënies, ditët-shtrat, shtrimet, daljet dhe kohëzgjatja mesatare e qëndrimit për çdo repart | + Mjeku, Infermieri |
| **Terminet dhe mosparaqitjet** | Terminet e rezervuara, të kryera, të anuluara dhe të humbura për çdo mjek, me shkallën e mosparaqitjes | + Recepsioni |
| **Ngarkesa e laboratorit** | Analizat e porositura, me rezultat dhe të validuara, dhe koha mesatare nga porosia te validimi | + Laboratori |

Çdo raport ka:
- KPI kryesore dhe një grafikon;
- tabelë që renditet duke klikuar kolonat, me rresht totalesh;
- periudha të gatshme (ky muaj, muaji i kaluar, 30 ditët e fundit, ky vit) ose periudhë e zgjedhur me dorë;
- grupim aty ku ka kuptim;
- eksport në **Excel** dhe **PDF**.

Linku mbetet i njëjtë kur ndahet me dikë tjetër (`/reports?r=revenue`).

- **Excel (.xlsx)** shkruhet drejtpërdrejt si OpenXML, pa asnjë librari shtesë:
  - numrat mbeten numra, me format monedhe dhe përqindjeje;
  - rreshti i titujve është i ngrirë dhe ka AutoFilter;
  - teksti është i "escaped".
- **PDF-ja** përdor QuestPDF, kalon vetë në format horizontal kur ka shumë kolona dhe ka numra faqesh.
- **Raporti Z i arkës:** butoni "Z report" te arka, si pas mbylljes së turnit ashtu edhe te historiku, nxjerr një PDF me:
  - bilancin fillestar, totalin e arkëtuar, cash-in e pritur dhe atë të numëruar;
  - diferencën (balancë, tepricë ose mungesë) dhe totalet sipas metodës;
  - çdo pagesë të turnit.

  Kur turni është ende i hapur, dokumenti del si "X report".
- Për performancë dhe siguri, periudha e një raporti kufizohet në 366 ditë.

### 21.2 Siguria: pagesat e spitaleve të tjera
Gjatë punës u gjet një rrjedhje e të dhënave mes spitaleve. Tabela `Payments` **nuk filtrohej sipas spitalit**, kështu që:
- raporti `daily-payments`;
- KPI-të e pagesave në dashboard-in kryesor;
- dashboard-i i financës kur nuk zgjidhet asnjë objekt

mblidhnin paratë e **të gjitha spitaleve**. Tani `Payment` ka filtër global sipas spitalit përmes faturës dhe pacientit, njësoj si faturat, kështu që rregulli vlen për çdo query. Kjo u verifikua me test: pagesa e një spitali tjetër nuk shihet.

Përveç kësaj, raporti `daily-payments` (të dhëna financiare) u hiqet mjekëve dhe farmacistëve.

### 21.3 Verifikimi
- **104 teste**, të gjitha kalojnë; 9 janë të reja:
  - të ardhurat pa faturat e anuluara dhe draft, si dhe ditët pa të dhëna;
  - borxhet me pjesën e siguruesit të përjashtuar dhe pagesat pas datës së zgjedhur të injoruara;
  - arkëtimet sipas pacientit dhe siguruesit;
  - sëmundshmëria sipas gjinisë dhe moshës;
  - shkalla e mosparaqitjes;
  - rolet dhe kufiri i periudhës;
  - pagesat e spitalit tjetër;
  - Excel-i (zip i vlefshëm, numrat si numra, escaping) dhe PDF-ja;
  - raporti Z.
- Me SQL Server (LocalDB), të 9 raportet në të gjitha grupimet u ekzekutuan pa gabime. Për shembull:
  - të ardhurat 11.865,60 € nga 320 fatura;
  - arkëtimet 9.301,00 €, nga të cilat 71,00 € nga siguruesit;
  - borxhet e pacientëve 4.769,60 €;
  - marzhi i farmacisë 266,24 € nga 665,60 €;
  - shkalla e mosparaqitjes 9,7 %.

  Gjithashtu:
  - Excel-i doli me 6 pjesë XML, të gjitha të mirëformuara;
  - PDF-të u kontrolluan vizualisht;
  - filtri i ri i pagesave u përkthye pa gabime në SQL te dashboard-et, faturat dhe sigurimet.
- Build-i i frontend-it për production kaloi pa gabime. **Faqja e qendrës së raporteve nuk u pa në browser.**
- Nuk ka migrim të ri; menyja "Reports" shtohet nga seeder-i kur niset API-ja.

### 21.4 Shënime
- Ditët-shtrat i llogariten repartit ku pacienti ndodhet tani; transferimet mes reparteve nuk ndahen.
- Stoku i farmacisë nuk ndahet sipas spitalit, sepse seritë nuk kanë `FacilityId`. Për instalime me disa spitale kjo duhet shtuar.
- Në të dhënat e preview-s, turnet e arkës nuk kanë pagesa të lidhura, prandaj lista te raporti Z del bosh. Me të dhëna reale ajo mbushet.

## 22. Faza 15: portali i pacientit

- **Llogaritë me ftesë:** recepsioni nga kartela e pacientit krijon një kod njëpërdorimësh (XXXX-XXXX, 7 ditë, ruhet vetëm hash-i SHA-256). Pacienti e aktivizon llogarinë te `/portal/activate` me kodin + MRN + datëlindjen. Gabimet kanë të njëjtin mesazh; kodi digjet pas 5 tentimeve. Roli i ri `Patient` nuk krijohet dot nga "create-user".
- **Izolimi:** `patient_id` vjen nga token-i; pacienti merr 403 në çdo API të stafit dhe 404 për dokumentet e të tjerëve. Rezultatet e laboratorit shfaqen vetëm pasi validohen; shënimet klinike nuk shfaqen.
- **Portali** (`/portal`, layout i veçantë, i përshtatshëm për telefon): ballina, terminet (rezervim në orare të lira, maks. 3 të hapura, anulim deri 24 orë para), rezultatet, dokumentet (receta, fatura me pjesën e pacientit, vizita) me PDF, profili (telefoni, email-i, adresa).
- **Migrimi i ri:** `PatientPortal` (kolona `PatientId` te përdoruesit, tabela `PatientPortalInvitations`). Përfshihet te skripti idempotent `migrate-*.sql` (tani `migrate-2026-12-03.sql`, me migrimet deri te `HospitalSettings`).
- **Verifikimi:** 109 teste (5 të reja). Në SQL Server: ftesa, aktivizimi (data e gabuar refuzohet, kodi nuk ripërdoret), token-i me `patient_id`, 403 në API-të e stafit, PDF e vet 200 / e huaj 404, profili, revokimi (hyrja bllokohet). Rezervimi u testua vetëm me teste, sepse në preview nuk ka mjekë me orar dhe objekt të caktuar. Faqet nuk u panë në browser.
- **Mbetet:** revokimi nuk e ndërpret token-in aktual (vlen deri në 8 orë); konfirmimi nga recepsioni i termineve "Booked online" bëhet nga faqja ekzistuese e termineve.

## 23. Faza 16: databaza lokale, të dhënat demo, raporti mjekësor dhe referimet (5.12.2026)

### 23.1 Databaza lokale
- Projekti punon tani edhe me databazë në kompjuterin lokal (`.\SQLEXPRESS02`, databaza `HRMSH`), e krijuar me të 38 migrimet. Lidhja ruhet në user-secrets; lidhja me serverin e punës ruhet te `ConnectionStrings:WorkServer`.
- `HrmsDbContextFactory`, që përdoret nga `dotnet ef`, kishte të shkruar fiks serverin e kompjuterit të punës. Tani lexon të njëjtin konfigurim si API-ja.

### 23.2 Të dhënat demo
- Komanda e re `dotnet run --project src/HrmsH.Api -- --seed-demo` mbush një spital bosh me të dhëna realiste:
  - 5 departamente, 6 mjekë me orar dhe 6 punonjës të tjerë, të gjithë me llogari hyrjeje (`dr.arben@demo.hrmsh`, `recepsioni@demo.hrmsh`, `farmacia@demo.hrmsh` etj.). Fjalëkalimi merret nga `Seed:DemoPassword` në user-secrets;
  - 12 shërbime, 10 analiza laboratori, 12 barna me seri (disa me stok të ulët, disa që skadojnë), 2 furnitorë dhe 2 sigurues me plane;
  - 60 pacientë (10 fëmijë), me termine për 60 ditët e kaluara dhe 14 ditët e ardhshme, vizita me diagnoza ICD-10, vitale, analiza me rezultate, receta, fatura dhe pagesa, si dhe polica sigurimi;
  - 2 reparte me 16 shtretër dhe 12 shtrime.
- Komanda nuk ekzekutohet nëse spitali ka tashmë pacientë. Të dhënat dalin gjithmonë të njëjta, sepse gjenerohen nga një "seed" fiks.
- Në databazën lokale u krijuan: 781 vizita dhe fatura (33.590 €), 190 porosi laboratori dhe 395 receta.

### 23.3 Raporti mjekësor dhe letra e referimit (P1 nga plani)
- **Raporti mjekësor** ka katër lloje: pushim mjekësor, vërtetim aftësie, arsyetim për shkollë dhe raport i përgjithshëm. Ka:
  - numër `RM-2026-00001`, periudhë, diagnozë ICD-10 dhe rekomandim;
  - diagnozë që **nuk printohet**, përveç se kur pacienti pajtohet;
  - kufij: pushimi mjekësor zgjat më së shumti 30 ditë dhe mund të fillojë më së shumti 3 ditë më parë;
  - anulim me arsye.
- **Letra e referimit** përmban specialitetin, institucionin, urgjencën (e zakonshme, urgjente ose emergjente), arsyen, përmbledhjen klinike dhe diagnozën. Ndiqet deri në fund: termini te specialisti, gjetjet e kthyera, ose tërheqja (me arsye).
- **Kush çfarë bën:**
  - vetëm mjekët lëshojnë dokumentet;
  - mjeku i anulon ose i ndjek vetëm dokumentet e veta;
  - recepsioni i printon dokumentet dhe shënon terminin e referimit.
- **PDF** në gjuhën e kërkesës (shqip si parazgjedhje), me kokën e spitalit, vendin për nënshkrim dhe vulë, dhe **kodin e verifikimit**.
- **Verifikimi publik** në `/verify/KODI`, pa hyrje: punëdhënësi, shkolla ose klinika tjetër sheh nëse dokumenti është i vlefshëm, periudhën, mjekun dhe vetëm inicialet dhe vitin e lindjes së pacientit. Asnjë të dhënë mjekësore nuk shfaqet. Kërkesat kanë kufi (rate limit).
- Te kartela e pacientit u shtua skeda **Dokumentet**, me format në drawer, sipas dizajnit të ri dhe me tekstet shqip/anglisht.
- **Migrimi i ri:** `ClinicalDocuments`.
- **Verifikimi:** 121 teste (4 të reja). Në SQL Server lokal:
  - u lëshuan RM-2026-00001 dhe REF-2026-00001;
  - kërkesa për pushim 40-ditor u refuzua;
  - recepsioni mori 403 kur provoi të lëshojë raport, por e caktoi terminin e referimit;
  - verifikimi publik doli "I vlefshëm" / "A.O.";
  - PDF-të u kontrolluan vizualisht.
- **Faqet nuk u panë në browser.**

### 23.4 Të tjera
- `node_modules` në këtë kompjuter u përditësua në Angular 19 (`npm ci`), sipas `package-lock.json` të `main`.
- Diagnozat ICD-10 kanë vetëm titull anglisht; përkthimi i katalogut mbetet hap më vete.

## 24. Faza 17: pamja e përbashkët e PDF-ve me markën e spitalit, dhe ICD-10 në shqip

- **Layout-i i përbashkët `HmsDocument`**, me kokë dhe footer të njëjtë për të gjitha PDF-të: faturën, kuponin, raportin e laboratorit, recetën, epikrizën, porosinë e blerjes, raportin mjekësor, referimin dhe raportet e qendrës.
  - **Koka:** logoja (nëse është ngarkuar), emri i spitalit me ngjyrën e markës, objekti, adresa me qytetin, telefoni, email-i dhe faqja e internetit.
  - **Footer-i:** teksti i spitalit, emri ligjor, NUI, NF, llogaria bankare, kush e printoi dhe "Faqe X / Y".
  - **Ngjyra e markës** zbatohet edhe te tabelat dhe titujt. Ngjyrat e pavlefshme injorohen dhe përdoret blu-ja standarde.
- **Burim i vetëm për të dhënat e markës:** `DocumentBranding` merr nga "Cilësimet e spitalit" të gjitha të dhënat që shfaqen në dokumente. Ndryshimi i logos ose i ngjyrës shfaqet menjëherë në çdo dokument.
- Kodi i dyfishtë i kokës dhe footer-it u hoq nga 6 renderer-a (−105 rreshta).
- Kur përdoruesi nuk ka spital të caktuar (SuperAdmin) dhe sistemi ka vetëm një spital, dokumentet dalin me markën e atij spitali.
- **ICD-10 në shqip:** të 105 kodet e katalogut kanë tani titull shqip (`LocalTitle`). Titujt plotësohen kur niset API-ja, vetëm aty ku mungojnë, kështu që korrigjimet e administratorit nuk prishen.
- **Verifikimi:**
  - 124 teste, 3 të reja;
  - në databazën lokale u vendosën ngjyra `#0f766e` dhe një logo demo; fatura, receta, raporti mjekësor dhe raporti i të ardhurave u kontrolluan vizualisht.
- **Mbetet:** disa etiketa brenda PDF-ve ("INVOICE", "Patient", "Signature and stamp") janë ende anglisht te fatura, kuponi, raporti i laboratorit, receta, epikriza dhe porosia. Duhen kaluar te `Tr.T`, siç janë tashmë raporti mjekësor dhe referimi.

## 25. Faza 18: alergjitë e strukturuara dhe kontrolli gjatë përshkrimit të barnave (P1)

- **Alergjitë e strukturuara:** për çdo alergji regjistrohen substanca, lloji (bar, ushqim, mjedisore, tjetër), rëndësia (e lehtë, mesatare, e rëndë, rrezikon jetën), reaksioni dhe shënimet. Alergjia mund të shënohet "e përjashtuar" dhe mbetet në kartelë. Në kartelën e pacientit ka një kartë "Alergjitë" me kornizë të kuqe kur ka alergji aktive. Teksti i lirë i vjetër shfaqet si "Shënim i mëparshëm".
- **Kontrolli automatik** (`AllergyRules`) krahason çdo bar me alergjitë aktive ndaj barnave:
  - **e njëjta substancë**: "Ibuprofen" ndaj "Brufen (ibuprofen)";
  - **i njëjti grup barnash**: penicilinë → amoksicilinë ose augmentin; aspirinë → NSAID; makrolide; sulfonamide; kinolone; opioide;
  - **reaksion i kryqëzuar**: penicilinë → cefalosporina, si kujdes.
  - Emrat krahasohen pa shkronja të mëdha dhe pa diakritika, dhe me "çelës fonetik", që shqipja dhe anglishtja të përputhen: diklofenak = diclofenac, amoksicilin = amoxicillin, klaritromicin = clarithromycin.
- **Gjatë përshkrimit:**
  - forma e recetës paralajmëron ndërsa mjeku zgjedh barnat;
  - receta me konflikt **nuk ruhet pa arsye**. Serveri kthen 409 me listën e konflikteve, mjeku shkruan arsyen (p.sh. "testi i lëkurës negativ"), dhe arsyeja ruhet te receta (`AllergyOverrideReason`);
  - receta pa konflikt nuk ruan arsye.
- **Në farmaci:** para dhënies së barnave shfaqet paralajmërimi bashkë me arsyen që dha mjeku.
- **API:** `api/patients/{id}/allergies` (lista, shtimi, ndryshimi, fshirja e shënimeve të gabuara) dhe `…/allergies/check` për kontrollin.
- **Të dhënat demo:** alergjitë e pacientëve demo u kthyen në alergji të strukturuara.
- **Migrimi i ri:** `PatientAllergies` (tabela e alergjive dhe kolona e arsyes te recetat). Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 136 teste, 13 të reja: rregullat e përputhjes, mungesa e paralajmërimeve të rreme, blloku dhe arsyeja, dyfishimi, alergjitë e përjashtuara;
  - në SQL Server lokal, me `dr.faton` dhe një pacient alergjik ndaj penicilinës: kontrolli gjeti amoksicilinën, ruajtja pa arsye mori 409, ruajtja me arsye kaloi, dhe alergjia e dyfishtë u refuzua.
- **Faqet nuk u panë në browser.**

## 26. Faza 19: pacientët e dyfishtë, zbulimi dhe bashkimi (P1)

- **Zbulimi** (`PatientMatching`):
  - emrat krahasohen pa shkronja të mëdha, pa diakritika dhe pa rëndësi të renditjes së fjalëve ("Arbën Krasniqi" = "Krasniqi Arben", "Çlirim" = "Clirim");
  - telefonat krahasohen me 8 shifrat e fundit ("+383 44 123 456" = "044-123-456").
- **Çiftet e sugjeruara:**
  - **shumë e mundshme**: emër + datëlindje, ose emër + telefon kur mungon datëlindja;
  - **e mundshme**: telefon + datëlindje, emër pa datëlindje, email i njëjtë.
  - Emri i njëjtë me datëlindje të ndryshme **nuk** sugjerohet, p.sh. babai dhe djali me të njëjtin telefon.
- **Faqja "Pacientë të dyfishtë"** (`/patients/duplicates`, për SuperAdmin, HospitalAdmin dhe Manager):
  - kartelat shfaqen krah për krah me vizitat, vizitën e fundit dhe datën e regjistrimit;
  - si parazgjedhje mbetet kartela me më shumë histori;
  - butonat janë "Bashko" dhe "Nuk është dyfish". Çifti i shënuar si "nuk është dyfish" nuk sugjerohet më.
- **Bashkimi:**
  - kalojnë te kartela që mbetet vizitat, terminet, recetat, faturat, planet me këste, analizat, raportet mjekësore, referimet, shenjat vitale, shtrimet, sigurimet, kërkesat e sigurimit, biletat e radhës, mesazhet, ftesat e portalit dhe alergjitë. Përfshihen edhe regjistrimet e fshira;
  - alergjia e njëjtë mbahet një herë, me rëndësinë më të lartë;
  - fushat bosh të kartelës që mbetet plotësohen nga tjetra (telefoni, email-i, adresa, grupi i gjakut etj.). Sëmundjet kronike dhe alergjitë në tekst të lirë bashkohen;
  - kartela tjetër fshihet (soft delete) dhe shkruhet një rresht në auditim ("Merged"). Auditimi i vjetër ruan ID-të origjinale;
  - llogaria e portalit kalon te kartela që mbetet. Nëse të dyja kartelat kanë llogari, bashkimi refuzohet derisa të anulohet njëra.
- **Gjatë regjistrimit:** forma e pacientit tregon me sfond të verdhë pacientët ekzistues që përputhen me atë që po shkruhet (emri, datëlindja, telefoni, email-i), me lidhje për te kartela.
- **API:** `api/patients/duplicates` (lista), `…/check`, `…/dismiss`, `…/merge`.
- **Migrimi i ri:** `PatientDuplicates` (tabela `PatientDuplicateDismissals`). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 145 teste, 9 të reja: përputhja e emrave dhe telefonave, mungesa e sugjerimeve të rreme, lista, "nuk është dyfish", kontrolli gjatë regjistrimit, bashkimi i plotë, blloku me dy llogari portali;
  - build-i i Angular kaloi.
- **Faqet nuk u panë në browser.**

## 27. Faza 20: triazhi me ngjyra në radhën e pritjes (P1)

- **Pesë nivele**, secili me kohën maksimale të pritjes:

  | Niveli | Koha maksimale |
  |---|---|
  | E kuqe | menjëherë |
  | Portokalli | 10 min |
  | E verdhë | 60 min |
  | E gjelbër | 120 min |
  | Blu | 240 min |

- **Sugjerimi automatik** (`TriageRules`) zgjedh nivelin më urgjent që kërkon një nga këto:
  - **shenjat e rrezikut** që shënon infermierja:
    - e kuqe: rrugë ajrore e rrezikuar, nuk merr frymë, shok, konvulsione, gjakderdhje e madhe;
    - portokalli: dhimbje gjoksi, iktus, frymëmarrje shumë e vështirë, helmim, reaksion alergjik i rëndë, shtatzëni me gjakderdhje;
    - e verdhë: të vjella, dehidrim, lëndim i kokës etj.;
  - **matjet**: SpO2, frymëmarrja, tensioni, pulsi, temperatura, dhimbja, glicemia, vetëdija;
  - **NEWS2**: 7+ jep portokalli; 5–6, ose një parametër me 3 pikë, jep të verdhë;
  - temperatura te foshnja nën 3 muaj jep portokalli.
  - Blu jepet vetëm për vizitë administrative pa asnjë gjetje tjetër.
  - Arsyet shfaqen shqip nën nivelin e sugjeruar.
- **Në radhën e pritjes:**
  - butoni "Triazh" për infermieren, mjekun dhe menaxherët hap formularin;
  - niveli sugjerohet ndërsa shkruhen matjet, dhe infermierja mund ta ndryshojë. Për nivel më pak urgjent se sugjerimi duhet shkruar arsyeja, e cila ruhet;
  - matjet ruhen edhe në grafikun e shenjave vitale, me NEWS2;
  - bileta merr badge-in me ngjyrë. **Radha thirret sipas ngjyrës**: e kuqja, portokallia dhe e verdha kalojnë përpara; pacienti pa triazh trajtohet si i gjelbër, ose si i verdhë nëse u regjistrua "urgjent"; bluja shkon në fund;
  - pacienti që pret më shumë se koha e nivelit të tij shënohet me të kuqe "mbi kohën".
- **API:** `api/triage/suggest`, `api/triage/tickets/{id}`, `api/triage/patients/{id}`.
- **Migrimi i ri:** `Triage` (tabela `TriageAssessments` dhe kolonat `TriageLevel` dhe `TriagedAt` te biletat e radhës). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 150 teste, 5 të reja: nivelet nga shenjat dhe matjet, bluja, NEWS2, renditja e radhës dhe "mbi kohën", arsyeja e detyrueshme;
  - build-i i Angular kaloi.
- **Faqja nuk u pa në browser.**

## 28. Faza 21: notat e kreditit dhe kthimi i parave (P1)

- **Nota e kreditit** (`NK-yyyy-00001`) korrigjon një faturë të lëshuar pa e fshirë atë. Mund të kreditohet:
  - **e gjithë fatura**: fatura kalon në "Anuluar";
  - **rreshta të zgjedhur**, me sasi, p.sh. 1 nga 2 analiza;
  - **një shumë e lirë**, p.sh. zbritje.
- **Efekti në faturë:**
  - shuma e faturës ulet dhe ruhet `CreditedAmount`, kështu që "Shuma fillestare = shuma + kredituar";
  - të gjitha llogaritjet ekzistuese të borxhit punojnë pa ndryshim;
  - statusi rillogaritet: e papaguar, pjesërisht e paguar, e paguar ose e anuluar.
- **Kthimi i parave:** nëse pacienti ka paguar më shumë se shuma e re, diferenca kthehet si **pagesë negative** në turnin e arkës së kasierit. Pagesa mban mënyrën e kthimit dhe numrin e notës si referencë. Arka dhe raportet e të hyrave e zbresin automatikisht.
- **Kufizimet:**
  - nuk mund të kreditohet më shumë se sasia e mbetur e një rreshti, ose më shumë se shuma e faturës;
  - faturat me pjesë të sigurimit korrigjohen përmes kërkesës së sigurimit;
  - planin aktiv me këste duhet ta anulosh para se të lëshosh notë krediti;
  - barnat e kredituara nuk kthehen automatikisht në stok.
- **PDF:** nota e kreditit shtypet me logon, ngjyrën dhe fundfaqen e spitalit, në shqip. Fatura tani tregon "Shuma fillestare" dhe "Nota krediti" kur ka kredit.
- **Faqja:** te detajet e faturës (Faturimi) ka një kartë të re "Notat e kreditit", me listën, PDF-në dhe butonin "Lësho notë krediti". Butoni është për SuperAdmin, HospitalAdmin, Finance dhe Manager. Forma tregon paraprakisht kreditin, faturën pas kreditit dhe sa i kthehen pacientit.
- **API:** `GET api/invoices/{id}/credit`, `POST api/invoices/{id}/credit-notes`, `GET api/credit-notes/{id}/pdf`.
- **Migrimi i ri:** `CreditNotes` (tabelat `CreditNotes` dhe `CreditNoteLines`, kolona `Invoices.CreditedAmount`). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 155 teste, 5 të reja: kredit pa kthim, kthim si pagesë negative, kredit i plotë që anulon faturën, refuzimet, gjenerimi i PDF-së;
  - build-i i Angular kaloi.
- **Faqja nuk u pa në browser.**

## 29. Faza 22: barkodet e mostrave laboratorike (P1)

- **Barkodi automatik:** çdo epruvetë merr vetë kodin `S` + 8 shifra, p.sh. `S00000042`. Barkodi manual mbetet i mundshëm; po ta lësh bosh, sistemi e cakton vetë.
- **"Merr të gjitha epruvetat"** (hapi 3 i rrjedhës së laboratorit):
  - krijon një epruvetë për çdo lloj mostre që u duhet analizave të porositura, p.sh. Gjak dhe Urinë;
  - analizat me të njëjtën mostër ndajnë një epruvetë;
  - epruvetat e refuzuara nuk llogariten, kështu që pas refuzimit mund të merret vetëm mostra që mungon;
  - etiketat hapen menjëherë për shtypje.
- **Lloji i mostrës** caktohet te katalogu i analizave (kolona e re "Mostra"; bosh do të thotë "Gjak").
- **Etiketat:** PDF me një faqe 50 × 30 mm për çdo epruvetë, për printerët termikë të etiketave. Çdo etiketë ka emrin, MRN-në, ditëlindjen, barkodin Code 128, llojin e mostrës, kohën e marrjes, kodet e analizave dhe shenjën "URGJENT" për porositë me prioritet të lartë. Shtypen të gjitha bashkë ose secila veç, nga lista e epruvetave në hapin 3.
- **Pranimi i mostrave** (faqe e re `/diagnostics/sample-reception`, me lidhje nga faqja e laboratorit dhe nga paneli i laboratorit):
  - skaneri shkruan barkodin dhe shtyp Enter; epruveta pranohet menjëherë dhe fusha mbetet gati për tjetrën;
  - shfaqen pacienti, porosia, mostra dhe analizat; ruhet kush e pranoi dhe kur;
  - një skanim i dytë nuk dëmton asgjë: shfaqet "Pranuar më parë";
  - **refuzimi** kërkon arsye (e hemolizuar, e koaguluar, sasi e pamjaftueshme…) dhe e kalon porosinë në "Ri-test", që të merret mostër e re;
  - lista anësore tregon epruvetat e skanuara në këtë seancë.
  - Faqja është për SuperAdmin, HospitalAdmin dhe Laboratorin. Menyja anësore menaxhohet nga Admin → Menytë, prandaj zëri i ri duhet shtuar atje nëse duhet në meny.
- **Siguria:** barkodi i një spitali tjetër jep "nuk u gjet", sepse kontrollohet që porosia të jetë e dukshme për spitalin aktiv.
- **API:** `POST api/Laboratory/orders/{id}/samples/collect-all`, `GET api/Laboratory/orders/{id}/labels?sampleId=`, `GET api/Laboratory/samples/scan/{barkodi}`, `POST .../receive`, `POST .../reject`.
- **Migrimi i ri:** `LabBarcodes` (kolonat `ReceivedAt`, `ReceivedByName`, `RejectedAt` dhe `RejectionReason` te mostrat; `SampleType` te analizat). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 162 teste, 7 të reja: modelet dhe checksum-i i Code 128, epruvetat sipas llojit me barkod automatik, barkodi automatik te marrja e vetme, pranimi dhe refuzimi, barkodi i panjohur ose i spitalit tjetër, gjenerimi i PDF-së së etiketave;
  - build-i i Angular kaloi.
- **Faqja dhe etiketat nuk u panë në browser dhe nuk u provuan me skaner ose printer të vërtetë.**

## 30. Faza 23: kalendari ditor dhe javor i termineve (P1)

- **Faqja e re** `/appointments/calendar`. Hapet me butonin "Ditë / javë" te Terminet dhe nga shkurtesa "Rezervo termin" te paneli i recepsionit.
  - **Dita:** një kolonë për çdo mjek. Mjekët mund të fshihen ose të shfaqen me butonat sipër.
  - **Java:** një mjek, një kolonë për çdo ditë (e hëna deri të dielën). Fundjava fshihet kur mjeku nuk punon dhe nuk ka termine.
  - Lëvizja: para, pas, sot, ose një datë e zgjedhur. Data, pamja dhe mjeku ruhen në URL, kështu që faqja mund të ndahet ose të rifreskohet.
- **Rrjeti:**
  - orari i punës i mjekut del i bardhë dhe jashtë orarit gri;
  - pjesa e dukshme e ditës llogaritet nga oraret dhe terminet, ose 08:00–16:00 kur nuk ka asnjë;
  - vija e kuqe tregon orën aktuale te dita e sotme.
  - Terminet kanë ngjyrë sipas statusit: në pritje, konfirmuar, përfunduar, nuk erdhi. Terminet e anuluara nuk shfaqen.
- **Oraret e lira:** brenda orarit të punës, me gjatësinë e vizitës së mjekut, vetëm në të ardhmen dhe pa mbivendosje. Klikimi hap formularin e rezervimit te Terminet, të plotësuar me mjekun, repartin dhe orën. Pas ruajtjes kthehet te kalendari.
- **Zhvendosja me tërheqje (drag & drop):** termini tërhiqet në një orë tjetër (me hap 5 minuta) ose, në pamjen ditore, te një mjek tjetër. Gjatë tërheqjes shfaqet ora e re; para ruajtjes kërkohet konfirmim.
  - Te i njëjti mjek ruhet gjatësia e terminit; te një mjek tjetër vlen gjatësia e vizitës së tij dhe reparti i tij.
  - Vlejnë të gjitha rregullat e rezervimit: orari i punës, mbivendosja te mjeku dhe te pacienti, caktimi në objekt, dhe mjeku zhvendos vetëm terminet e veta.
  - Nuk zhvendosen terminet e përfunduara, të anuluara ose ku pacienti nuk erdhi, dhe as në të kaluarën.
- **Mjeku** sheh vetëm kalendarin e vet.
- **API:** `GET api/Appointments/calendar?from=&to=&doctorIds=` (deri në 14 ditë, deri në 30 mjekë) dhe `PUT api/Appointments/{id}/reschedule`.
- **Pa migrim:** përdoren tabelat ekzistuese të termineve, oraret javore dhe gjatësia e vizitës.
- **Verifikimi:**
  - 166 teste, 4 të reja: pjesa e dukshme e ditës, kalendari me orare dhe termine, mjeku që sheh vetëm veten, kufiri 14 ditë, zhvendosja që ruan gjatësinë, refuzimet (mbivendosje, jashtë orarit, në të kaluarën, termin i përfunduar), zhvendosja te një mjek tjetër;
  - build-i i Angular kaloi.
- **Faqja nuk u pa në browser.** Tërheqja me miun duhet provuar sidomos në Chrome dhe Edge.

## 31. Faza 24: stoku sipas objektit (P1)

- **Seritë e stokut kanë tani objektin** (`StockBatches.FacilityId`). Me një objekt të zgjedhur në shiritin sipër:
  - shitja dhe dhënia e barnave me recetë marrin vetëm nga seritë e atij objekti (FEFO);
  - lista e barnave, sasia në stok, seritë dhe panelet e farmacisë (barnat nën nivel, seritë që skadojnë) tregojnë vetëm atë objekt;
  - lëvizja manuale e stokut refuzohet për seritë e një objekti tjetër.
  - Me "të gjitha objektet" shihet stoku i gjithë spitalit.
- **Stoku i ri** (seri manuale ose faturë blerjeje, edhe nga pranimi i porosive) shkon te objekti aktiv. Nëse spitali ka vetëm një objekt, shkon aty automatikisht. Nëse ka disa dhe nuk është zgjedhur asnjë, sistemi kërkon të zgjidhet objekti.
- **Ndarja sipas spitalit:** seritë e një objekti shihen vetëm nga spitali i tij. Para kësaj stoku nuk ndahej fare sipas spitalit.
- **Faqja e re "Stoku sipas objektit"** (`/pharmacy/stock-by-facility`, me lidhje nga faqja e stokut):
  - tabelë me çdo bar dhe sasinë e përdorshme (pa skaduar) në çdo objekt, kolonën "Pa objekt" dhe totalin; sasitë zero dalin me të kuqe;
  - klikimi i një bari hap seritë e tij; çdo seri mund të **zhvendoset** plotësisht ose pjesërisht te një objekt tjetër, me shënim.
  - Seria, skadimi dhe kostoja shkojnë bashkë me sasinë; një transferim i dytë i së njëjtës seri bashkohet me të parën.
  - Ruhen dy lëvizje stoku (lloje të reja `TransferOut` dhe `TransferIn`).
  - Zhvendosja bëhet nga SuperAdmin, HospitalAdmin, Farmacisti dhe Menaxheri.
- **Stoku ekzistues:** migrimi ia cakton secilës seri objektin e lëvizjes së parë që e ka (blerjet e ruajnë). Kur në databazë ka vetëm një spital, gjithçka që mbetet shkon te objekti kryesor i tij. Çfarë mbetet pa objekt përdoret kudo, si më parë, dhe faqja e re e tregon me paralajmërim dhe butonin "Cakto". Në databazën lokale të 23 seritë shkuan te "Qendra Kryesore".
- **Mbetet hospital-wide:** sugjerimet e porosive, raporti i vlerës së stokut dhe njoftimi i skadimeve. Transferet me kërkesë, dërgim dhe pranim (P2) mbeten për më vonë.
- **API:** `GET api/Stock/by-facility?search=`, `POST api/Stock/transfers`. Seritë e një bari tani kthejnë edhe objektin.
- **Migrimi i ri:** `FacilityStock` (kolona `FacilityId` me indeks dhe FK te seritë, plus caktimi i serive ekzistuese). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 171 teste, 5 të reja: FEFO dhe sasia sipas objektit, objekti i stokut të ri (aktiv, i zgjedhur, i vetmi, refuzimi kur ka disa ose kur është i spitalit tjetër), transferimi i pjesshëm me dy lëvizje dhe bashkimi në të njëjtën seri, caktimi i serisë së vjetër, fshehja e stokut të spitalit tjetër;
  - build-i i Angular kaloi.
- **Faqja nuk u pa në browser.**

## 32. Faza 25: matrica e lejeve sipas rolit (P1)

- **Faqja e re "Lejet e roleve"** (`/admin/permissions`, për SuperAdmin dhe HospitalAdmin, me lidhje nga faqja e përdoruesve):
  - tabelë me rolet (HospitalAdmin, Menaxher, Recepsion, Mjek, Infermier, Laborator, Farmacist, Financë) dhe me modulet (pacientët, terminet, radha, vizitat, laboratori, shtrimet, faturimi, sigurimet, farmacia, raportet, stafi, administrimi);
  - për çdo modul veprimet shiko, krijo, ndrysho, fshi dhe aprovo, me numrin e endpoint-eve që mbulon secili;
  - çdo qelizë nis nga qasja që është në kod: e plotë, e pjesshme (vetëm disa endpoint-e) ose pa qasje;
  - klikimi kalon nga "si në kod" te "lejuar", pastaj te "ndaluar", pastaj prapë te "si në kod". Ndryshimi vlen menjëherë, si për API-në ashtu edhe për faqet;
  - butoni "Rikthe parazgjedhjet" fshin të gjitha ndryshimet e spitalit, pas konfirmimit.
- **Si zbatohet:**
  - Rolet e shkruara te kontrollerët mbeten parazgjedhja. Kontrolleri i caktohet modulit, ndërsa veprimi del nga metoda HTTP: GET = shiko, POST = krijo, PUT/PATCH = ndrysho, DELETE = fshi.
  - Tri veprime kanë lejen "aprovo": validimi i rezultateve të laboratorit, bashkimi i pacientëve të dyfishtë dhe lëshimi i notës së kreditit.
  - Një ndryshim vlen vetëm për rolin e vet. Përdoruesi me disa role lejohet kur e lejon cilido prej tyre.
  - SuperAdmin nuk preket. HospitalAdmin e ruan gjithmonë modulin e administrimit, që të mos mbyllet jashtë.
  - Pa asnjë ndryshim, sjellja është e njëjtë me atë para kësaj faze.
  - Ndryshimet ruhen për çdo spital dhe mbahen në memorie për 5 minuta; ruajtja e një ndryshimi e pastron menjëherë.
  - Çdo ndryshim regjistrohet në auditim (`PermissionChanged`).
- **Faqet:** guard-i i rrugëve merr parasysh modulet e hapura ose të mbyllura për rolin (`GET api/permissions/me`). Menutë anësore mbeten të menaxhuara nga databaza (Admin → Menutë); matrica kontrollon qasjen, jo pamjen e menysë.
- **API:**
  - `GET api/permissions/matrix`;
  - `PUT api/permissions/matrix` (rol, leje, lejuar/ndaluar/null);
  - `POST api/permissions/matrix/reset`;
  - `GET api/permissions/me`.
- **Migrimi i ri:** `RolePermissions` (tabela `RolePermissionOverrides`, unike sipas spitalit, rolit dhe lejes). U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Verifikimi:**
  - 175 teste, 4 të reja:
    - vendimi me dhe pa ndryshime;
    - katalogu i ndërtuar nga kontrollerët e vërtetë;
    - ruajtja, auditimi dhe rikthimi;
    - lejet e përdoruesit për faqet.
  - Kontroll në API-në lokale me token-e të nënshkruara lokalisht:
    - Recepsionit iu ndalua faturimi: spitali 1 ktheu 403, spitali tjetër 200;
    - Infermierit iu lejua farmacia: shikimi ktheu 200, por krijimi i barit mbeti 403.
    - Rreshtat e provës u fshinë.
  - Build-i i Angular kaloi.
- **Faqja nuk u pa në browser.**

## 33. Faza 26: njoftimi për vlerat kritike laboratorike (P2)

- **Kufijtë kritikë për çdo analizë:** te katalogu i analizave ka dy fusha të reja, "Kritike poshtë (≤)" dhe "Kritike lart (≥)". Një rezultat numerik në këta kufij ose përtej tyre shënohet automatikisht **Kritik**, edhe kur tekniku ka zgjedhur "Normal", "I lartë" ose "I ulët". Teknikut i mbetet edhe mundësia ta shënojë vetë një rezultat si kritik, p.sh. një rezultat me tekst.
- **Alarmi krijohet sapo futet rezultati**, pa pritur validimin:
  - i drejtohet mjekut që e porositi analizën, ose mjekut të vizitës kur porosia nuk ka mjek;
  - mjeku merr edhe një email të shkurtër **pa të dhëna të pacientit**, që të hapë sistemin;
  - kur tekniku e korrigjon rezultatin para se ta shohë kush, alarmi tërhiqet;
  - kur ndryshon vlera, por mbetet kritike, alarmi përditësohet pa dërguar email të dytë;
  - e njëjta vlerë e futur sërish pas konfirmimit nuk e alarmon mjekun dy herë.
- **Shiriti i kuq në krye të çdo faqeje:**
  - mjeku sheh vlerat kritike të veta që presin konfirmim;
  - laboratori dhe administratorët shohin ato që askush nuk i ka konfirmuar brenda **15 minutave**, si dhe ato pa mjek, me shënimin "telefononi mjekun";
  - sistemi e kontrollon çdo minutë, por vetëm kur skeda e browser-it është e hapur para përdoruesit;
  - shiriti nuk mbyllet me dorë, zhduket vetëm pas konfirmimit.
  - Vlerat kritike dalin edhe te njoftimet (zilja) e mjekut.
- **Faqja e re "Vlerat kritike"** (`/diagnostics/critical-values`):
  - në krye ato në pritje, me minutat që kanë kaluar, pastaj historia e 30 ditëve;
  - mjeku që e porositi analizën konfirmon "E pashë";
  - laboratori ose administratori shënon "U njoftua me telefon" ose "personalisht". Emri i personit që e mori vlerën është i detyrueshëm (përsëritja e vlerës);
  - mund të shtohet një shënim, p.sh. "pacienti u thirr";
  - ruhen koha, kush e konfirmoi, mënyra dhe kujt iu tha.
  - Një mjek tjetër nuk mund ta konfirmojë alarmin.
- **Jashtë matricës së lejeve:** nëse moduli i laboratorit mbyllet për një rol, vlerat kritike nuk i fshihen mjekut që e porositi analizën, as në API, as te faqja.
- **API:**
  - `GET api/lab-critical-alerts?openOnly=&days=`;
  - `GET api/lab-critical-alerts/mine` (për shiritin);
  - `POST api/lab-critical-alerts/{id}/acknowledge`.
  - Katalogu i analizave (`api/Diagnostics/tests`) tani pranon dhe kthen `criticalLow` dhe `criticalHigh`.
- **Migrimi i ri:** `LabCriticalValues`:
  - kolonat `CriticalLow` dhe `CriticalHigh` te `DiagnosticTests`;
  - tabela `LabCriticalAlerts`, e ndarë sipas spitalit përmes pacientit.
  - U zbatua në databazën lokale. Skripti `migrate-2026-12-05.sql` u rigjenerua.
- **Kufijtë duhen plotësuar nga laboratori** për analizat që i kanë, p.sh. kaliumi ≤ 2.5 dhe ≥ 6.5 mmol/L. Pa kufij, alarmi krijohet vetëm kur tekniku e shënon rezultatin si kritik.
- **Verifikimi:**
  - 179 teste, 4 të reja:
    - kufijtë kritikë në rregullat e shënimit;
    - alarmi, email-i pa të dhëna, përditësimi dhe tërheqja;
    - shiriti i mjekut dhe i laboratorit pas 15 minutave, konfirmimi dhe refuzimet;
    - porosia pa mjek me telefonatë të detyrueshme.
  - Build-i i Angular kaloi.
- **Faqja nuk u pa në browser.**

## 34. Faza 27: kontrolli i alergjive dhe ndërveprimeve gjatë dhënies (P2)

- **Rregullat e ndërveprimeve** (`DrugInteractionRules`):
  - një listë e shkurtër dhe e lexueshme me çiftet e grupeve të barnave që shkaktojnë më shpesh dëm, secila me rëndësinë dhe efektin në shqip. Shembuj:
    - varfarina ose antikoagulantët e rinj me NSAID, makrolide, kinolone, azole ose metronidazol (gjakderdhje);
    - ACE/ARB me spironolakton ose kalium (hiperkalemi);
    - SSRI me tramadol ose MAOI (sindromë serotoninergjike);
    - statinat me klaritromicinë (rabdomiolizë);
    - opioidët me benzodiazepina (depresion i frymëmarrjes);
    - metotreksati me NSAID ose kotrimoksazol;
    - nitratet me sildenafil;
    - alopurinoli me azatioprinë.
  - Emrat krahasohen sipas emrit dhe emrit gjenerik, me shkrimin shqip dhe anglisht (varfarin = warfarin, diklofenak = diclofenac).
  - Nuk është bazë e plotë të dhënash barnash: paralajmëron për kombinimet më të rrezikshme, ndërsa vendimi mbetet te mjeku ose farmacisti.
- **Rëndësia:**
  - **E moderuar:** vetëm shfaqet;
  - **E rëndësishme** dhe **e kundërindikuar:** për të vazhduar duhet shkruar një arsye, njësoj si te alergjitë.
- **Terapia aktuale e pacientit:**
  - recetat e 30 ditëve të fundit që nuk janë anuluar, përveç recetës që po shkruhet ose po jepet;
  - urdhrat aktivë të barnave te shtrimi, për sa kohë pacienti nuk është lëshuar.
  - Kontrollohen edhe barnat brenda së njëjtës recetë ose shitje.
- **Ku kontrollohet:**
  - **Kur shkruhet receta:** mjeku sheh alergjitë dhe ndërveprimet ndërkohë që shkruan. Për një alergji ose një ndërveprim të rëndësishëm duhet arsye, e cila ruhet te receta.
  - **Kur jepet receta në farmaci:** kontrolli bëhet sërish, sepse terapia mund të ketë ndryshuar. Farmacisti sheh edhe arsyen e mjekut dhe, nëse ka paralajmërim që kërkon arsye, duhet të shkruajë arsyen e vet.
  - **Kur farmacia i shet barna drejtpërdrejt një pacienti:** i njëjti kontroll dhe e njëjta arsye. Dhënia e recetës nuk kontrollohet dy herë; ky shënim nuk mund të dërgohet nga browser-i.
  - Çdo dhënie ose shitje pavarësisht paralajmërimit regjistrohet në ditarin e auditimit (`MedicationSafetyOverride`), me pacientin, arsyen dhe paralajmërimet.
- **API:**
  - `POST api/patients/{id}/allergies/safety-check` (`productIds`, `excludePrescriptionId`) kthen alergjitë dhe ndërveprimet;
  - dhënia e recetës dhe shitja pranojnë `safetyOverrideReason`;
  - përgjigjja 409 përmban tani `allergyConflicts` dhe `interactions`.
- **Pa migrim:** arsyet ruhen te receta (fusha ekzistuese) dhe te ditari i auditimit.
- **Mbetet:** urdhrat e barnave te shtrimi ende nuk kontrollohen kur mjeku i shkruan. Tani për tani ata merren parasysh vetëm si terapi aktuale.
- **Verifikimi:**
  - 183 teste, 4 të reja:
    - rregullat në shqip dhe anglisht, renditja dhe kundërindikimi;
    - mjeku dhe pastaj farmacisti që duhet të japin arsye, me regjistrimin në auditim;
    - shitja direkte, dhe shënimi që nuk pranohet nga një kërkesë;
    - urdhrat aktivë të shtrimit si terapi aktuale derisa ndalen.
  - Build-i i Angular kaloi.
- **Faqet nuk u panë në browser.**

## 35. Faza 28: përmbledhja e pacientit në një faqe (P2)

- **Skeda e re "Përmbledhja"** është tani skeda e parë e kartelës së pacientit. Përmban:
  - mosha, grupi i gjakut dhe sëmundjet kronike;
  - **alergjitë aktive**, ato më të rëndat në krye, plus shënimi i vjetër me tekst të lirë derisa të kalojë në listë;
  - **diagnozat e 12 muajve të fundit** nga vizitat dhe shtrimet. E njëjta diagnozë ICD bashkohet, me datën e fundit dhe sa herë është vënë;
  - **terapia aktuale:** urdhrat aktivë të shtrimit dhe recetat e 30 ditëve të fundit (i njëjti përkufizim si te kontrolli i ndërveprimeve);
  - **vitalet e fundit**, me shigjetë kur tensioni ose pulsi ka ndryshuar nga matja e mëparshme, dhe NEWS2;
  - **12 rezultatet e fundit laboratorike:** ato jashtë normës me të kuqe, dhe ato pa validuar me shënim;
  - **5 vizitat e fundit** dhe 3 terminet e ardhshme;
  - shtrimi aktual (reparti, shtrati, diagnoza, mjeku) dhe vlerat kritike që presin konfirmim.
- **API:** `GET api/Patients/{id}/summary`, me të njëjtat role si historia e pacientit. Pacientët e spitalit tjetër nuk gjenden.
- **Pa migrim.**
- **Verifikimi:**
  - 185 teste, 2 të reja;
  - build-i i Angular kaloi;
  - faqja nuk u pa në browser.

## 36. Faza 29: përmirësimet e validimeve (P2)

- **Problemi.** 44 nga 115 komandat nuk kishin validator. Një tekst më i gjatë se kolona jepte gabim databaze (500) në vend të një mesazhi të qartë, dhe disa kontrolle bëheshin vetëm në handler, pas leximit të të dhënave.
- **Çfarë u shtua** (`Common/Validation/MissingValidators.cs`, 25 validatorë):
  - id-të > 0 dhe enum-et e vlefshme për statuset e takimeve, shtretërve, referimeve, porosive të blerjes dhe radhës;
  - gjatësitë maksimale sipas kolonave: arsyet e anulimit, transferimit, ndalimit të terapisë dhe kapërcimit të sigurisë (500), shënimi i referimit (1000), barkodi i mostrës, mënyra e pagesës, specialiteti dhe licenca e mjekut, salla e radhës;
  - bashkimi i pacientëve: një pacient nuk bashkohet me veten;
  - orari javor: dita 0–6 pa përsëritje, ora HH:mm, mbarimi pas fillimit;
  - kohëzgjatja e vizitës 5–240 minuta (edhe forma e mjekut u përshtat);
  - rregullat e të ardhurave: përqindjet 0–100 me shumë 100%, maksimumi i vizitave jo nën minimumin;
  - menytë: çelësi vetëm me shkronja, shifra dhe `._-`, lidhja fillon me `/`;
  - gjuhët: kod si `sq` ose `sr-Latn`, gjuha e paracaktuar duhet të jetë aktive; përkthimet: çelësi ≤ 200, vlera ≤ 1000, deri në 5000 njëherësh;
  - dhënia e recetës: sasitë ≥ 0; dërgimi i kërkesave te sigurimi: 1–500 kërkesa.
- **Mesazhet** janë në `sq.json` (18 të reja).
- **Pa migrim.**
- **Verifikimi:**
  - 190 teste, 5 të reja (`InputValidationTests`);
  - menytë ekzistuese në databazën lokale i plotësojnë rregullat e reja.

## 37. Faza 30: shabllonet dhe të preferuarat e mjekut (P2)

- **Qëllimi.** Mjeku shkruan më shpejt vizitën dhe recetën: diagnozat dhe barnat që përdor më shpesh janë një klik larg, dhe teksti i zakonshëm (ankesa, anamneza, ekzaminimi, diagnoza) vjen nga një shabllon.
- **Të preferuarat** (`ClinicalFavorite`, personale për çdo përdorues):
  - diagnoza me kod ICD-10, ose bar me dozimin e zakonshëm (doza, frekuenca, kohëzgjatja, sasia, udhëzimet);
  - deri në 50 për çdo lloj; ruajtja përsëri e të njëjtit bar përditëson dozimin;
  - përveç të ruajturave, sistemi sugjeron 8 diagnozat dhe 8 barnat që mjeku ka përdorur më shpesh në 180 ditët e fundit (nga vizitat dhe recetat e veta), me dozimin e shkruar më shpesh;
  - të preferuarat e një mjeku të tjerët nuk i shohin (as nuk i fshijnë).
- **Shabllonet** (`ClinicalTemplate`):
  - personale, ose të përbashkëta për spitalin ose vetëm për një departament;
  - të përbashkëtat i krijojnë dhe i ndryshojnë vetëm SuperAdmin, HospitalAdmin dhe Manager;
  - në vizitë shfaqen vetëm shabllonet aktive: të vetat, ato për gjithë spitalin dhe ato të departamentit të mjekut.
- **Në ekran:**
  - formulari i vizitës ka tani zgjedhësin ICD-10 (kodi ruhej në backend, por formulari nuk e dërgonte), çipat e diagnozave të preferuara dhe zgjedhjen e shabllonit; shablloni shton tekstin pa fshirë atë që është shkruar;
  - te receta, çipat e barnave të preferuara mbushin rreshtin me dozimin; ylli në rresht e ruan barin me dozimin e shkruar;
  - faqja e re `/visits/templates` ("Shabllonet klinike", në meny për mjekët dhe administratorët) për shabllonet dhe të preferuarat.
- **API:** `api/clinical-favorites` (pjesë e modulit "visits" në matricën e lejeve).
- **Migrimi:** `ClinicalFavoritesAndTemplates` (përfshirë në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 195 teste, 5 të reja (`ClinicalFavoritesTests`);
  - build-i i Angular kaloi; faqja nuk u pa në browser (API nuk ishte në punë).

## 38. Faza 31: detyrat e turnit dhe dorëzimi i turnit (SBAR) (P2)

- **Turnet** sipas orës së klinikës: mëngjes 07–15, pasdite 15–23, natë 23–07 (nata i përket ditës kur fillon).
- **Faqja "Turni i infermierisë"** (`/inpatient/shift`, në meny për infermierët, mjekët dhe administratorët), për çdo pacient të shtruar në repart:
  - shtrati, mosha, dita e shtrimit, diagnoza, NEWS2 i fundit dhe alergjitë;
  - dozat e turnit nga kartela e barnave (MAR): të dhëna / të planifikuara, për t'u dhënë, me vonesë (mbi 1 orë), të padhëna (refuzuar, pezulluar, humbur);
  - detyrat e turnit, me ato të vonuara të theksuara;
  - dorëzimi nga turni i kaluar dhe dorëzimi i turnit aktual.
  - Lart: përmbledhja (doza dhe detyra me vonesë, dorëzime pa konfirmuar), filtrimi sipas repartit dhe zgjedhja e një turni të kaluar.
- **Detyrat** (`NursingTask`): vitalet, kujdesi, procedurat, vëzhgimi etj., me orë dhe përsëritje opsionale çdo 1–72 orë.
  - Kur kryhet ose anashkalohet, krijohet e radhës sipas ritmit të orarit (pa krijuar një nga një ato që kanë kaluar).
  - Anashkalimi kërkon arsye; një detyrë mund të tërhiqet.
  - Barnat nuk janë detyra: ato vijnë nga MAR.
- **Dorëzimi SBAR** (`NursingHandover`):
  - drafti plotësohet nga kartela. S: pacienti, shtrati, dita, diagnoza. B: arsyeja e shtrimit, sëmundjet kronike, alergjitë, terapia aktive. A: vitalet e fundit me NEWS2, dozat e padhëna ose të paregjistruara në turn, shënimi i fundit. R: detyrat me vonesë dhe të turnit të ardhshëm, dozat e turnit të ardhshëm, dhe paralajmërim kur NEWS2 është i rritur;
  - infermieri e kontrollon dhe e ruan, dhe mund ta korrigjojë derisa ta konfirmojë infermieri i radhës;
  - autori nuk mund ta konfirmojë dorëzimin e vet.
- **API:** `api/nursing` (moduli "inpatient" në matricën e lejeve).
- **Migrimi:** `NursingTasksAndHandover` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 199 teste, 4 të reja (`NursingShiftTests`);
  - build-i i Angular kaloi; faqja nuk u pa në browser.

## 39. Faza 32: zbritjet me aprovim, shpenzimet, mbyllja ditore dhe eksporti (P2)

- **Zbritjet në faturë** (`InvoiceDiscount`):
  - me përqindje ose me shumë fikse, gjithmonë me arsye;
  - brenda limitit të rolit zbatohen menjëherë; mbi limit presin aprovimin e menaxherit;
  - limitet vendosen te "Cilësimet e spitalit": recepsioni 10% dhe financat 25% si parazgjedhje; SuperAdmin, HospitalAdmin dhe Manager nuk kanë limit;
  - zbritja nuk mund të jetë më e madhe se sa ka mbetur për t'u paguar (totali − pjesa e sigurimit − e paguara); për shumat e paguara përdoret nota e kreditit;
  - nuk lejohet kur fatura ka plan këstesh aktiv, as kur një zbritje tjetër është në pritje;
  - zbritja e aprovuar ulet nga totali i faturës (`DiscountAmount`), statusi i faturës rillogaritet, dhe PDF-ja e faturës e tregon si rresht "Zbritja";
  - te detajet e faturës ka kartë "Zbritjet"; faqja `/billing/discounts` (vetëm për aprovuesit) liston kërkesat në pritje dhe historikun. Refuzimi kërkon shënim.
- **Shpenzimet** (`/billing/expenses`):
  - kategoritë (qiraja, pagat, shërbimet komunale, materiali mjekësor, mirëmbajtja, pajisjet, taksat, të tjera) krijohen vetë herën e parë dhe mund të ndryshohen, me kod llogarie opsional;
  - çdo shpenzim ka datën, përshkrimin, shumën, përfituesin ose furnitorin, numrin e dokumentit, afatin e pagesës dhe shënime;
  - pagesa bëhet menjëherë ose më vonë; pagesa me para të gatshme lidhet me arkën e hapur të përdoruesit dhe ul bilancin e pritur të arkës;
  - nuk lejohen data në të ardhmen; shuma e një shpenzimi të paguar nga arka nuk ndryshon më;
  - filtrimi sipas periudhës, kategorisë, statusit dhe tekstit, me totalet dhe ndarjen sipas kategorisë.
- **Mbyllja ditore** (`/billing/daily-close`):
  - përmbledhja e ditës: faturuar, zbritjet, notat e kreditit, arkëtimet sipas mënyrës, kthimet, shpenzimet sipas kategorisë, paratë e gatshme hyrëse dhe dalëse, ndërrimet e arkës dhe diferenca;
  - dita mbyllet vetëm kur të gjitha ndërrimet e arkës së asaj dite janë mbyllur; mbyllja ruan totalet dhe kyç shpenzimet e ditës;
  - rihapja lejohet vetëm për HospitalAdmin dhe SuperAdmin.
- **Eksporti për kontabilitet:** skedar CSV (me pikëpresje, UTF-8) për një periudhë deri në një vit, me faturat, zbritjet, notat e kreditit, pagesat, kthimet, shpenzimet dhe pagesat e shpenzimeve. Vlerat që fillojnë me `= + - @` neutralizohen që Excel të mos i ekzekutojë si formula.
- **Menyja:** grupi i ri "Financat" (shpenzimet, mbyllja ditore, aprovimi i zbritjeve).
- **API:** `api/invoice-discounts` dhe `api/expenses` (moduli "billing" në matricën e lejeve).
- **Migrimi:** `FinanceDiscountsExpensesDailyClose` (në `migrate-2026-12-05.sql`); spitalet ekzistuese marrin limitet 10% dhe 25%.
- **Verifikimi:**
  - 204 teste, 5 të reja (`FinanceTests`);
  - build-i i Angular kaloi; faqet nuk u panë në browser (API nuk ishte në punë).

## 40. Faza 33: transferet me kërkesë, kthimet te furnitori, shlyerjet dhe barkodi (P2)

- **Transferet mes objekteve** (`/pharmacy/transfers`, në menynë e farmacisë):
  - objekti pranues kërkon produktet dhe sasitë nga një objekt tjetër i të njëjtit spital;
  - objekti dërgues e dërgon të gjithë sasinë ose më pak; seritë merren sipas skadimit më të afërt (FEFO), kurrë të skaduarat; mungesa e stokut refuzohet me mesazh të qartë;
  - gjatë rrugës sasia nuk numërohet në asnjë objekt, por çdo seri ruhet (numri, skadimi, kostoja);
  - objekti pranues konfirmon: seritë kalojnë te raftet e tij me të njëjtin numër, skadim dhe kosto, dhe regjistrohen lëvizjet hyrëse;
  - vetëm objekti dërgues dërgon dhe vetëm pranuesi konfirmon (sipas objektit të zgjedhur lart);
  - anulimi kërkon arsye; një transfer i dërguar, kur anulohet, i kthen seritë te dërguesi.
  - Transferimi i drejtpërdrejtë i një serie te "Stoku sipas objektit" mbetet si më parë.
- **Kthimet te furnitori dhe shlyerjet** (`/pharmacy/write-offs`):
  - lista e serive të skaduara dhe që skadojnë brenda 30–180 ditëve, me vlerën me kosto;
  - seritë e zgjedhura shlyhen (të skaduara, të dëmtuara, tjetër) ose i kthehen furnitorit, me arsye, sasi dhe dokumentin e furnitorit;
  - "Skaduar" pranohet vetëm për seri që kanë skaduar vërtet; sasia nuk e kalon stokun; të gjitha seritë e një dokumenti janë në të njëjtin objekt;
  - numrat e dokumenteve: `SH-vit-nr` për shlyerjet, `KF-vit-nr` për kthimet;
  - vlera hyn në eksportin për kontabilitet: `STOCK_WRITE_OFF` si humbje (llogaria `STOCK_LOSS`) dhe `SUPPLIER_RETURN` si kredi nga furnitori (`SUPPLIER_CREDIT`).
- **Barkodi:**
  - produkti ka fushë barkodi (EAN/GTIN), unike në katalog;
  - fusha e skanimit pranon skanerët e dorës (shkruajnë kodin dhe Enter) dhe, në telefonat dhe shfletuesit që e mbështesin, kamerën;
  - në shitjen e farmacisë skanimi e shton produktin në shportë (ose rrit sasinë) dhe paralajmëron kur stoku i objektit nuk mjafton;
  - në pranimin e faturës së blerjes skanimi zgjedh produktin; në kërkesën e transferit e shton atë;
  - kërkimi i produkteve gjen edhe sipas barkodit.
  - Inventarizimi (numërimi fizik) është P1 dhe ende nuk është ndërtuar; skanimi do t'i shtohet kur të ndërtohet.
- **Kontrolli i alergjive dhe ndërveprimeve** gjatë dhënies ishte ndërtuar më parë (receta dhe shitja e farmacisë).
- **Rregullim:** regjistrimi manual i lëvizjes së stokut pranon tani vetëm blerje, rregullim, shitje dhe kthim nga pacienti; më parë një "transfer dalës" i regjistruar aty e shtonte stokun në vend që ta ulte.
- **API:** `api/stock-transfers`, `api/stock-write-offs` dhe `GET api/products/scan?code=` (moduli "pharmacy" në matricën e lejeve).
- **Migrimi:** `PharmacyTransfersWriteOffsBarcode` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 208 teste, 4 të reja (`PharmacyStockFlowTests`);
  - build-i i Angular kaloi; faqet dhe kamera nuk u provuan në browser (API nuk ishte në punë).

## 41. Faza 34: orari i stafit, kujdestaritë dhe pushimet (P2)

- **Faqja "Orari i stafit"** (`/staff/roster`, në meny për të gjithë stafin):
  - java për çdo punonjës aktiv të spitalit, me turnet (mëngjes, pasdite, natë, ditë, kujdestari, orar tjetër), orët e javës dhe pushimet;
  - lart për çdo ditë: sa veta janë në turn, sa në pushim dhe kush është kujdestar;
  - filtrimi sipas llojit të stafit dhe lëvizja javë pas jave.
- **Turnet** i planifikojnë vetëm HospitalAdmin, Manager dhe SuperAdmin:
  - oret shkruhen sipas orës së klinikës; mbarimi jo pas fillimit është të nesërmen (nata, kujdestaria 24 orë);
  - një punonjës nuk mund të ketë dy turne që mbivendosen, as turn gjatë pushimit të aprovuar;
  - "Kopjo në javën tjetër" kopjon turnet e javës me të njëjtat orë dhe anashkalon ato që do të përplaseshin ose do të binin në pushim.
- **Pushimet** (vjetor, mjekësor, pa pagesë, trajnim, tjetër):
  - çdo punonjës me llogari të lidhur kërkon pushim për vete; menaxheri mund ta regjistrojë për dikë tjetër dhe ai aprovohet menjëherë;
  - menaxheri aprovon ose refuzon (refuzimi kërkon shënim); askush nuk vendos për pushimin e vet;
  - kur në ato ditë ka turne, aprovimi refuzohet derisa menaxheri të zgjedhë "Hiq turnet e saj";
  - pushimi tërhiqet nga vetë punonjësi ose menaxheri, derisa nuk ka mbaruar.
- **API:** `api/staff-roster` (moduli "staff" në matricën e lejeve).
- **Migrimi:** `StaffRosterShiftsLeaves` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 211 teste, 3 të reja (`StaffRosterTests`);
  - build-i i Angular kaloi; faqja nuk u pa në browser (API nuk ishte në punë).

## 42. Faza 35: regjistri i dhomave dhe pajisjeve me mirëmbajtje (P2)

- **Faqja "Dhomat dhe pajisjet"** (`/admin/assets`, në meny për SuperAdmin, HospitalAdmin dhe Manager):
  - kartat lart: dhomat (të lira, jashtë përdorimit), pajisjet (me defekt), mirëmbajtja e vonuar, ajo në afat 30 ditësh dhe garancitë që mbarojnë;
  - tri skeda: pajisjet (filtrim sipas njësisë, statusit dhe kërkimi me emër, nr. inventarit ose serial), mirëmbajtja në afat (të vonuarat, 7, 30 ose 90 ditë) dhe dhomat.
- **Dhomat:**
  - njësia, departamenti, emri, kodi, lloji (kabinet, procedura, sallë operacioni, laborator, imazheri, repart, depo, zyrë, tjetër), kati, shënimi;
  - emri dhe kodi janë unikë brenda njësisë; një dhomë me pajisje nuk zhvendoset në njësi tjetër pa i nxjerrë ato më parë;
  - statusi: e lirë, në përdorim, në pastrim (i ndryshon çdo punonjës), në mirëmbajtje dhe jashtë shërbimit (vetëm menaxherët, me arsye).
- **Pajisjet:**
  - nr. inventarit unik në spital (ruhet me shkronja të mëdha), kategoria, prodhuesi, modeli, nr. serial, data e blerjes dhe garancia;
  - plani: "servis çdo N ditë"; pa datë të dhënë, servisi i ardhshëm llogaritet nga servisi i fundit, blerja ose sot;
  - statusi: në shërbim, në mirëmbajtje, me defekt, jashtë përdorimit; çdo punonjës mund të raportojë defekt (me arsye), pjesën tjetër e bëjnë menaxherët; nxjerrja jashtë përdorimit është përfundimtare dhe e heq nga plani.
- **Mirëmbajtja** (servis parandalues, riparim, kalibrim, inspektim):
  - data (jo në të ardhmen, jo para blerjes), tekniku ose kompania, kostoja, puna e kryer, statusi pas punës dhe servisi i ardhshëm;
  - vetëm regjistrimi më i ri e lëviz planin; një regjistrim më i vjetër i futur me vonesë mbetet vetëm histori;
  - riparimi e mban planin aktual; servisi tjetër e llogarit nga intervali kur nuk jepet datë;
  - historiku shfaqet për çdo pajisje.
- **API:** `api/assets` (moduli "administration" në matricën e lejeve).
- **Migrimi:** `RoomsEquipmentMaintenance` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 213 teste, 2 të reja (`RoomsEquipmentTests`);
  - build-i i Angular kaloi; faqja nuk u pa në browser (API nuk ishte në punë).

## 43. Faza 36: shabllonet e njoftimeve dhe kujtesat me SMS (P2)

- **Faqja "Shabllonet e njoftimeve"** (`/admin/notification-templates`, nën Administrimi, për SuperAdmin, HospitalAdmin dhe Manager):
  - tri njoftime: kujtesa për terminin (një ditë më parë), rezultatet gati (kur validohen analizat) dhe fatura e lëshuar (kur krijohet fatura te faturimi);
  - për secilin, email (subjekt + tekst) dhe SMS (deri në 480 karaktere), secili me çelës ndezur/fikur;
  - fushat futen me klikim: `{{patient}}`, `{{hospital}}`, `{{hospitalPhone}}`, `{{date}}`, `{{time}}`, `{{doctor}}`, `{{facility}}`, `{{address}}`, `{{orderNumber}}`, `{{invoiceNumber}}`, `{{amount}}` (sipas njoftimit);
  - një fushë e panjohur refuzohet edhe në faqe edhe në server; parapamja tregon tekstin me të dhëna shembull dhe sa SMS zë;
  - "Rikthe tekstin bazë" heq tekstin e spitalit.
- **Sjellja e paracaktuar nuk ndryshon:** vetëm email-i i kujtesës së terminit është i ndezur; SMS-të, rezultatet dhe fatura ndizen nga spitali.
- **Kujtesat e termineve** përdorin tani tekstin e spitalit dhe dërgohen edhe me SMS kur SMS-i është i ndezur dhe pacienti ka numër të vlefshëm (numri pastrohet; `00` bëhet `+`). Çdo njoftim shkon vetëm një herë për termin, analizë ose faturë.
- **Kanali SMS:** `HttpSmsSender` dërgon JSON `{ from, to, text }` me çelës Bearer te `Messaging:Sms:Url` (vetëm https). Pa URL kanali konsiderohet i pakonfiguruar dhe SMS-të shënohen "Skipped". Çelësi vendoset me user-secrets ose variabla mjedisi, jo në `appsettings.json`. Ofruesi me format tjetër do sender-in e vet.
- **Fatura nga farmacia dhe nga shtrimi** ende nuk dërgojnë njoftim; vetëm faturat e krijuara te faturimi.
- **API:** `api/notification-templates` (moduli "administration" në matricën e lejeve).
- **Migrimi:** `NotificationTemplates` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 216 teste, 3 të reja (`NotificationTemplatesTests`); testet e vjetra të kujtesave kalojnë pa ndryshim;
  - build-i i Angular kaloi; faqja nuk u pa në browser (API nuk ishte në punë).

## 44. Faza 37: siguria e llogarive (P2)

- **Sesionet:**
  - çdo hyrje hap një sesion (pajisja, IP, aktiviteti i fundit); token-i JWT mban çelësin e tij (`session_id`);
  - API pranon token-in vetëm sa kohë sesioni është i hapur, kështu që "Dil", "Dil nga pajisjet e tjera" dhe mbyllja nga administratori e ndalin token-in menjëherë në këtë server dhe brenda 30 sekondave kudo (kontrolli ruhet 30 sekonda);
  - token-at e lëshuar para këtij versioni vlejnë deri sa të skadojnë.
- **Ndryshimi i fjalëkalimit** nga profili mbyll sesionet e tjera; rivendosja nga administratori ose me lidhje email-i mbyll të gjitha dhe heq bllokimin.
- **Regjistri i hyrjeve:** çdo përpjekje ruhet (email-i i shkruar, rezultati, arsyeja: email i panjohur, fjalëkalim i gabuar, llogari e bllokuar, kod i gabuar; IP dhe pajisja).
- **Faqja "Siguria e llogarive"** (`/admin/security`, nën Administrimi, për SuperAdmin, HospitalAdmin, Manager):
  - kartat për 24 orët e fundit; llogaritë me 3+ dështime; regjistri me filtrim (email/IP, periudha, vetëm dështimet);
  - për çdo llogari: sesionet e hapura, mbyllja e njërit ose e të gjithave, zhbllokimi.
  - Administratori i spitalit sheh vetëm hyrjet dhe sesionet e spitalit të vet; email-et e panjohura (pa spital) i sheh vetëm SuperAdmin.
- **Profili** ka seksionin e sigurisë: hyrja me dy hapa, sesionet e hapura dhe 10 hyrjet e fundit të personit.
- **Hyrja me dy hapa (opsionale):**
  - aplikacion autentikimi (TOTP): çelësi shfaqet për t'u shtuar në aplikacion (ose lidhje `otpauth://`), konfirmohet me një kod dhe jep 10 kode rikuperimi njëpërdorimëshe;
  - në hyrje, pas fjalëkalimit kërkohet kodi; kodi i gabuar numërohet për bllokim si fjalëkalimi i gabuar;
  - fikja dhe kodet e reja kërkojnë fjalëkalimin. Kodi QR nuk shfaqet ende (nuk ka bibliotekë QR në projekt).
- **"Keni harruar fjalëkalimin?":**
  - dërgon me email një lidhje që vlen 2 orë (`/auth/reset-password`); përgjigja është e njëjtë edhe kur adresa nuk ka llogari;
  - lidhja ndërtohet nga `App:FrontendUrl` (ose origjina e parë CORS); email-i shkon përmes radhës së mesazheve, pra kërkon SMTP të konfiguruar.
- **Rregullime:**
  - `AddDefaultTokenProviders()` mungonte, prandaj rivendosja e fjalëkalimit nga administratori dështonte; tani funksionon;
  - rivendosja nga administratori kufizohet në përdoruesit e spitalit të tij dhe nuk prek llogaritë SuperAdmin/HospitalAdmin (përveç nga SuperAdmin); më parë një menaxher mund të rivendoste fjalëkalimin e çdo përdoruesi;
  - profili kërkonte minimum 6 karaktere ndërsa serveri 8; tani 8.
- **API:** `api/account-security`, `POST api/auth/logout|forgot-password|reset-password`, `api/profile/two-factor/*`, `POST api/users/{id}/unlock`.
- **Migrimi:** `AccountSecuritySessions` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 218 teste, 2 të reja (`AccountSecurityTests`);
  - build-i i Angular kaloi; hyrja, 2FA dhe lidhja e email-it nuk u provuan me API-n në punë.

## 45. Faza 38: foto e pacientit dhe kartela me kod QR (P2)

- **Foto e pacientit** në kartelën e pacientit (lart te "Patient details"):
  - ngarkim nga skedari ose foto me kamerën e kompjuterit (webcam) direkt nga shfletuesi;
  - fotoja zvogëlohet në shfletues deri në 600 px dhe ruhet si JPEG; serveri pranon vetëm PNG/JPEG/WebP deri në 1 MB dhe kontrollon nënshkrimin e skedarit;
  - ruhet në tabelë më vete (`PatientPhotos`), që listat e pacientëve të mos e ngarkojnë; i nënshtrohet filtrit të spitalit si pacienti.
- **"Printo kartelën e pacientit"**: PDF në madhësinë e kartës bankare (85,6 × 54 mm) me logon dhe ngjyrën e spitalit, foton, emrin, numrin e kartelës, datëlindjen, grupin e gjakut dhe një kod QR.
  - Kodi QR mban vetëm numrin e kartelës (asnjë të dhënë tjetër personale); gjenerohet me bibliotekën QRCoder 1.4.2 (MIT), nivel korrigjimi M.
- **Skanimi i kartelës** te lista e pacientëve: skaneri (si tastierë) ose kamera e telefonit/tabletës (ku shfletuesi e mbështet) e hap direkt kartelën e pacientit; numri i panjohur njoftohet. Skanimi me kamerë njeh tani edhe kodet QR.
- **Kujtesat me SMS** janë ndërtuar në fazën 36 (shabllonet e njoftimeve).
- **API:** `GET|POST|DELETE api/patients/{id}/photo`, `GET api/patients/{id}/card` (moduli "patients").
- **Migrimi:** `PatientPhotos` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 220 teste, 2 të reja (`PatientPhotoCardTests`, përfshirë gjenerimin e PDF-së);
  - karta u gjenerua dhe u pa si PDF;
  - build-i i Angular kaloi; kamera dhe skanimi nuk u provuan në browser.

## 46. Faza 39: mesazhe në portal, qasje familjare dhe njoftime (P2)

- **Mesazhe të sigurta pacient ↔ klinikë** (faqja "Mesazhet" në portal):
  - pacienti hap një bisedë me temë (të përgjithshme, termin, rezultate, recetë, pagesa), për klinikën në përgjithësi ose për një mjek të caktuar (vetëm mjekët që pranojnë termine online në atë spital);
  - së shumti 5 biseda të hapura njëkohësisht, mesazhi deri në 4000 shenja; nëse pacienti shkruan në një bisedë të mbyllur, ajo rihapet;
  - kur klinika përgjigjet, pacienti merr një **e-mail që nuk e përmban përgjigjen**, vetëm temën ("Keni një mesazh të ri..."). Teksti ndryshohet te "Shabllonet e njoftimeve" (lloji i ri "Mesazh i ri në portal"; e-mail-i aktiv si parazgjedhje, SMS-i jo). Nëse një njoftim është ende në pritje, nuk shtohet një i dytë.
- **Inbox-i i stafit** (menyja e re "Mesazhet e pacientëve", `/portal-messages`):
  - recepsioni, infermierët, menaxheri dhe administratori shohin të gjitha bisedat e spitalit; mjeku (pa rol tjetër) sheh vetëm ato që i drejtohen atij ose klinikës në përgjithësi;
  - filtrat: të hapura, të palexuara, të mbyllura, të gjitha; përgjigje me opsionin "mbyll pas përgjigjes"; mbyllje/rihapje; kalimi i bisedës te një mjek.
- **Qasja familjare:**
  - në kartelën e pacientit, recepsioni (ose menaxheri/administratori) lidh një anëtar të familjes me numrin e kartelës dhe lidhjen (p.sh. nëna e fëmijës);
  - në portal, prindi zgjedh në krye kartelën e kujt të shohë; një shirit e tregon qartë kur po shihet kartela e dikujt tjetër;
  - lidhja kontrollohet në server në çdo kërkesë (header `X-Portal-Patient`); kur hiqet lidhja, qasja përfundon menjëherë. Lidhja vlen vetëm në një drejtim, vetëm brenda të njëjtit spital, pa lidhje me vetveten, së shumti 10 për llogari.
- **Njoftimet në portal** (zilja në krye): përgjigjet e palexuara, rezultatet e validuara në 14 ditët e fundit, terminet në 48 orët e ardhshme dhe faturat e papaguara. Llogariten në çdo hapje, kështu që nuk ka çka të pastrohet.
- **Navigimi i portalit** tani përkthehet (shqip/anglisht) si pjesa tjetër e aplikacionit.
- **API:**
  - portali: `GET api/portal/family`, `GET api/portal/notices`, `GET|POST api/portal/messages`, `GET api/portal/messages/{id}`, `POST api/portal/messages/{id}/reply`;
  - stafi: `GET api/portal-messages`, `GET api/portal-messages/unread-count`, `GET api/portal-messages/doctors`, `GET api/portal-messages/{id}`, `POST .../{id}/answer`, `.../{id}/status`, `.../{id}/assign`;
  - qasja familjare: `GET|POST api/patients/{id}/portal-family`, `DELETE api/patients/{id}/portal-family/{linkId}` (moduli "patients"; shtimi dhe heqja vetëm nga recepsioni, menaxheri dhe administratori).
- **Migrimi:** `PortalThreads`, `PortalMessages`, `PortalFamilyLinks` (në `migrate-2026-12-05.sql`).
- **Verifikimi:**
  - 223 teste, 3 të reja (`PortalMessagingTests`: qarkullimi i mesazheve dhe njoftimi, dukshmëria për mjekun, lidhjet familjare dhe heqja e tyre);
  - build-i i Angular kaloi; faqet nuk u provuan në browser.

## 47. Faza 40: regjistrimi i spitalit të ri dhe modulet aktive (P2, SuperAdmin)

- **Wizard-i "Regjistro spital"** (te faqja e spitaleve) me pesë hapa: spitali, objekti i parë me departamentet, administratori, marka (ngjyra, logoja, fundi i dokumenteve) dhe modulet.
  - Asgjë nuk ruhet para hapit të fundit; spitali, objekti dhe llogaria krijohen në një transaksion. Logoja ngarkohet pas tij: nëse dështon, spitali mbetet dhe logoja shtohet te cilësimet.
  - Kontrollohen kodi i dyfishtë (edhe te spitalet e fshira), e-mail-i i zënë, fjalëkalimi (së paku 8 shenja), numrat, telefoni dhe ngjyra.
- **Modulet aktive sipas spitalit:** terminet, radha, laboratori, shtrimi, sigurimet dhe farmacia ndizen ose fiken. Modulet e tjera janë gjithmonë aktive.
  - Moduli i fikur hiqet nga menyja dhe faqet, dhe serveri i refuzon ndryshimet (403). **Leximi lejohet**, që historiku të mbetet i dukshëm te kartela e pacientit.
  - Pa termine aktive, as pacienti nuk cakton termin nga portali. SuperAdmin-i nuk kufizohet. Çdo ndryshim shënohet në auditim.
- **API:** `POST api/hospitals/register`, `GET|PUT api/hospitals/{id}/modules` (vetëm SuperAdmin).
- **Migrimi:** `HospitalDisabledModules` (në `migrate-2026-12-05.sql`).
- **Verifikimi:** 225 teste, 2 të reja (`HospitalModulesTests`); build-i i Angular kaloi; faqet nuk u provuan në browser.

## 48. Faza 41: kuponët fiskalë (P2) dhe kontrolli kundër SQL Server

- **Faqja "Kuponët fiskalë"** (`/billing/fiscal`), e fikur si parazgjedhje. Administratori ose menaxheri e aktivizon; që nga ai çast çdo pagesë e pacientit listohet derisa t'i regjistrohet numri i kuponit që e printon pajisja fiskale e spitalit.
  - Një kupon për pagesë; i njëjti numër nuk pranohet dy herë në spital. Kuponi i rimbursimit lidhet me kuponin e pagesës fillestare. Korrigjimi i numrit kërkon arsye dhe shënohet në auditim. Pagesat e siguruesve nuk përfshihen.
- **Lidhja automatike nuk është bërë.** Programi nuk lëshon vetë kupon fiskal dhe nuk komunikon me ATK-në. Për ta shtuar: një vlerë e re te `FiscalMode` dhe një klasë `IFiscalProvider`.
- **Duhet verifikuar me ATK-në ose kontabilistin para përdorimit** (gjetur në burime dytësore, jo në tekstin zyrtar; nuk u gjet asgjë specifike për klinikat private):
  - rregullat thuhet se janë te Udhëzimi Administrativ (MF) Nr. 01/2026, që lejon edhe softuer fiskal (SEF) përveç pajisjeve;
  - SEF-i kërkon certifikim dhe një kod unik fiskalizimi nga sistemi EDI;
  - burimet: [VATupdate, korrik 2026](https://www.vatupdate.com/2026/07/01/kosovo-2026-fiscalization-efs-transition-and-hardware-device-continuity/), [fiscal-requirements.com](https://www.fiscal-requirements.com/news/5366), [Telegrafi](https://telegrafi.com/atk-publikon-versionin-e-ri-te-sistemit-elektronik-edi-shtohet-sherbimi-kerkese-per-fiskalizim/).
- **API:** `GET|PUT api/fiscal/settings`, `GET api/fiscal/payments`, `POST api/fiscal/payments/{id}/receipt` (moduli "billing").
- **Migrimi:** `FiscalReceipts` (në `migrate-2026-12-05.sql`).
- **Gabime të ndrequra:** lista e mesazheve dhe e familjes në portal (faza 39) dhe lista e shpenzimeve dështonin në SQL Server, sepse renditeshin pas projeksionit. Testet në memorie nuk e kapnin.
- **Verifikimi:**
  - 227 teste, 2 të reja (`FiscalTests`);
  - pyetjet e leximit u ekzekutuan kundër SQL Server lokal si SuperAdmin, administrator, mjek dhe pacient, në transaksione të kthyera mbrapsht: asnjë gabim përkthimi në SQL;
  - API-ja niset dhe endpoint-et e reja kërkojnë hyrje; build-i i Angular kaloi; faqet nuk u provuan në browser.

Me këtë fazë përfundojnë modulet **P2** të planit. Mbeten ato P3.

## 49. Terminet dhe vizitat (Faza 42)

**Rrjedha:** termini → *Erdhi* (hyn në radhë) → *Fillo vizitën* → *Përfundo vizitën* → *Faturo*. Termini dhe numri i radhës përditësohen vetë.

- **Dita ime** (`/my-day`, për mjekët): kush është brenda, kush pret dhe sa, triazhi, alergjitë, vizitat e papërfunduara.
- **Ekrani i vizitës** (`/visits/:id`): ekzaminimi, shërbimet, receta, laboratori, shenjat vitale, dokumentet dhe termini i radhës, me historikun anash. Ekzaminimi dhe shërbimet ruhen automatikisht; receta dhe laboratori kanë butonin e vet. Vizita e përfunduar ndryshohet vetëm pasi rihapet.
- **Rezervimi** nga lista ose kalendari në një panel, me oraret e lira. Kohëzgjatja vjen nga shërbimi (katalogu i shërbimeve).
- **Mosardhjet:** arsyeja e anulimit, numri i mosardhjeve, lista e pritjes. Kur anulohet një termin, shfaqen pacientët që mund ta marrin orarin.
- **Njoftimet** për rezervim dhe anulim (email/SMS) janë **të fikura**; ndizen te shabllonet e njoftimeve.

**Gabime të rregulluara:** ndryshimi i vizitës nuk i kthen shërbimet e faturuara në të pafaturuara; çmimi merret nga katalogu; nuk rezervohet në të kaluarën ose kur mjeku është me pushim; filtri "Deri" e përfshin ditën e fundit; kërkimi sipas emrit; gabimet e serverit shfaqen; kujtesa dërgohet sërish kur termini zhvendoset.

**Të drejtat:** vizitën e shkruajnë vetëm mjeku dhe SuperAdmin; infermieret shtojnë shenjat vitale.

**Databaza:** migrimi `VisitFlowAndWaitlist` (në `migrate-2026-12-05.sql`). Vizitat ekzistuese bëhen "Përfunduar".

**Prova në shfletues (07.12.2026, databazë prove):** rezervimi → *Erdhi* → *Fillo vizitën* → kërkesë laboratori → *Përfundo* → *Faturo* punon. U ndreqën:

- kërkimi i pacientit te rezervimi ngecte te "Duke u ngarkuar"; kur kërkimi dështon, nuk ofrohet më regjistrimi i pacientit të ri (sillte dyfishime);
- menyja shfaq vetëm faqet që i hapen përdoruesit (mjekut i dilte "Administrimi");
- te receta brenda vizitës nuk shihej emri i barit;
- shenjat vitale dhe kërkimi i diagnozës ishin në anglisht.

**Publikimi online (demo):** `publish-demo.ps1` ndërton faqen dhe API-në në një paketë; `fix-demo-db.ps1` dhe `new-demo-admin.ps1` ndreqin fjalëkalimet. `web.config` nuk mban më fjalëkalime.
