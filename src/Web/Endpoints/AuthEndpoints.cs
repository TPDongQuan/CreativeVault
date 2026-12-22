using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Web.Data;
using Web.Services;

namespace Web.Endpoints;

// Trình duyệt gửi { "username": "...", "password": "..." }.
public sealed record LoginRequest(string? Username, string? Password);

public static class AuthEndpoints
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockWindow = TimeSpan.FromMinutes(15);
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Since)> Failures = new();

    // Bản băm giả: khi tên đăng nhập không tồn tại vẫn kiểm tra một lần, để thời gian trả lời không tiết lộ tên nào có thật.
    private static readonly string DummyHash = PasswordHash.Create("mat-khau-gia-khong-ai-dung-duoc");

    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/login", async (LoginRequest? body, HttpContext http, AppDbContext db, IMemoryCache cache) =>
        {
            if (!await db.Users.AnyAsync())
            {
                return Results.Json(
                    new { error = "Chưa có tài khoản nào. Dừng web, rồi chạy: cd src\\Web ; dotnet run -- --add-user" },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var client = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (IsLocked(client))
            {
                return Results.Json(
                    new { error = "Sai quá nhiều lần. Thử lại sau 15 phút." },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            var name = (body?.Username ?? "").Trim().ToLowerInvariant();
            var user = name.Length == 0
                ? null
                : await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username.ToLower() == name);

            // Luôn kiểm tra mật khẩu (kể cả khi không có tài khoản) để thời gian trả lời không tiết lộ điều gì.
            var passwordOk = PasswordHash.Verify(body?.Password ?? "", user?.PasswordHash ?? DummyHash);
            if (user is null || !passwordOk)
            {
                RegisterFailure(client);
                await Task.Delay(400);
                return Results.Json(
                    new { error = "Sai tên đăng nhập hoặc mật khẩu." },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            Failures.TryRemove(client, out _);
            var stamp = UserStamp.Of(user.PasswordHash);
            AuthSetup.RememberStamp(cache, user.Id, stamp);

            var identity = new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                    new Claim(ClaimTypes.Name, user.Username),
                    new Claim(AuthSetup.StampClaim, stamp),
                },
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new { username = user.Username });
        });

        app.MapPost("/api/auth/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok();
        });

        app.MapGet("/api/auth/me", (HttpContext http) =>
            http.User.Identity?.IsAuthenticated == true
                ? Results.Ok(new { username = http.User.Identity.Name })
                : Results.Json(new { error = "Chưa đăng nhập." }, statusCode: StatusCodes.Status401Unauthorized));
    }

    private static bool IsLocked(string client) =>
        Failures.TryGetValue(client, out var entry)
        && DateTime.UtcNow - entry.Since < LockWindow
        && entry.Count >= MaxFailures;

    private static void RegisterFailure(string client) =>
        Failures.AddOrUpdate(
            client,
            _ => (1, DateTime.UtcNow),
            (_, old) => DateTime.UtcNow - old.Since >= LockWindow ? (1, DateTime.UtcNow) : (old.Count + 1, old.Since));
}