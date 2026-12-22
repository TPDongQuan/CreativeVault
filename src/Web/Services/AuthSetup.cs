using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Web.Data;

namespace Web.Services;

public static class AuthSetup
{
    public const string StampClaim = "stamp";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(30);

    public static IServiceCollection AddAppAuth(this IServiceCollection services)
    {
        services.AddMemoryCache();
        services
            .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "cv.auth";
                options.Cookie.HttpOnly = true;                              // JavaScript không đọc được cookie
                options.Cookie.SameSite = SameSiteMode.Strict;               // trang web khác không gửi kèm cookie này được
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // khi chạy HTTPS thật (Azure) thì đổi thành Always
                options.ExpireTimeSpan = TimeSpan.FromDays(14);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = ValidateAsync;
            });
        services.AddAuthorization();
        return services;
    }

    // Mỗi lần có cookie, kiểm tra tài khoản còn tồn tại và mật khẩu chưa bị đặt lại.
    // Kết quả được nhớ 30 giây nên không hỏi database ở mọi yêu cầu.
    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var id = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        var stamp = context.Principal?.FindFirst(StampClaim)?.Value;
        if (Guid.TryParse(id, out var userId) && userId != Guid.Empty && stamp is not null
            && await IsCurrentAsync(context.HttpContext, userId, stamp))
        {
            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    private static async Task<bool> IsCurrentAsync(HttpContext http, Guid userId, string stamp)
    {
        var cache = http.RequestServices.GetRequiredService<IMemoryCache>();
        var current = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CheckEvery;
            var db = http.RequestServices.GetRequiredService<AppDbContext>();
            var hash = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.PasswordHash)
                .FirstOrDefaultAsync();
            return hash is null ? "" : UserStamp.Of(hash);
        });
        return current is { Length: > 0 } && current == stamp;
    }

    // Vừa đăng nhập xong thì ghi dấu mới vào bộ nhớ, để không bị dấu cũ (trước khi đổi mật khẩu) chặn nhầm.
    public static void RememberStamp(IMemoryCache cache, Guid userId, string stamp) =>
        cache.Set(CacheKey(userId), stamp, CheckEvery);

    private static string CacheKey(Guid userId) => "stamp:" + userId;

    // Cổng chặn đặt trước mọi thứ khác (kể cả tệp tĩnh): ai chưa đăng nhập chỉ vào được trang đăng nhập,
    // các tệp css/js của nó và /api/auth. Còn lại thì mặc định bị chặn.
    public static void UseAuthGate(this WebApplication app)
    {
        app.UseAuthentication();
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            if (IsPublic(path) || context.User.Identity?.IsAuthenticated == true)
            {
                await next();
                return;
            }

            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/files"))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Bạn cần đăng nhập." });
                return;
            }

            var back = Uri.EscapeDataString(path + context.Request.QueryString.Value);
            context.Response.Redirect("/login.html?next=" + back);
        });
    }

    private static bool IsPublic(PathString path) =>
        path.Equals("/login.html", StringComparison.OrdinalIgnoreCase)
        || path.Equals("/favicon.ico", StringComparison.OrdinalIgnoreCase)
        || path.StartsWithSegments("/api/auth")
        || path.StartsWithSegments("/css")
        || path.StartsWithSegments("/js");
}