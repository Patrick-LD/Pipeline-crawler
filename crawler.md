# Crawleren

Crawleren starter på `http://localhost:5080/page/0`, følger links på samme host og henter op til 5000 unikke sider. Hentning og behandling kører samtidig: nogle tasks henter HTML, andre læser en kø og behandler siderne. Kørslen ligger i `Crawler.Experiments`. Biblioteket med selve pipelinen hedder `Crawler.Pipeline`.

Start mock-serveren først. Uden den har crawleren ingen sider at hente.

```powershell
dotnet run --project src/MockServer
dotnet run --project src/Crawler.Experiments
```

Ctrl+C sætter en `CancellationToken` og stopper nye hent. Hent, der allerede er i gang, får lov at slutte, sider der allerede ligger på køen bliver behandlet, og opsummeringen skrives bagefter. Processen bliver ikke bare slået ihjel med det samme. Annullering tælles ikke som fejl. Opsummeringen viser i stedet, hvor mange planlagte URL'er der ikke blev hentet, og hvor mange hentede sider der ikke nåede køen.

## Tallene den starter med

`Program.cs` er det eneste sted, der vælger de konkrete klasser. Derfra får pipelinen denne opsætning:

| Indstilling | Værdi | Hvad den styrer |
| --- | --- | --- |
| `StartUrl` | `http://localhost:5080/page/0` | Første side i frontieren |
| `MaxPages` | 5000 | Hvor mange unikke URL'er der højst lægges til hentning |
| `MaxConcurrentRequests` | 8 | Hvor mange hent der må være i gang på én gang |
| `ProducerCount` | 2 | Hvor mange tasks der læser URL'er fra frontieren |
| `ConsumerCount` | 4 | Hvor mange tasks der behandler sider fra køen |
| `QueueCapacity` | 16 | Hvor mange hentede sider der må vente på behandling |
| `RequestTimeout` | 5 sekunder | Hvor længe ét HTTP-kald må tage |
| `ProcessingDelayMs` | 0 | Kunstig ventetid pr. side i consumeren, så køen kan blive fuld |

`HttpPageFetcher` er den eneste klasse, der kender HTTP. Pipelinen taler kun med interfacet `IPageFetcher`. Semaphoren, der begrænser antallet af hent, ligger i pipelinen, ikke i fetcheren.

## Et crawl fra start til slut

```mermaid
flowchart TD
  start["Start-URL /page/0"] --> frontier["Frontier: ny URL, højst 5000"]
  frontier --> take["Producer tager næste URL"]
  take --> slot["Vent på en plads, højst 8 hent"]
  slot --> fetch["Hent HTML"]
  fetch -->|HTML| fetched["Tæl hentet"]
  fetched --> links["Find links på samme host"]
  links -->|nye URL'er| frontier
  links --> write["Læg siden på køen, vent hvis 16 er fyldt"]
  write --> written["Tæl skrevet og kølængde"]
  fetch -->|404, 503 eller timeout| failed["Tæl HentFejlet og send FetchFailed"]
  written --> mark["MarkDone og giv pladsen tilbage"]
  failed --> mark
  mark -->|flere URL'er| take
  mark -->|pending er 0| producersDone["Producers færdige"]
  producersDone --> slots["Tag alle 8 pladser"]
  slots --> close["Luk sidekøen"]
  write --> consume["Consumer tager siden"]
  close --> consume
  consume --> delay["Vent ProcessingDelayMs"]
  delay --> process["Behandl titel og ord"]
  process --> processed["Tæl behandlet"]
```

Pilene følger ét side-hent. Nye links går tilbage til frontieren, før siden lægges på køen. `MarkDone` kommer altid til sidst i det hent, også når hentet fejlede, og først derefter gives semaphorens plads tilbage. Frontieren lukker, når `pending` er 0. Sidekøen lukkes først, når producers er færdige og pipelinen har taget alle semaphorens pladser. Det sidste betyder, at hvert igangværende hent har sluppet sin plads. Consumers tømmer det, der allerede ligger på køen.

