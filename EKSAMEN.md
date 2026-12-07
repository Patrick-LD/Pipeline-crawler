# Til eksamen

Sig det her med dine egne ord. Tallene er medianen af 5 gemte kørsler fra `results/2026-12-04_141143`.

## Kort sagt

### Hele projektet

Jeg har bygget en crawler, der henter sider fra en lokal test-hjemmeside og behandler dem, mens de næste sider allerede bliver hentet. Ved siden af har jeg et måleprogram, der kører den samme crawler med forskellige indstillinger og gemmer de rå tal i CSV-filer. Formålet er at se, hvad der sker med tid, hastighed, kø og hukommelse, når jeg ændrer én ting ad gangen.

### De tre dele

Løsningen har tre projekter. Mock-serveren er hjemmesiden. Pipelinen er crawleren. Eksperimentprogrammet starter serveren, kører målingerne og skriver filerne. Den eneste pakke, jeg har hentet, er AngleSharp, og den bruger jeg kun til at finde links i HTML. Køen, samtidigheden og nedlukningen har jeg skrevet selv.

### Mock-serveren

Serveren lytter på localhost port 5080, og den har kun én adresse: `/page/` og et id. Hvert kald venter først de millisekunder, jeg har sat. Det gælder også, hvis svaret bagefter bliver en fejl. Findes siden ikke, får man 404. Med indstillingerne findes side 0 til 9999. Derefter kan kaldet få 503. Sandsynligheden styres af fejlrate, og den trækkes tilfældigt hver gang, så samme side kan lykkes den ene gang og fejle den næste. Ellers kommer HTML tilbage. Samme side-id giver altid de samme fem links, fordi jeg seeder tilfældigheden med id'et. Siderne har ingen titel. Resten af siden er bare bogstavet x.

### Én side gennem systemet

Jeg starter på `/page/0`. Den URL lægges på en liste, og den tælles som planlagt. To producers læser den liste. Før en producer starter et hent, venter den på en ledig plads. Der er otte pladser, så der er højst otte hent i gang, selv om der kun er to producers. Produceren gemmer ikke en liste over hentene. Den går videre, så snart hentet er startet. Kommer HTML tilbage, finder jeg links på samme host og lægger de nye URL'er på listen, hvis jeg ikke allerede har 5000. Så lægger jeg siden på en kø med plads til 16. Er køen fuld, venter jeg. Fire consumers tager siderne fra køen, finder titel og tæller ord. Til sidst siger hentet, at det er færdigt, og giver pladsen tilbage. Det sker også, når hentet fejlede.

### Frontieren

Frontieren er listen over sider, der mangler, plus huskelisten over sider, jeg allerede har set. En URL kan kun vindes af én tråd, så den samme side bliver ikke hentet to gange. Jeg klipper også det, der står efter havelågen, af. Ellers ville to ankre på samme side blive til to hent. Listen stopper på to måder. Enten er der lagt 5000 unikke URL'er ind. Eller også er der ikke flere, der venter, og ingen hent er i gang. Jeg lægger sidens links på listen, før jeg siger, at hentet er færdigt. Ellers kan listen lukke for tidligt.

### Semaphore

De otte pladser er en semaphore, og den sidder i pipelinen, ikke i HTTP-klienten. Produceren tager en plads, før hentet starter, og hentet giver den tilbage i finally. Også når siden giver 404, 503 eller timeout. Hvis jeg ikke gav den tilbage ved fejl, ville én fejl æde en plads for altid, og crawleren ville gå i stå, når alle otte var brugt. Når producers er færdige, tager pipelinen alle otte pladser igen. Det kald vender først tilbage, når hvert igangværende hent har sluppet sin plads. Først derefter lukker jeg sidekøen.

### Køen og backpressure

Sidekøen har et loft på 16. URL-listen har ikke det loft, fordi den stopper ved 5000 sider. Hvis behandlingen er langsommere end hentningen, må hentet vente med at lægge den næste side på. Så vokser køen ikke uden grænse. Det er backpressure. Med almindelig ordtælling sker det ikke, fordi behandlingen er meget hurtig. Derfor kan jeg lægge en kunstig pause ind pr. side. Først når den pause er lang nok, bliver køen fuld.

### Behandlingen

