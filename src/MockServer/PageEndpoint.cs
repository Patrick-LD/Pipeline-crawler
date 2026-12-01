namespace MockServer;

// GRASP Controller: modtager forespørgslen og uddelegerer til de klasser, der ejer hvert ansvar.
public sealed class PageEndpoint(MockSettings settings, IPageGenerator pages, IFailurePolicy failures)
{
    public async Task<IResult> HandleAsync(int id)
    {
        await Task.Delay(settings.LatencyMs);

        if (!settings.PageExists(id))
            return Results.NotFound();

        if (failures.ShouldFail())
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);

        return Results.Content(pages.Generate(id), "text/html");
    }
}