1. Start-URL'en lægges i **frontieren**. Det er listen over sider, der endnu skal hentes, plus huskelisten over sider, der allerede er set. Den tælles som planlagt.
2. To **producers** læser URL'er derfra. For hver URL venter produceren på en plads i semaphoren og starter så et hent. Den gemmer ikke en liste over hentene. Den går videre til næste URL, så snart hentet er startet, men den kan ikke starte et nyt, før der er en ledig plads.
3. `HttpPageFetcher` henter HTML med én delt `HttpClient`. Timeout er 5 sekunder. Fetcheren begrænser ikke, hvor mange kald der er i gang.
4. Lykkes hentet, tælles siden som hentet. `LinkExtractor` finder `href`-links, beholder dem der peger på samme host, og lægger nye URL'er i frontieren. Nye URL'er under loftet tælles som planlagt.
5. HTML'en lægges på en **begrænset kø** med plads til 16 sider. Er køen fuld, venter den task, der vil skrive, til en consumer har taget en side. Det er backpressure: hentning sætter ikke flere sider ind, end behandlingen kan følge med til. Efter skrivningen læses `reader.Count`, og den højeste værdi huskes.
6. Fire **consumers** læser køen. Før behandlingen venter de `ProcessingDelayMs` millisekunder, uden token. Med standardværdien 0 er ventetiden sprunget over. `PageProcessor` finder en `<title>` og tæller ord. Bagefter tælles siden som behandlet, også hvis behandlingen kastede.
7. Når begge producers er færdige, venter pipelinen på de hent, der stadig er i gang, ved at tage alle 8 pladser med `CancellationToken.None`. Derefter lukkes køen. Consumers læser resten og stopper. `ConsoleReporter` skriver til sidst optællingen.

Konsollen kender pipelinen. Pipelinen kender ikke konsollen. Den sender to events: `FetchFailed`, som reporteren skriver ud, og `PageProcessed`, som reporteren bruger til at regne gennemsnitlig latens.

## Frontieren stopper på to måder

`Frontier` har en ordbog over sete URL'er og en kanal med dem, der stadig skal hentes.

`Add` gør tre ting og returnerer, om URL'en blev lagt i kanalen. Først prøver den at indsætte URL'en i ordbogen. `TryAdd` er atomisk, så to tasks kan ikke begge vinde den samme URL. Siden hentes derfor én gang. Derefter tælles den med i `_scheduled`. Kommer tallet over `MaxPages`, bliver URL'en ikke lagt i kanalen, og `Add` returnerer false. De første 5000 unikke URL'er kommer med. Resten huskes som set, så de heller ikke prøves senere. Til sidst tælles `_pending` op, URL'en skrives i kanalen, og `Add` returnerer true. Kun de URL'er tælles som planlagt.

`MarkDone` kaldes, når et hent er slut, også når hentet fejlede eller blev annulleret. Kaldet ligger bevidst efter, at sidens links er lagt i frontieren, og før semaphorens plads gives tilbage. `_pending` er URL'er, der venter, plus hent, der er i gang. Rammer den 0, er kanalen tom og ingen hent kører, og så lukkes frontieren. Producers, der venter på næste URL, vågner og er færdige.

## Hvad der tælles

`CrawlCounters` bruger `Interlocked`, fordi mange tasks tæller op samtidig. Den højeste kølængde opdateres med `CompareExchange`, så to skrivninger ikke kan overskrive hinandens maksimum med en lavere værdi.

- **Planlagt** tælles, når en URL lægges i frontieren under `MaxPages`.
- **Hentet** tælles, når HTML er kommet tilbage, før siden lægges på køen.
- **HentFejlet** tælles, når hentet kaster, før der er kommet HTML. 404, 503 og timeout hører til her.
- **Skrevet** tælles, når siden er lagt på køen.
- **Behandlet** tælles, når en consumer er færdig med siden, også hvis behandlingen kastede en exception.
- **BehandlingFejlet** tælles, når behandlingen kaster. Siden tælles stadig som behandlet.
- **Højeste kølængde** er den største `reader.Count`, der er set lige efter en skrivning.