Consumeren finder en title-tag og tæller ordene, efter at HTML-tags er fjernet. Mock-siderne har ingen titel, og fyldet er ét langt x, så ordtallet er lavt. Jeg gemmer ikke resultatet. Arbejdet skal bare tage tid, så jeg kan måle, hvad der sker, når behandlingen bliver langsom. Siden tælles som behandlet, også hvis behandlingen kaster. Så tæller jeg den også som behandling fejlet, og consumeren fortsætter med næste side.

### Tællerne

Flere tasks tæller samtidig, så jeg bruger atomiske tællere. Planlagt er en URL, der kom med under de 5000. Hentet er, at HTML kom tilbage. Hent-fejl er 404, 503 eller timeout. Skrevet er, at siden ligger på køen. Behandlet er, at en consumer er færdig. En 503 tæller altså med i de 5000, og den bliver ikke prøvet igen. I en kørsel, der får lov at blive færdig, skal planlagt være lig hentet plus hent-fejl, hentet skal være lig skrevet, og skrevet skal være lig behandlet. De tre kontroller er true i alle mine gemte kørsler.

### Events

Pipelinen skriver ikke til konsollen. Den fyrer to hændelser, og andre kan lytte, hvis de vil. FetchFailed betyder, at hentet gik galt. PageProcessed betyder, at siden er færdigbehandlet, og den sender URL'en og tiden med. Tiden starter først, da HTML allerede er hentet. Den er altså ventetid på køen plus behandlingen. De 50 millisekunder, serveren venter, er ikke med i den tid. De ses i den samlede kørselstid og i kalibreringen. Måleprogrammet lytter kun på PageProcessed, og lytteren lægger bare millisekunderne i en kø. Den gør ikke andet, fordi flere consumers kan kalde den samtidig. Annullering er ikke en fejl, så den fyrer ikke FetchFailed.

### Ctrl+C

Hvis jeg trykker Ctrl+C, stopper jeg med at tage nye URL'er. Hent, der allerede er i gang, får lov at slutte. Sider, der allerede ligger på køen, bliver behandlet, fordi consumers ikke får stop-signalet. Bagefter kan tallene mangle. Nogle planlagte sider blev ikke hentet, og nogle hentede sider nåede ikke køen. Det er et stop. Det er ikke en side, der er tabt i en kørsel, som fik lov at blive færdig.

### Lagene

Program.cs er det eneste sted, der sætter delene sammen. Pipelinen kender kun et interface for at hente en side. HTTP-klienten ligger i sin egen klasse. Derfor kan pipelinen skiftes til en anden måde at hente sider på, uden at resten af koden ved det. Hver målt kørsel får en ny HTTP-klient. Hvis jeg genbrugte den samme, kunne den ramme en forbindelse, serveren allerede havde lukket, og så fejlede startsiden med det samme.

### Måleprogrammet

Jeg kører fire serier. Skalering, backpressure, fejl og stabilitet. Det, der ikke er selve forsøget, holder jeg fast: to producers, fire consumers, kø på 16, timeout på fem sekunder og 50 millisekunder på serveren. Hver opsætning varmes op med én kørsel, som ikke gemmes. Fejler startsiden, er kørslen færdig efter én 503, og så måler den ikke de 5000 sider. Den kasseres og køres igen. Antallet står i kolonnen forkastede forsøg. Stabilitet gemmer også de crawls, så man kan se, at det skete. Gennemstrømning er behandlede sider pr. sekund. Hent pr. sekund tæller også de kald, der fik fejl. Før hver gruppe kalibrerer jeg serveren med 50 kald i træk. Kun svar med status 200 tæller. Jeg havde sat ventetiden til 50 millisekunder, og den målte median er cirka 62. Forskellen er den tid, der ligger uden om selve ventetiden.

### Skalering

Her ændrer jeg kun, hvor mange hent der må være i gang: 1, 4, 8, 16, 32 og 64. Med ét hent tager 5000 sider cirka 312 sekunder, altså cirka 16 sider i sekundet. Med 64 hent tager det cirka 5 sekunder, altså cirka 989 sider i sekundet. Tiden falder, fordi serveren venter 50 millisekunder pr. side, og flere kald kan vente samtidig. Fra 16 samtidige hent ligger køens top på loftet 16. Hukommelsen stiger lidt, fra cirka 11 megabyte til cirka 14 ved 64.

