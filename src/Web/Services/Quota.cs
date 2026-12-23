using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Models;

namespace Web.Services;

// Mục đích: giới hạn mỗi người dùng bao nhiêu dung lượng và bao nhiêu lượt AI mỗi ngày.
// Lý do: ổ đĩa của máy chủ có hạn, và hạn mức OpenRouter miễn phí (khoảng 50 lượt mỗi ngày) dùng chung cho TẤT CẢ mọi người.
// Ngày được tính theo giờ UTC, trùng lúc OpenRouter đặt lại hạn mức (0 giờ UTC, tức 7 giờ sáng giờ Việt Nam).
//
// Các số mặc định đổi được bằng cấu hình (user-secrets hoặc biến môi trường), ví dụ:
//     dotnet user-secrets set "Limits:ReviewPerDay" "10" --project src\Web
//   Limits:StorageMB          dung lượng mỗi người (mặc định 2048)
//   Limits:AnalyzePerDay      lượt phân tích nhạc mỗi người mỗi ngày (mặc định 30)
//   Limits:EnhancePerDay      lượt làm rõ ảnh mỗi người mỗi ngày (mặc định 30)
//   Limits:ReviewPerDay       lượt nhận xét AI mỗi người mỗi ngày (mặc định 5)
//   Limits:ReviewTotalPerDay  lượt nhận xét AI của TẤT CẢ mọi người mỗi ngày (mặc định 40, thấp hơn 50 của OpenRouter)
//   Limits:ExemptUsers        tên đăng nhập không bị giới hạn riêng, cách nhau bằng dấu phẩy (ví dụ: quan). Mặc định để trống.
// Người được miễn vẫn bị tính vào giới hạn chung ReviewTotalPerDay, để không làm hết hạn mức của cả nhóm.
public static class Quota
{
    public sealed record Limits(long StorageBytes, int AnalyzePerDay, int EnhancePerDay, int ReviewPerDay, int ReviewTotalPerDay);

    // Chỉ cho một yêu cầu đếm và ghi cùng lúc, để bấm liên tục nhiều lần không vượt được giới hạn.
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static Limits Read(IConfiguration config) => new(
        config.GetValue("Limits:StorageMB", 2048L) * 1024 * 1024,
        config.GetValue("Limits:AnalyzePerDay", 30),
        config.GetValue("Limits:EnhancePerDay", 30),
        config.GetValue("Limits:ReviewPerDay", 5),
        config.GetValue("Limits:ReviewTotalPerDay", 40));

    public static bool IsExempt(IConfiguration config, string? username) =>
        !string.IsNullOrWhiteSpace(username)
        && (config["Limits:ExemptUsers"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(username, StringComparer.OrdinalIgnoreCase);

    public static DateTime DayStart() => DateTime.UtcNow.Date;

    // Dung lượng đã dùng: kích thước các tệp gốc, cộng thêm một lần nữa cho mỗi mục đã có bản làm rõ (ước tính bằng đúng kích thước tệp gốc).
    public static Task<long> UsedBytesAsync(AppDbContext db, Guid userId) =>
        db.MediaItems
            .Where(x => x.OwnerId == userId)
            .SumAsync(x => x.EnhancedBlob != null ? x.SizeBytes * 2 : x.SizeBytes);

    public static Task<int> UsedTodayAsync(AppDbContext db, Guid userId, string kind) =>
        db.UsageEvents.CountAsync(e => e.UserId == userId && e.Kind == kind && e.CreatedAt >= DayStart());

    // Gọi trước khi nhận tệp mới. Trả về null nếu còn chỗ, ngược lại trả về câu báo lỗi (HTTP 413).
    public static async Task<IResult?> CheckStorageAsync(AppDbContext db, HttpContext http, IConfiguration config, long incomingBytes)
    {
        if (IsExempt(config, http.User.Identity?.Name)) return null;

        var limit = Read(config).StorageBytes;
        var used = await UsedBytesAsync(db, http.User.UserId());
        if (used + incomingBytes <= limit) return null;

        return Results.Json(
            new { error = $"Hết dung lượng: bạn đã dùng {Mb(used)} MB trên {Mb(limit)} MB. Hãy xoá bớt tệp cũ rồi tải lại." },
            statusCode: StatusCodes.Status413PayloadTooLarge);
    }

    // Gọi ngay trước khi gửi việc sang dịch vụ AI. Còn lượt thì ghi nhận một lượt và trả về null,
    // hết lượt thì trả về câu báo lỗi (HTTP 429). Các lỗi kiểm tra đầu vào (sai loại, chưa phân tích...) xảy ra trước đó nên không tốn lượt.
    public static async Task<IResult?> TryUseAsync(AppDbContext db, HttpContext http, IConfiguration config, string kind)
    {
        var me = http.User.UserId();
        var limits = Read(config);
        var start = DayStart();

        await Gate.WaitAsync();
        try
        {
            if (kind == "review")
            {
                var total = await db.UsageEvents.CountAsync(e => e.Kind == "review" && e.CreatedAt >= start);
                if (total >= limits.ReviewTotalPerDay)
                {
                    return TooMany("Hôm nay cả nhóm đã dùng hết lượt nhận xét AI miễn phí. Lượt mới có lại lúc 7 giờ sáng (giờ Việt Nam).");
                }
            }

            if (!IsExempt(config, http.User.Identity?.Name))
            {
                var (perDay, label) = kind switch
                {
                    "analyze" => (limits.AnalyzePerDay, "phân tích nhạc"),
                    "enhance" => (limits.EnhancePerDay, "làm rõ ảnh"),
                    "review" => (limits.ReviewPerDay, "nhận xét AI"),
                    _ => throw new ArgumentException("Loại không hợp lệ.", nameof(kind)),
                };
                var used = await UsedTodayAsync(db, me, kind);
                if (used >= perDay)
                {
                    return TooMany($"Bạn đã dùng hết {perDay} lượt {label} hôm nay. Lượt mới có lại lúc 7 giờ sáng (giờ Việt Nam).");
                }
            }

            db.UsageEvents.Add(new UsageEvent { UserId = me, Kind = kind });
            await db.SaveChangesAsync();
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    private static IResult TooMany(string message) =>
        Results.Json(new { error = message }, statusCode: StatusCodes.Status429TooManyRequests);

    // Số MB một chữ số thập phân, viết kiểu Việt Nam (1,5). Bỏ phần lẻ nếu là số tròn (2).
    private static string Mb(long bytes) =>
        (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',');
}