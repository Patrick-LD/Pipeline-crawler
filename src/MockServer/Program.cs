// Lokal mock-server til crawler-pipelinen.
// Parametre sættes i appsettings.json eller ved start, fx:
//   dotnet run --project src/MockServer -- --Mock:LatencyMs=100 --Mock:FailureRate=0.05
using MockServer;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration.GetSection("Mock").Get<MockSettings>() ?? new MockSettings();
settings.Validate();

var endpoint = new PageEndpoint(settings, new HtmlPageGenerator(settings));
var app = builder.Build();
app.MapGet("/page/{id:int}", (int id) => endpoint.HandleAsync(id));
app.Run();
