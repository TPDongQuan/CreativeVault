using Web.Data;
using Web.Services;

namespace Web.Endpoints;

// Mục đích: cho người dùng xem mình đã dùng bao nhiêu dung lượng và bao nhiêu lượt AI hôm nay.
// Mở thử bằng trình duyệt: http://localhost:5000/api/usage (khi đã đăng nhập).
public static class UsageEndpoints
{
    public static void MapUsageEndpoints(this WebApplication app)
    {
        app.MapGet("/api/usage", async (HttpContext http, AppDbContext db, IConfiguration config) =>
        {
            var me = http.User.UserId();
            var limits = Quota.Read(config);
            var exempt = Quota.IsExempt(config, http.User.Identity?.Name);

            object Counter(int used, int limit) => new { used, limit = exempt ? (int?)null : limit };

            return Results.Ok(new
            {
                storage = new
                {
                    usedBytes = await Quota.UsedBytesAsync(db, me),
                    limitBytes = exempt ? (long?)null : limits.StorageBytes,
                },
                today = new
                {
                    analyze = Counter(await Quota.UsedTodayAsync(db, me, "analyze"), limits.AnalyzePerDay),
                    enhance = Counter(await Quota.UsedTodayAsync(db, me, "enhance"), limits.EnhancePerDay),
                    review = Counter(await Quota.UsedTodayAsync(db, me, "review"), limits.ReviewPerDay),
                },
                resetsAtUtc = DateTime.SpecifyKind(Quota.DayStart().AddDays(1), DateTimeKind.Utc),
            });
        });
    }
}