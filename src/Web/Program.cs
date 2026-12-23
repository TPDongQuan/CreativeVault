using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Endpoints;
using Web.Services;

if (args.Contains("--set-password"))
{
    Console.Error.WriteLine("Lệnh --set-password đã được thay bằng --add-user (tạo tài khoản hoặc đặt lại mật khẩu).");
    Environment.ExitCode = 1;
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

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    await SchemaUpgrade.RunAsync(db, app.Configuration, app.Logger);
}

// Tạo tài khoản: dùng đúng cấu hình và database của máy chủ, rồi thoát, không mở web.
if (args.Contains("--add-user"))
{
    Environment.ExitCode = await UserTool.RunAsync(app.Services);
    return;
}

app.UseAuthGate();
app.UseUploadGuard();

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapMediaEndpoints();
app.MapEnhanceEndpoints();
app.MapAnalyzeEndpoints();
app.MapReviewEndpoints();
app.MapAuthEndpoints();
app.MapFileEndpoints();
app.MapUsageEndpoints();

app.Run();