### Backpressure

Her holder jeg 8 samtidige hent og lægger en pause på behandlingen: 0, 5, 10, 20 og 40 millisekunder. Fra 0 til 20 millisekunder er tiden stadig cirka 39 sekunder og hastigheden cirka 128 sider i sekundet. Køens top er 8, ikke 16. Hentningen er stadig det langsomme trin, fordi serveren venter 50 millisekunder. Latensen stiger alligevel, fordi den måler køen og pausen, ikke HTTP-kaldet. Ved 40 millisekunder bliver behandlingen det langsomme trin. Tiden stiger til cirka 59 sekunder, hastigheden falder til cirka 85 sider i sekundet, og køens top rammer 16.

### Fejl

Her holder jeg 8 samtidige hent og sætter fejlrate til 0, 5 procent og 20 procent. Hent pr. sekund bliver ved med at være cirka 128, og hele kørslen tager stadig cirka 39 sekunder. Gennemstrømningen falder til cirka 122 og cirka 102, fordi en 503 ikke bliver en behandlet side. Ved 5 procent blev ét forsøg kasseret, og ved 20 procent blev to kasseret, fordi startsiden selv fik 503.

### Stabilitet

Her kører jeg i 30 minutter med 2000 sider, 8 samtidige hent, 5 millisekunders behandling og 5 procent fejl. Der blev 101 crawls. Seks af dem havde en fejlet startside. Kontrollerne er true på alle. Hukommelsen efter garbage collection, uden de seks, ligger omkring 2 megabyte til sidst. Den bliver ved med at ligge der. Den vokser ikke videre.

## Sådan lægger du det frem

1. Hvad du har bygget, og hvorfor (et minut).
2. Én side gennem systemet, som en fabrik (to minutter).
3. De valg, der gør at det ikke vælter (to minutter).
4. De fire målinger og hvad tallene viser (tre minutter).
5. Stop og lad dem spørge.

Start sådan:

> Jeg har bygget en crawler, der henter sider fra en lokal test-hjemmeside og behandler dem, mens de næste sider allerede hentes. Ved siden af ligger et måleprogram, der kører den samme crawler med forskellige indstillinger og gemmer rå tallene i CSV.

## De tre dele

| Del | Hvad den er |
| --- | --- |
| `MockServer` | En lille hjemmeside på `http://localhost:5080`. Kun `GET /page/{id}`. |
| `Crawler.Pipeline` | Selve crawleren. Den kender ikke konsollen. |
| `Crawler.Experiments` | Starter serveren, kører målingerne og skriver CSV. |

Den eneste NuGet-pakke er AngleSharp. Den bruges kun til at finde links i HTML. Kø, samtidighed og stop er skrevet selv.

## Fabrikken

Sig det som en fabrik, hvis du skal forklare flowet.

- **Bestillingslisten** er frontieren. Hver URL må kun stå én gang. Listen lukker efter 5000.
- **Tjenerne** er de 2 producers. De venter på en af 8 nøgler, før de går ud og henter en side.
- **Køkkenet** er `HttpPageFetcher`. Den laver HTTP-kaldet. Nøglen ligger ikke her.
- **Hylden** er køen med 16 pladser. Er den fuld, venter tjeneren med den næste tallerken. Det er backpressure.
- **Opvasken** er de 4 consumers. De finder titel og tæller ord. `ProcessingDelayMs` er en pause, så hylden kan nå at blive fuld.

Én side, i rækkefølge:

1. Start-URL `http://localhost:5080/page/0` lægges på listen og tælles som planlagt.
2. En producer venter på en ledig plads og starter hentet. Den gemmer ikke en liste over alle hent.
3. Kommer HTML tilbage, findes links på samme host. Nye URL'er under loftet lægges på listen.
4. Siden lægges på køen. Er der 16 i forvejen, venter skrivningen.
5. En consumer behandler siden.
6. Hentet siger altid `MarkDone` til sidst og giver nøglen tilbage, også når siden fejlede.

Frontieren lukker, når der ikke er flere ventende URL'er og ingen hent er i gang. Sidekøen lukkes først, når producers er færdige og alle 8 pladser er taget tilbage. Så ved pipelinen, at ingen stadig skriver. Consumers tømmer det, der allerede ligger der.

## Mock-serveren

For hvert kald, i den rækkefølge:

