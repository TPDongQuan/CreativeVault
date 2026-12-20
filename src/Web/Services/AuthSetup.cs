using Microsoft.AspNetCore.Authentication.Cookies;

namespace Web.Services;

public static class AuthSetup
{
    public static IServiceCollection AddAppAuth(this IServiceCollection services)
    {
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
            });
        services.AddAuthorization();
        return services;
    }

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