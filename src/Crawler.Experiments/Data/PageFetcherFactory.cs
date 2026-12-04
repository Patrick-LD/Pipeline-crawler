using Crawler.Experiments.Logic;
using Crawler.Pipeline.Data;
using Crawler.Pipeline.Logic;

namespace Crawler.Experiments.Data;

public sealed class PageFetcherFactory(TimeSpan timeout) : IPageFetcherFactory
{
    public IDisposable Open(out IPageFetcher fetcher)
    {
        var opened = new HttpPageFetcher(timeout);
        fetcher = opened;
        return opened;
    }
}