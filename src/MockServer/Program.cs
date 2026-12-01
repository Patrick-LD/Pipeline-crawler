// Lokal mock-server til crawler-pipelinen.
// Parametre sættes i appsettings.json eller ved start, fx:
//   dotnet run --project src/MockServer -- --Mock:LatencyMs=100 --Mock:FailureRate=0.05
using MockServer;

var builder = WebApplication.CreateBuilder(args);

// Composition root (Creator / Low Coupling): kun her kobles de konkrete klasser sammen.
var settings = builder.Configuration.GetSection("Mock").Get<MockSettings>() ?? new MockSettings();
settings.Validate();

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<IPageGenerator, HtmlPageGenerator>();
builder.Services.AddSingleton<IFailurePolicy, RandomFailurePolicy>();
builder.Services.AddSingleton<PageEndpoint>();

var app = builder.Build();

app.MapGet("/page/{id:int}", (int id, PageEndpoint endpoint) => endpoint.HandleAsync(id));

app.Run();
