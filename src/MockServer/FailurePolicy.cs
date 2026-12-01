namespace MockServer;

// SRP: afgør kun, om et svar skal fejle.
// Protected Variations: tilfældigheden er gemt bag et interface, så den kan erstattes (fx i test).
public interface IFailurePolicy
{
    bool ShouldFail();
}

public sealed class RandomFailurePolicy(MockSettings settings) : IFailurePolicy
{
    public bool ShouldFail() => Random.Shared.NextDouble() < settings.FailureRate;
}
