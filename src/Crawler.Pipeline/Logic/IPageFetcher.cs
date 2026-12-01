namespace Crawler.Pipeline.Logic;

// DIP / Protected Variations: logiklaget ejer interfacet, datalaget implementerer det.
// Pipelinen ved derfor ikke, at siderne kommer over HTTP.
public interface IPageFetcher
{
    Task<string> FetchAsync(string url, CancellationToken ct);
}