Annullering tælles ikke som fejl. En hent-fejl skrives som `Fejl`. En fejl i behandlingen, eller i en lytter på `PageProcessed`, tælles kun, så consumeren kan fortsætte.

Når kørslen ender normalt, skriver reporteren tre kontroller:

- Planlagt = Hentet + HentFejlet
- Hentet = Skrevet
- Skrevet = Behandlet

`HttpClient.GetStringAsync` kaster ved 404 og 503. De sider tæller som planlagt og som hent-fejl, bliver markeret færdige og bliver ikke prøvet igen.

Ved Ctrl+C udskrives i stedet de to huller, annulleringen efterlader: planlagte URL'er, der ikke blev hentet (`Planlagt - Hentet - HentFejlet`), og hentede sider, der ikke nåede køen (`Hentet - Skrevet`). De huller er stoppet, ikke tab i en kørsel, der fik lov at blive færdig.

## Links og behandling

`LinkExtractor` lader AngleSharp parse HTML'en til et dokument, som en browser gør, og finder alle `<a href>` med CSS-selektoren `a[href]`. Der laves en ny parser pr. side, fordi mange fetch-tasks kalder den samtidig. Relative links som `/page/17` slås sammen med sidens egen URL, så de bliver til `http://localhost:5080/page/17`. Links til et andet host smides væk. Fragmentet efter `#` klippes af, så den samme side med to ankre kun hentes én gang.

`PageProcessor` leder efter `<title>…</title>`, fjerner HTML-tags og tæller de ord, der er tilbage. Mock-siderne har ingen titel, og fyldet er én lang række `x` uden mellemrum, så titlen er tom og ordtallet er lavt. Returværdien, en `PageSummary`, bliver ikke gemt. `ProcessingDelayMs` lægger en ventetid foran det arbejde, så sidekøen kan nå at blive fuld. Med 0 sker der ingen ventetid.

## Målinger (uge 4)

`Program.cs` har tre tilstande. Det andet argument er mock-serverens `FailureRate`. Det gemmes kun i rådata, så den målte fejlrate kan sammenlignes med serverens.

```powershell
dotnet run --project src/Crawler.Experiments                 # én kørsel med udskrift
dotnet run --project src/Crawler.Experiments -- matrix 0     # samtidighed 1-64 x behandlingstid 0/5/20 ms, 3 gentagelser, 1000 sider
dotnet run --project src/MockServer -- --Mock:PageCount=50000 --Mock:FailureRate=0.05
dotnet run --project src/Crawler.Experiments -- long 0.05    # 50000 sider, 16 samtidige: stabilitet og hukommelse over tid
```

`ExperimentRunner` (logik) opretter en ny pipeline pr. kørsel, lytter på `PageProcessed` og måler samlet tid, latens (gennemsnit, median, p95) og hukommelse hvert halve sekund. Før målingerne laves en opvarmningskørsel, der ikke gemmes. `CsvResultStore` (data) skriver to filer i `results/<dato>_<tilstand>/`: `runs.csv` med én linje pr. kørsel og `samples.csv` med målepunkterne over tid. Filerne bruger semikolon og punktum som decimaltegn.

## Den del der er nem at misforstå

**Semaphoren sidder i pipelinen, og produceren venter, før den starter et hent.** Loftet på 8 er ikke antallet af producers, og det sidder ikke i `HttpPageFetcher`. En producer læser én URL, venter på en plads og starter så hentet. Pladsen gives tilbage i hent-taskens `finally`, også når hentet fejler. Derfor kan der højst være 8 hent i gang, og der samles ikke en liste af tasks, der vokser med antallet af sider. Når producers er færdige, tager pipelinen alle 8 pladser med `CancellationToken.None`. Det kald vender først tilbage, når hvert igangværende hent har sluppet sin plads. Først derefter lukkes sidekøen med `Complete()`.

**Tiden på `PageProcessed` er kø-tid plus behandling.** Tidsstemplet sættes, da HTML allerede er hentet. Eventet måler ventetid på køen, `ProcessingDelayMs` og selve behandlingen. HTTP-tiden er ikke med. Reporteren lægger tiderne sammen med `Interlocked.Add` og skriver gennemsnittet til sidst.

