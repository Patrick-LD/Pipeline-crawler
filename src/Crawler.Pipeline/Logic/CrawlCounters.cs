namespace Crawler.Pipeline.Logic;

// SRP / Information Expert: tællerne for én kørsel.
// Pipelinen tæller op med Interlocked, fordi mange tasks tæller samtidig.
public sealed class CrawlCounters
{
    internal int scheduled, fetched, fetchFailed, written, processed, processingFailed, maxQueueLength;

    public int Scheduled => Volatile.Read(ref scheduled);
    public int Fetched => Volatile.Read(ref fetched);
    public int FetchFailed => Volatile.Read(ref fetchFailed);
    public int Written => Volatile.Read(ref written);
    public int Processed => Volatile.Read(ref processed);
    public int ProcessingFailed => Volatile.Read(ref processingFailed);
    public int MaxQueueLength => Volatile.Read(ref maxQueueLength);

    // Højeste kølængde. CompareExchange, så to skrivninger ikke overskriver hinandens maksimum med en lavere værdi.
    internal void ObserveQueueLength(int length)
    {
        int current;
        do
        {
            current = Volatile.Read(ref maxQueueLength);
            if (length <= current)
                return;
        }
        while (Interlocked.CompareExchange(ref maxQueueLength, length, current) != current);
    }
}
