using Crawler.Pipeline.Logic;

namespace Crawler.Pipeline.Data;

// Datalaget: det eneste sted, der kender HTTP. Loftet på samtidige hent ligger i pipelinen.
public sealed class HttpPageFetcher(TimeSpan timeout) : IPageFetcher, IDisposable
{
    private readonly HttpClient _http = new() { Timeout = timeout }; // én delt HttpClient

    public Task<string> FetchAsync(string url, CancellationToken ct) => _http.GetStringAsync(url, ct);

    public void Dispose() => _http.Dispose();
}
