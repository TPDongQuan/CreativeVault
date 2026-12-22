using System.Text.RegularExpressions;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Services;

namespace Web.Endpoints;

// Mục đích: phục vụ ảnh, tranh, nhạc đã tải lên (khi lưu trên đĩa của máy này) và chỉ đưa cho đúng chủ sở hữu.
// Trước đây thư mục uploads được phát công khai cho mọi người đã đăng nhập, nên ai đoán được địa chỉ tệp là xem được.
// Khi lưu ở Azure Blob thì tệp nằm ở Azure, và mục này không làm gì (đường dẫn /files trả về 404).
public static class FileEndpoints
{
    // Tên tệp lưu trên đĩa luôn có dạng originals/<32 ký tự hex>.<đuôi> hoặc enhanced/... Cái gì khác đều bị từ chối.
    private static readonly Regex BlobName = new(
        @"^(originals|enhanced)/[0-9a-f]{32}\.(jpg|jpeg|png|webp|mp4|mp3|wav|m4a)\z",
        RegexOptions.CultureInvariant);

    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public static void MapFileEndpoints(this WebApplication app)
    {
        app.MapGet("/files/{**blob}", async (string blob, HttpContext http, AppDbContext db, IStorageService storage) =>
        {
            if (storage is not LocalStorageService local || !BlobName.IsMatch(blob))
            {
                return Results.NotFound();
            }

            var mine = await db.OwnedBy(http).AnyAsync(x => x.OriginalBlob == blob || x.EnhancedBlob == blob);
            if (!mine)
            {
                return Results.NotFound();
            }

            var stream = local.OpenRead(blob);
            if (stream is null)
            {
                return Results.NotFound();
            }

            http.Response.Headers["X-Content-Type-Options"] = "nosniff";
            http.Response.Headers["Cache-Control"] = "private, max-age=3600";
            var type = ContentTypes.TryGetContentType(blob, out var found) ? found : "application/octet-stream";
            return Results.File(stream, type, enableRangeProcessing: true);
        });
    }
}