using System.Collections.Concurrent;
using System.Threading.Channels;

namespace Crawler.Pipeline.Logic;

// SRP / Information Expert: holder styr på hvilke URL'er der skal hentes, og hvornår der ikke er mere.
public sealed class Frontier(int maxPages)
{
    private readonly ConcurrentDictionary<string, byte> _seen = new();
    private readonly Channel<string> _urls = Channel.CreateUnbounded<string>();

    private int _scheduled; // URL'er lagt i frontieren i alt
    private int _pending;   // URL'er i frontieren + forespørgsler i gang

    // true, når URL'en faktisk blev lagt i kanalen under maxPages.
    public bool Add(string url)
    {
        // TryAdd er atomisk: kun én tråd kan tilføje en given URL, så den hentes aldrig to gange.
        if (!_seen.TryAdd(url, 0))
            return false;

        // Stopbetingelse 1: højst maxPages URL'er kommer nogensinde i frontieren.
        if (Interlocked.Increment(ref _scheduled) > maxPages)
            return false;

        Interlocked.Increment(ref _pending);
        _urls.Writer.TryWrite(url); // ubegrænset kanal, så TryWrite lykkes altid
        return true;
    }

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken ct) => _urls.Reader.ReadAllAsync(ct);

    // Kaldes, når en URL er færdig (hentet eller fejlet), EFTER dens links er lagt i frontieren.
    public void MarkDone()
    {
        // Stopbetingelse 2: _pending = 0 betyder, at frontieren er tom OG ingen forespørgsler er i gang.
        // Decrement er atomisk, så præcis én tråd ser 0 og lukker frontieren.
        if (Interlocked.Decrement(ref _pending) == 0)
            _urls.Writer.Complete();
    }
}
