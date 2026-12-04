# Forklaring af koden

Solutionen `PipelineCrawler` har tre projekter på .NET 9.

| Projekt | Rolle |
| --- | --- |
| `MockServer` | Lokal hjemmeside, crawleren henter sider fra |
| `Crawler.Pipeline` | Selve crawler-pipelinen: logiklaget (`Logic`) og datalaget (`Data`) |
| `Crawler.Experiments` | Måleprogrammet. Det har selv tre lag: `Logic`, `Data` og `Ui` |

## Hele forløbet

Mock-serveren er siden. `Crawler.Pipeline` er crawleren. Den eneste NuGet-pakke er AngleSharp, som `LinkExtractor` bruger til at finde links i HTML. Kø, samtidighed og nedlukning er pipelinens eget design.

Hvordan pipelinen virker, står i [crawler.md](crawler.md).

## Mock-serveren

Serveren lytter på `http://localhost:5080`. Det eneste route er:

```text
GET /page/{id}
```

`id` skal være et heltal. For hvert kald sker der fire ting, i denne rækkefølge:

1. Serveren venter `LatencyMs` millisekunder. Ventetiden gælder også, når svaret senere bliver 404 eller 503.
2. Findes siden ikke, returneres **404**. En side findes, når `id` er fra og med 0 og mindre end `PageCount`. Med `appsettings.json` findes side 0 til 9999. `/page/10000` og `/page/-1` findes ikke.
3. Skal kaldet fejle, returneres **503** uden HTML. Fejlen trækkes tilfældigt for hvert kald ud fra `FailureRate`. `0.0` fejler aldrig. `0.05` fejler cirka hvert tyvende kald. `1` fejler altid. To kald til samme side kan derfor give forskelligt resultat.
4. Ellers returneres **200** med HTML og indholdstypen `text/html`.

`HtmlPageGenerator` bygger siden sådan:

```html
<html><body>
  <a href="/page/17"></a>…øvrige links…
  <p>xxxx…</p>
</body></html>
```

Linkene er tomme `<a>`-tags. Antallet styres af `LinksPerPage`. Hvert link peger på `/page/` plus et tal mellem 0 og `PageCount - 1`.

Tilfældigheden er seedet med side-id'et (`new Random(id)`). Side 42 giver derfor de samme links, hver gang den genereres med de samme indstillinger. Grafen af links ændrer sig ikke mellem kørsler. Fejlene i `RandomFailurePolicy` bruger derimod `Random.Shared` og er ikke seedet, så 503-svar ikke kan gentages fra side-id'et.

`PageSizeBytes` er ikke den færdige sides længde. Generatoren trækker link-tekstens længde fra `PageSizeBytes` og fylder resten med tegnet `x` inde i et `<p>`. Er link-teksten allerede længere end `PageSizeBytes`, udelades fyldet. HTML-skallen ligger oven i, så det færdige svar er længere end `PageSizeBytes`.

Værdierne ligger under `Mock` i `src/MockServer/appsettings.json`. De overskriver recordens egne startværdier. Recordens `PageCount` er 1000, hvis sektionen mangler. Filen sætter den til 10000.

| Indstilling | I appsettings | Betydning |
| --- | --- | --- |
| `LatencyMs` | 50 | Ventetid før hvert svar, i millisekunder. |
| `FailureRate` | 0.0 | Sandsynlighed for 503. Skal være mellem 0 og 1. |
| `PageSizeBytes` | 2048 | Budget for links plus `x`-fyld. Ikke den samlede HTML-længde. |
| `LinksPerPage` | 5 | Antal links på hver side. |
| `PageCount` | 10000 | Antal sider. Gyldige id'er er `0` … `PageCount - 1`. |

`MockSettings.Validate` kaster `ArgumentException` med teksten `Ugyldige Mock-indstillinger.`, hvis ventetid, sidestørrelse eller linkantal er negativt, hvis `PageCount` er under 1, eller hvis `FailureRate` ligger uden for 0–1. Serveren starter ikke, når det sker.

De samme værdier kan overrides fra kommandolinjen, fordi ASP.NET Core binder `--Mock:…` ind over JSON-filen:

```powershell
dotnet run --project src/MockServer -- --Mock:LatencyMs=100 --Mock:FailureRate=0.05
```

`src/MockServer/Program.cs` er det eneste sted, der vælger de konkrete klasser. Den læser `Mock`, validerer, og registrerer én delt instans af hver samarbejdspartner:

- `MockSettings` — tallene og reglen for, om et id findes.
- `HtmlPageGenerator` bag `IPageGenerator` — laver HTML for et id.
- `RandomFailurePolicy` bag `IFailurePolicy` — svarer ja eller nej til, om dette kald skal være 503.
- `PageEndpoint` — tager imod route-kaldet og kører rækkefølgen vent, 404, 503, HTML.

Route-handleren gør ikke arbejdet selv. Den kalder `PageEndpoint.HandleAsync`. Endpointet kender kun de to interfaces, ikke at indholdet er HTML, eller at fejlen kommer fra `Random.Shared`.

## Eksperimenter

`Crawler.Experiments` starter selv mock-serveren som en Release-proces, kører målingerne og gemmer rådata. `Crawler.Pipeline` og `MockServer` ændres ikke. Programmet har tre lag: `Logic` planlægger og måler, `Data` ejer processen og CSV-filerne, `Ui` skriver én statuslinje pr. kørsel. `Program.cs` kobler dem sammen.

Fra solution-roden:

```powershell
dotnet run -c Release --project src/Crawler.Experiments -- skalering
dotnet run -c Release --project src/Crawler.Experiments -- backpressure --reps 5
dotnet run -c Release --project src/Crawler.Experiments -- fejl
dotnet run -c Release --project src/Crawler.Experiments -- stabilitet --minutes 30
dotnet run -c Release --project src/Crawler.Experiments -- alle --reps 5 --minutes 30
```

`--reps` er antallet af gemte kørsler pr. opsætning (standard 5). Den første gyldige kørsel af hver opsætning er opvarmning og gemmes ikke. Fejler startsiden, kasseres forsøget og køres igen, både for opvarmning og for de gemte gentagelser. `--minutes` gælder kun stabilitet (standard 30). Stabilitet gemmer hvert crawl, også det første, så hukommelsen kan sammenlignes fra start. Serveren genstartes, når mock-indstillingerne skifter, og stoppes når gruppen er færdig, ved Ctrl+C og ved fejl.

Rådata ligger i `results/<yyyy-MM-dd_HHmmss>/`. Mappen er ikke i `.gitignore`. Decimaltal skrives med punktum.

| Fil | Indhold |
| --- | --- |
| `runs.csv` | Én linje pr. gemt kørsel. En kørsel, hvor startsiden fejlede, gemmes ikke og tælles i `forkastede_forsoeg`. Ellers: indstillinger, tid, tællere, `gennemstroemning`, `hent_pr_sekund`, latens, hukommelse, kølængde, `kontroller_ok` |
| `latencies.csv` | Én linje pr. behandlet side. Skrives ikke for stabilitet |
| `stability.csv` | Én linje pr. crawl, også når startsiden fejlede. `startside_fejlede` er true eller false |
| `calibration.csv` | Én linje pr. gruppe: 50 svar med status 200, målt én ad gangen, med median, gennemsnit, minimum og maksimum |
| `environment.txt` | Dato, OS, CPU-kerner, .NET-version, git-commit |
