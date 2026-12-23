// Mục đích: gom 4 API của trang web vào một chỗ, theo đúng bảng hợp đồng trong README. Đây là nơi điều phối: gọi IStorageService để cất file, gọi AppDbContext để ghi database.

// Hàm	Mục đích	Input → Output
// UploadAsync	Nhận file mới	Form gồm file, title, type, description, notes → thông tin bản ghi vừa tạo (mã 201)
// ListAsync	Liệt kê, mới nhất trước, lọc theo loại	?type= tuỳ chọn → danh sách bản ghi kèm link xem
// GetAsync	Xem một mục	id → bản ghi kèm link xem, hoặc 404
// DeleteAsync	Xoá một mục	id → 204, hoặc 404

/*
Logic xử lý của UploadAsync:

Kiểm tra request có phải dạng form gửi file không, rồi đọc form.
Kiểm tra lần lượt: có file, có tiêu đề (tối đa 200 ký tự), loại là Image, Drawing hoặc Music. Sai chỗ nào thì trả lỗi 400 kèm câu giải thích.
Kiểm tra đuôi file có nằm trong danh sách cho phép của loại đó không (ảnh: jpg, jpeg, png, webp; nhạc: mp4, mp3, wav, m4a) và dung lượng có vượt giới hạn không (ảnh 20 MB, nhạc 50 MB).
Gửi file cho IStorageService cất, nhận lại tên file.
Tạo một dòng MediaItem với tên file đó rồi lưu vào database.
Trả về thông tin kèm link để xem file.
*/

using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Models;
using Web.Services;

namespace Web.Endpoints;

public record MediaDto(
    Guid Id,
    MediaKind Type,
    string Title,
    string? Description,
    string ContentType,
    long SizeBytes,
    string? Notes,
    string? AnalysisJson,
    MediaStatus Status,
    DateTime CreatedAt,
    string FileUrl,
    string? EnhancedUrl);

public static class MediaEndpoints
{
    private const long MaxImageBytes = 25L * 1024 * 1024;
    private const long MaxMusicBytes = 100L * 1024 * 1024;

    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private static readonly string[] MusicExtensions = [".mp4", ".mp3", ".wav", ".m4a"];

    public static void MapMediaEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/media");
        group.MapPost("/", UploadAsync);
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:guid}", GetAsync);
        group.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> UploadAsync(
        HttpRequest request, AppDbContext db, IStorageService storage, IConfiguration config)
    {
        if (!request.HasFormContentType)
            return Results.BadRequest(new { error = "Send the request as multipart/form-data." });

        var form = await request.ReadFormAsync();

        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0)
            return Results.BadRequest(new { error = "Missing file." });

        var title = form["title"].ToString().Trim();
        if (title.Length == 0 || title.Length > 200)
            return Results.BadRequest(new { error = "Title is required (max 200 characters)." });

        if (!Enum.TryParse<MediaKind>(form["type"].ToString(), ignoreCase: true, out var kind)
            || !Enum.IsDefined(kind))
            return Results.BadRequest(new { error = "Type must be Image, Drawing or Music." });

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var isMusic = kind == MediaKind.Music;
        var allowed = isMusic ? MusicExtensions : ImageExtensions;
        var maxBytes = isMusic ? MaxMusicBytes : MaxImageBytes;

        if (!allowed.Contains(extension))
            return Results.BadRequest(new
            {
                error = $"Allowed extensions for {kind}: {string.Join(", ", allowed)}."
            });

        if (file.Length > maxBytes)
            return Results.BadRequest(new { error = $"File too large (max {maxBytes / 1024 / 1024} MB)." });

        var full = await Quota.CheckStorageAsync(db, request.HttpContext, config, file.Length);
        if (full is not null) return full;
        await using var stream = file.OpenReadStream();
        var blobName = await storage.UploadAsync(stream, file.ContentType, extension);

        var item = new MediaItem
        {
            Type = kind,
            Title = title,
            Description = NullIfEmpty(form["description"].ToString()),
            Notes = NullIfEmpty(form["notes"].ToString()),
            OwnerId = request.HttpContext.User.UserId(),
            OriginalBlob = blobName,
            ContentType = file.ContentType,
            SizeBytes = file.Length
        };
        db.MediaItems.Add(item);
        await db.SaveChangesAsync();

        return Results.Created($"/api/media/{item.Id}", ToDto(item, storage));
    }

    private static async Task<IResult> ListAsync(
        string? type, HttpContext http, AppDbContext db, IStorageService storage)
    {
        IQueryable<MediaItem> query = db.OwnedBy(http).AsNoTracking();

        if (!string.IsNullOrWhiteSpace(type))
        {
            if (!Enum.TryParse<MediaKind>(type, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
                return Results.BadRequest(new { error = "Type must be Image, Drawing or Music." });
            query = query.Where(x => x.Type == kind);
        }

        var items = await query.OrderByDescending(x => x.CreatedAt).ToListAsync();
        return Results.Ok(items.Select(x => ToDto(x, storage)));
    }

    private static async Task<IResult> GetAsync(Guid id, HttpContext http, AppDbContext db, IStorageService storage)
    {
        var item = await db.OwnedBy(http).AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return item is null ? Results.NotFound() : Results.Ok(ToDto(item, storage));
    }

    private static async Task<IResult> DeleteAsync(Guid id, HttpContext http, AppDbContext db, IStorageService storage)
    {
        var item = await db.FindOwnedAsync(http, id);
        if (item is null) return Results.NotFound();

        await storage.DeleteAsync(item.OriginalBlob);
        if (item.EnhancedBlob is not null)
            await storage.DeleteAsync(item.EnhancedBlob);

        db.MediaItems.Remove(item);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static MediaDto ToDto(MediaItem m, IStorageService storage) => new(
        m.Id,
        m.Type,
        m.Title,
        m.Description,
        m.ContentType,
        m.SizeBytes,
        m.Notes,
        m.AnalysisJson,
        m.Status,
        DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc),
        storage.GetReadUrl(m.OriginalBlob),
        m.EnhancedBlob is null ? null : storage.GetReadUrl(m.EnhancedBlob));

    private static string? NullIfEmpty(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}