**`MaxPages` er planlagte URL'er, ikke vellykkede svar.** En side der giver 503 tæller med i de 5000 og ender under HentFejlet. Derfor kan Hentet være mindre end Planlagt, mens `Planlagt = Hentet + HentFejlet` stadig holder. De tre kontroller gælder en kørsel, der ender normalt. Ved annullering er hullerne forventede, og de skrives for sig selv, så de ikke ligner tab.

**Backpressure kan først ses, når behandlingen er langsommere end hentningen.** Med `ProcessingDelayMs` 0 er ordtællingen så let, at køen ikke når at blive fuld. Sættes ventetiden op, bliver consumers langsommere end de 8 hent, køen lægger sig på 16, og den højeste observerede længde når `QueueCapacity`.

## Et billede af det

Frontieren er en bestillingsliste, hvor hver ret kun må stå én gang, og listen lukker efter 5000 retter. Producers er tjenere, der først venter på en af otte nøgler, før de går ud i køkkenet. De lægger ikke en stak af ubetjente bestillinger ved siden af. Nøglen leveres tilbage, når tallerkenen er sat på hylden, eller når køkkenet afviser den. Køen med 16 pladser er hylden mellem køkken og opvask: er hylden fuld, venter tjeneren med den næste tallerken. Consumers er dem, der tager en tallerken og gør arbejdet færdigt. `ProcessingDelayMs` er den pause, de holder, så hylden kan nå at blive fyldt.

## Fagbegreber

Begreberne nedenfor er dem, kommentarerne i koden bruger. Hvert begreb er knyttet til det sted i crawleren, hvor det kan ses.

**Pipeline.** Arbejdet er delt i trin, der kører samtidig, med en kø imellem. Her er trinene hentning og behandling. En side kan ligge på køen, mens den næste side allerede hentes.

**Producer og consumer.** En producer lægger arbejde ind. En consumer tager det ud og gør det færdigt. De to producers læser URL'er, venter på en semaphore-plads og starter et hent, som skriver `PageResult` på køen. De fire consumers læser køen og kalder `PageProcessor`. De deler køen og behøver ikke kende hinandens løkker.

**Frontier.** Mængden af URL'er, crawleren endnu skylder at hente, plus dem den allerede har set. Uden den ville de samme links blive hentet i ring. `MaxPages` er loft over, hvor mange nye URL'er frontieren tager ind. `Add` returnerer true kun for dem, der kom med under loftet.

**Backpressure.** Når et trin er langsommere end det forrige, må det hurtige trin vente, så køen ikke vokser uden grænse. Køen har plads til 16 sider og `FullMode.Wait`. Et hent, der vil skrive side 17, står stille, indtil en consumer har taget en side. `ProcessingDelayMs` gør behandlingen langsom nok til, at det sker.

**Bounded channel.** En kø med et fast loft og med async læsning og skrivning. URL-frontieren bruger en ubegrænset kanal, fordi loftet der hedder `MaxPages`. Sidekøen er begrænset, fordi behandlingen skal kunne sige fra. `reader.Count` lige efter en skrivning er den længde, opsummeringen husker toppen af.

**Semaphore.** En tæller, der lukker et bestemt antal kald ind og holder resten ventende. `SemaphoreSlim` i `CrawlPipeline` starter på 8. Produceren tager én plads, før den starter et hent, og hentet giver den tilbage i `finally`, også når kaldet fejler. Uden `finally` ville en fejl æde en plads for altid, og crawleren ville gå i stå, når alle otte var brugt op. Nedlukningen tager alle otte pladser, før sidekøen lukkes, og ved dermed, at ingen hent stadig skriver.

**Atomisk operation.** Et skridt, som andre tråde ikke kan se halvt færdigt. `ConcurrentDictionary.TryAdd` lader kun én tråd vinde en URL. `Interlocked.Increment` og `Decrement` tæller `_scheduled`, `_pending` og tællerne uden at to tråde læser det samme tal og begge skriver det samme næste tal. `CompareExchange` lægger kun en ny kølængde ind, hvis den stadig er større end den værdi, der står der. `Volatile.Read` sørger for, at opsummeringen læser den seneste værdi.

