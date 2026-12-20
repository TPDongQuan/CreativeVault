using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Web.Services;

namespace Web.Endpoints;

// Trình duyệt gửi { "username": "...", "password": "..." }.
public sealed record LoginRequest(string? Username, string? Password);

public static class AuthEndpoints
{
    private const int MaxFailures = 5;
    private static readonly TimeSpan LockWindow = TimeSpan.FromMinutes(15);
    private static readonly ConcurrentDictionary<string, (int Count, DateTime Since)> Failures = new();

    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/login", async (LoginRequest? body, HttpContext http, IConfiguration config) =>
        {
            var expectedUser = config["Auth:Username"];
            var storedHash = config["Auth:PasswordHash"];
            if (string.IsNullOrWhiteSpace(expectedUser) || string.IsNullOrWhiteSpace(storedHash))
            {
                return Results.Json(
                    new { error = "Chưa có tài khoản. Chạy lệnh: dotnet run --project src\\Web -- --set-password" },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }

            var client = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (IsLocked(client))
            {
                return Results.Json(
                    new { error = "Sai quá nhiều lần. Thử lại sau 15 phút." },
                    statusCode: StatusCodes.Status429TooManyRequests);
            }

            // Luôn kiểm tra cả hai để thời gian trả lời không tiết lộ tên đăng nhập đúng hay sai.
            var userOk = SameText(body?.Username?.Trim() ?? "", expectedUser);
            var passwordOk = PasswordHash.Verify(body?.Password ?? "", storedHash);
            if (!(userOk && passwordOk))
            {
                RegisterFailure(client);
                await Task.Delay(400);
                return Results.Json(
                    new { error = "Sai tên đăng nhập hoặc mật khẩu." },
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            Failures.TryRemove(client, out _);
            var identity = new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Name, expectedUser) },
                CookieAuthenticationDefaults.AuthenticationScheme);
            await http.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new { username = expectedUser });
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

    private static bool SameText(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(a)),
            SHA256.HashData(Encoding.UTF8.GetBytes(b)));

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