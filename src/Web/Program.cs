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

// Chia sẻ trong mạng nội bộ: đặt biến môi trường CreativeVault__Share=1 (share.ps1 làm việc này) để web
// lắng nghe trên mọi card mạng. Mặc định (không đặt) thì chỉ máy này truy cập được (localhost).
if (builder.Configuration["CreativeVault:Share"] == "1")
{
    builder.WebHost.UseUrls("http://0.0.0.0:5000");
}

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

// Lỗi bất ngờ chỉ trả "Lỗi máy chủ", không để lộ chi tiết (đường dẫn, mã nguồn) cho người đang truy cập.
// Chi tiết lỗi vẫn được ghi ở cửa sổ đang chạy web.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = "Lỗi máy chủ. Hãy thử lại sau." });
}));

// Vài tiêu đề bảo mật cho mọi phản hồi. Gắn đúng lúc phản hồi sắp gửi đi (OnStarting), để bộ xử lý lỗi ở trên không xoá mất.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        return Task.CompletedTask;
    });
    await next();
});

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