**Cancellation.** En fælles besked om, at arbejdet skal stoppe. Ctrl+C kalder `Cancel()` på én `CancellationTokenSource`. Tokenet sendes med ned i læsning af frontieren, ventetiden på en semaphore-plads, HTTP-kaldet og skrivning til sidekøen, så nye hent kan slippe. Consumers læser sidekøen uden det token, og deres `Task.Delay` er også uden token, så de tømmer de sider, der allerede er skrevet. Pipelinen venter derefter på de igangværende hent med `CancellationToken.None`, før køen lukkes.

**Composition root.** Det ene sted, hvor de konkrete klasser vælges og sættes sammen. I `Crawler.Experiments/Program.cs` oprettes `CrawlerConfig`, `HttpPageFetcher` og `CrawlPipeline`. Resten af koden modtager det, den skal bruge, og finder ikke selv på HTTP-klienten.

**Controller (GRASP).** Objektet, der tager imod et forløb og fordeler det til dem, der ejer hver del. `CrawlPipeline.RunAsync` starter producers og consumers. Den henter ikke selv HTML, finder ikke links og tæller ikke ord. Den kalder `Frontier`, `IPageFetcher`, `LinkExtractor`, `PageProcessor` og `CrawlCounters`.

**Creator (GRASP).** Den klasse, der bruger et objekt tæt, er en naturlig ejer af det. Pipelinen opretter selv `Frontier`, `LinkExtractor`, `PageProcessor` og semaphoren, fordi det kun er den, der bruger dem. Fetcheren kommer udefra, fordi programmet skal kunne vælge, hvordan sider hentes.

**Single Responsibility (SRP).** En klasse har én grund til at ændre sig. `LinkExtractor` ændres, når link-reglerne ændres. `PageProcessor` ændres, når behandlingen af HTML ændres. `CrawlCounters` ændres, når optællingen ændres. `HttpPageFetcher` ændres, når HTTP-kaldet ændres.

**Information Expert (GRASP).** Ansvaret lægges hos den, der allerede har den viden, der skal til. Frontieren ved, hvilke URL'er der er set, så den afgør, om en URL er ny, og hvornår der ikke er mere. Pipelinen bestemmer, hvor mange hent der må være i gang, så semaphoren bor hos den. Tællerne og de tre kontroller bor i `CrawlCounters`.

**Dependency Inversion (DIP).** En højere del afhænger af en abstraktion, som den lavere del implementerer. Logiklaget ejer `IPageFetcher`. Datalaget implementerer det med `HttpPageFetcher`. Pipelinen kan derfor køre uden at vide, at siderne kommer over HTTP.

**Protected Variations.** Det, der forventes at skifte, gemmes bag et stabilt interface. Skift fra HTTP til en falsk fetcher i en test kræver en ny klasse, der implementerer `IPageFetcher`. `CrawlPipeline` bliver stående.

**Low Coupling.** En del kender så lidt som muligt til de andres indre. Pipelinen kender en `IPageFetcher` og en kanal med `PageResult`. Den kender ikke `HttpClient`. Konsollen kender events. Pipelinen kender ikke `Console.WriteLine`.

**Observer.** En kilde fyrer en hændelse. Andre melder sig til, hvis de vil høre den. `CrawlPipeline` har `FetchFailed` og `PageProcessed`. `ConsoleReporter.Attach` abonnerer på begge: den skriver fejlene og lægger latensen sammen. Pipelinen behøver ikke vide, at modtageren er en konsol.

## Husk dette

Crawleren er en pipeline med to stop. Frontieren stopper, når der ikke er flere nye URL'er under loftet på 5000. Køen stopper, når alle producers er færdige, de igangværende hent har sluppet semaphoren, og consumers har tømt køen. HTTP, linkfund og ordtælling er skilt ad, så hver del kan skiftes uden at de andre kender detaljen.

Vil du længere ned i en enkelt del, så sig til. Frontieren, backpressure på køen og hvad tællerne betyder, når mock-serveren fejler, er de tre steder, der bedst kan betale sig at gå i dybden med.
