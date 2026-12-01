namespace MockServer;

// Information Expert: indstillingerne ved selv, hvad der er gyldigt, og om en side findes.
public sealed record MockSettings
{
    public int LatencyMs { get; init; } = 50;
    public double FailureRate { get; init; } = 0.0;
    public int PageSizeBytes { get; init; } = 2048;
    public int LinksPerPage { get; init; } = 5;
    public int PageCount { get; init; } = 1000;

    public bool PageExists(int id) => id >= 0 && id < PageCount;

    public void Validate()
    {
        if (LatencyMs < 0 || PageSizeBytes < 0 || LinksPerPage < 0 || PageCount < 1
            || FailureRate is < 0 or > 1)
            throw new ArgumentException("Ugyldige Mock-indstillinger.");
    }
}
