var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient();
var app = builder.Build();

app.MapGet("/", () => "Web OK");
app.MapGet("/ping-ai", async (IHttpClientFactory f) =>
    await f.CreateClient().GetStringAsync("http://localhost:8000/health"));

app.Run();