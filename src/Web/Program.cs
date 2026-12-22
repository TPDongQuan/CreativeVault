using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Services;using Web.Endpoints;
using Web.Services;

if (args.Contains("--set-password"))
{
    Environment.ExitCode = PasswordTool.Run();
    return;
}

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 60 * 1024 * 1024);

builder.Services.AddHttpClient();
builder.Services.AddAppAuth();
builder.Services.AddTransient<AiKeyHandler>();
builder.Services.ConfigureHttpClientDefaults(b => b.AddHttpMessageHandler<AiKeyHandler>());
if (string.IsNullOrWhiteSpace(builder.Configuration["Storage:ConnectionString"]))
    builder.Services.AddSingleton<IStorageService, LocalStorageService>();
else
    builder.Services.AddSingleton<IStorageService, StorageService>();
builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlite(builder.Configuration.GetConnectionString("Default")));
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));

var app = builder.Build();
app.UseAuthGate();
app.UseUploadGuard();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    await SchemaUpgrade.RunAsync(db, app.Configuration, app.Logger);
}

if (app.Services.GetRequiredService<IStorageService>() is LocalStorageService)
{
    var uploadsPath = Path.Combine(builder.Environment.ContentRootPath, "uploads");
    Directory.CreateDirectory(uploadsPath);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(uploadsPath),
        RequestPath = "/files"
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapMediaEndpoints();
app.MapEnhanceEndpoints();
app.MapAnalyzeEndpoints();
app.MapReviewEndpoints();
app.MapAuthEndpoints();
app.MapGet("/db-check", async (AppDbContext db) => new
{
    count = await db.MediaItems.CountAsync(),
    users = await db.Users.CountAsync(),
    unowned = await db.MediaItems.CountAsync(m => m.OwnerId == Guid.Empty),
});

app.MapGet("/storage-check", async (IStorageService storage) =>
{
    var text = "hello from CreativeVault";
    using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text));
    var name = await storage.UploadAsync(ms, "text/plain", ".txt", "test");
    var back = System.Text.Encoding.UTF8.GetString(await storage.DownloadAsync(name));
    var url = storage.GetReadUrl(name, TimeSpan.FromMinutes(5));
    return new { name, roundTripOk = back == text, url };
});
app.MapGet("/ping-ai", async (IHttpClientFactory f) =>
    await f.CreateClient().GetStringAsync("http://localhost:8000/health"));

app.Run();