namespace MockServer;

// Rækkefølgen er fast: vent, 404, 503, HTML.
public sealed class PageEndpoint(MockSettings settings, HtmlPageGenerator pages)
{
    public async Task<IResult> HandleAsync(int id)
    {
        await Task.Delay(settings.LatencyMs);

        if (!settings.PageExists(id))
            return Results.NotFound();

        if (Random.Shared.NextDouble() < settings.FailureRate)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        return Results.Content(pages.Generate(id), "text/html");
    }
}