1. Vent `LatencyMs` (50 ms i målingerne). Også før 404 og 503.
2. **404**, hvis id er under 0 eller fra `PageCount` og op. I filen er der 10000 sider, altså id 0 til 9999.
3. **503** med sandsynligheden `FailureRate`. Det trækkes med `Random.Shared`, så samme side kan lykkes den ene gang og fejle den næste.
4. Ellers **200** og HTML.

Samme side-id giver altid de samme links, fordi tilfældigheden er seedet med id'et. Der er 5 links pr. side. Fyldet er bogstavet `x`. Siderne har ingen titel.

## Det du skal kunne om koden

**Semaphore.** Loftet på samtidige hent sidder i pipelinen, ikke i HTTP-klienten. 2 producers er ikke det samme som 8 hent. Pladsen gives tilbage i `finally`. Uden det ville én fejl æde en plads for evigt, og crawleren ville gå i stå.

**To lofter.** `MaxPages` er hvor mange unikke URL'er der må planlægges. `QueueCapacity` er hvor mange hentede sider der må vente på behandling. URL-kanalen er ubegrænset, fordi loftet der hedder `MaxPages`. Sidekøen er begrænset, fordi behandlingen skal kunne sige fra.

**Samme URL to gange.** `TryAdd` lader kun én tråd vinde URL'en. Derfor hentes siden én gang. `#fragment` klippes af, så to ankre på samme side ikke bliver to hent.

**`MarkDone` efter linkene.** Links lægges i frontieren, før hentet siger, at det er færdigt. Ellers kan listen lukke, mens de nye URL'er endnu ikke er lagt ind.

**Tællerne.** Mange tasks tæller samtidig, derfor `Interlocked`. Når en normal kørsel er færdig, skal tre ting passe:

- planlagt = hentet + hent-fejl
- hentet = skrevet
- skrevet = behandlet

`MaxPages` tæller planlagte URL'er, ikke kun sider der lykkedes. En 503 tæller med i de 5000 og ender som hent-fejl. Den prøves ikke igen.

**Events.** Pipelinen kender ikke konsollen. Den fyrer to hændelser:

- `FetchFailed` — hentet kastede. 404, 503 og timeout. Annullering er ikke en fejl.
- `PageProcessed` — URL og tid fra HTML er kommet, til behandlingen er færdig.

Den tid er kø-tid plus behandling. HTTP-tiden er ikke med. Måleprogrammet lytter kun på `PageProcessed` og lægger millisekunderne i en kø. Handleren gør ikke andet, fordi flere consumers kan fyre den samtidig.

**Ctrl+C.** Nye URL'er stoppes. Hent, der allerede er i gang, får lov at slutte. Sider, der allerede ligger på køen, bliver behandlet, fordi consumers ikke får brugerens token. Bagefter kan tallene mangle: nogle planlagte sider blev ikke hentet, og nogle hentede sider nåede ikke køen. Det er et stop, ikke en tabt side i en kørsel der fik lov at blive færdig.

**Lag.** `Program.cs` er det eneste sted, der sætter delene sammen. Pipelinen taler med `IPageFetcher`. `HttpPageFetcher` er den eneste klasse, der kender HTTP. Hver målt kørsel får en ny fetcher. En delt klient kan genbruge en forbindelse, serveren allerede har lukket, og så fejler startsiden med det samme.

## De fire målinger

Faste tal, medmindre opsætningen ændrer dem: 2 producers, 4 consumers, kø på 16, 5000 sider, timeout 5 sekunder, server-ventetid 50 ms, 5 links, side-budget 2048 bytes.

Første gyldige kørsel er opvarmning og gemmes ikke. Fejler startsiden (planlagt = 1 og hent-fejl = 1), kasseres forsøget og køres igen. Antallet står i `forkastede_forsoeg`. Stabilitet gemmer hvert crawl, også dem, og markerer dem med `startside_fejlede`.

`gennemstroemning` er behandlede sider pr. sekund. `hent_pr_sekund` er også de kald, der fik fejl. Ved fejlrate 0 er de to tal ens.

Kalibrering er 50 kald i træk til `/page/0` … `/page/49`, kun svar med status 200. Den kører én gang pr. gruppe, før målingerne. Indstillet ventetid er 50 ms. Målt median er cirka 62 ms. Forskellen er den tid, der ligger uden om selve `Task.Delay`.

Alle 70 gemte kørsler har `kontroller_ok` = true og `scheduled` = 5000.

**Skalering.** Flere samtidige hent, ingen kunstig behandling.

| Samtidige hent | Tid for 5000 sider | Sider pr. sekund | Højeste kø |
| --- | ---: | ---: | ---: |
| 1 | 312 s | 16 | 1 |
| 4 | 78 s | 64 | 4 |
| 8 | 39 s | 128 | 8 |
| 16 | 20 s | 254 | 16 |
| 32 | 10 s | 504 | 16 |
| 64 | 5 s | 989 | 16 |

Sig: tiden falder, når flere hent må være i gang, fordi serveren venter 50 ms pr. side. Fra 16 samtidige ligger køens top på loftet 16. Hukommelsen stiger lidt, fra cirka 11 MB til cirka 14 MB ved 64.

**Backpressure.** 8 samtidige hent. Behandlingen venter 0, 5, 10, 20 eller 40 ms pr. side.

Ved 0 til 20 ms er tiden stadig cirka 39 sekunder og cirka 128 sider pr. sekund. Køens top er 8, ikke 16. Hentningen er stadig det langsomme trin, fordi serveren venter 50 ms. Latensen stiger, fordi den måler køen og pausen, ikke HTTP.

Ved 40 ms bliver behandlingen det langsomme trin. Tiden stiger til cirka 59 sekunder, gennemstrømningen falder til cirka 85 sider pr. sekund, og køens top rammer 16.

**Fejl.** 8 samtidige hent. Fejlrate 0, 0,05 og 0,2.

Hent pr. sekund bliver ved med at være cirka 128. Gennemstrømningen falder, fordi en 503 ikke bliver en behandlet side: cirka 128, 122 og 102 sider pr. sekund. Tiden for hele kørslen er stadig cirka 39 sekunder. Der blev kasseret 1 forsøg ved 5 % og 2 forsøg ved 20 %, fordi startsiden selv fik 503.

**Stabilitet.** 30 minutter, 2000 sider, 8 samtidige, 5 ms behandling, 5 % fejl. 101 crawls. 6 af dem havde en fejlet startside. `kontroller_ok` er true på alle. Hukommelse efter GC, uden de 6, ligger omkring 2 MB til sidst. Den vokser ikke videre.

## Hvis de spørger

**Hvad er en event?** Pipelinen råber, når noget er sket. Den ved ikke, hvem der lytter. `FetchFailed` er "det hent gik galt". `PageProcessed` er "den side er færdig, og her er tiden".

**Hvorfor ikke én tråd pr. side?** Så ville der ligge en voksende liste af tasks. Produceren starter hentet og går videre, men kun når der er en ledig plads. Derfor er der højst 8 HTTP-kald i gang.

**Hvorfor er køen 16, når der kun er 8 hent?** Hylden må være større end antallet af nøgler, så et hent kan aflevere sin side, mens andre stadig henter. Loftet stopper den, når behandlingen ikke kan følge med.

**Hvorfor er latensen så lille, når serveren venter 50 ms?** Fordi latensen starter, da HTML allerede er hentet. De 50 ms sidder i hentetiden, som ses i `samlet_tid_s` og i kalibreringen.

**Hvorfor gemmes en fejlet startside ikke?** Pipelinen prøver ikke igen. Så er kørslen færdig efter én 503, og den måler ikke de 5000 sider. Derfor kasseres den og køres om. I stabilitet gemmes den, så man kan se at det skete.

**Kan hukommelsen være negativ?** Runtime kan kortvarigt melde et tal under nul. Det tal bruges ikke. Det sættes til 0.

**Højeste kølængde.** Den læses lige efter siden er lagt på køen. En consumer kan nå at tage siden først, så tallet kan være lavere end det højeste, køen faktisk ramte.

**Hvad gør `PageProcessor` med resultatet?** Den finder titel og ordtal, men pipelinen gemmer ikke resultatet. Arbejdet skal bare tage tid, så køen kan blive fuld, når `ProcessingDelayMs` er sat.

**Hvad må du ikke sige?** Der er ingen `ConsoleReporter`. Pipelinen skriver ikke CSV. Måleprogrammet gør det. IronWebScraper bruges ikke.
