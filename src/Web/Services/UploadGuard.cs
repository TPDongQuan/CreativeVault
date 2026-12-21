using Microsoft.AspNetCore.Http.Features;

namespace Web.Services;

// Kiểm tra mọi yêu cầu tải lên (POST /api/media) trước khi code lưu tệp chạy.
// Kiểm tra: dung lượng, đuôi tệp, nội dung thật của tệp (đầu tệp), độ dài chữ.
public static class UploadGuard
{
    const long MB = 1024 * 1024;
    const long MaxBody = 101 * MB;      // lớn nhất (nhạc 100 MB) cộng chút dữ liệu của form
    const int MaxFileName = 255;
    const int MaxTitle = 200;
    const int MaxDescription = 1000;
    const int MaxNotes = 5000;

    sealed record Rule(string Label, long MaxBytes, string[] Extensions);

    static readonly Dictionary<string, Rule> Rules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Image"] = new("Ảnh", 25 * MB, [".jpg", ".jpeg", ".png", ".webp"]),
        ["Drawing"] = new("Tranh vẽ", 25 * MB, [".jpg", ".jpeg", ".png", ".webp"]),
        ["Music"] = new("Nhạc", 100 * MB, [".mp4", ".mp3", ".wav", ".m4a"]),
    };

    const string TooBigAll = "Tệp quá lớn. Nhạc tối đa 100 MB, ảnh và tranh vẽ tối đa 25 MB.";

    public static WebApplication UseUploadGuard(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            if (!IsUpload(ctx.Request))
            {
                await next();
                return;
            }

            var problem = await CheckAsync(ctx);
            if (problem is null)
            {
                await next();
                return;
            }

            ctx.Response.StatusCode = problem.Value.Status;
            await ctx.Response.WriteAsJsonAsync(new { error = problem.Value.Message });
        });
        return app;
    }

    static bool IsUpload(HttpRequest req) =>
        HttpMethods.IsPost(req.Method)
        && string.Equals(req.Path.Value?.TrimEnd('/'), "/api/media", StringComparison.OrdinalIgnoreCase);

    static async Task<(int Status, string Message)?> CheckAsync(HttpContext ctx)
    {
        var req = ctx.Request;

        if (req.ContentLength > MaxBody) return (413, TooBigAll);

        // Cho phép thân yêu cầu lớn đến 101 MB, chỉ riêng đường dẫn này.
        var limit = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false }) limit.MaxRequestBodySize = MaxBody;

        if (!req.HasFormContentType) return (415, "Yêu cầu phải gửi tệp dạng form.");

        IFormCollection form;
        try
        {
            form = await req.ReadFormAsync(ctx.RequestAborted);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return (413, TooBigAll);
        }
        catch (InvalidDataException)
        {
            return (413, TooBigAll);
        }
        catch (Exception ex) when (ex is BadHttpRequestException or IOException)
        {
            return (400, "Không đọc được dữ liệu tải lên.");
        }

        // 1. Loại mục (ảnh, tranh vẽ, nhạc)
        var type = form["type"].ToString();
        if (!Rules.TryGetValue(type, out var rule)) return (400, "Loại mục không hợp lệ.");

        // 2. Chữ nhập vào
        var title = form["title"].ToString().Trim();
        if (title.Length == 0) return (400, "Hãy nhập tiêu đề.");
        if (title.Length > MaxTitle) return (400, $"Tiêu đề tối đa {MaxTitle} ký tự.");
        if (title.Any(char.IsControl)) return (400, "Tiêu đề có ký tự không hợp lệ.");
        if (form["description"].ToString().Length > MaxDescription)
            return (400, $"Mô tả tối đa {MaxDescription} ký tự.");
        if (form["notes"].ToString().Length > MaxNotes)
            return (400, $"Ghi chú tối đa {MaxNotes} ký tự.");

        // 3. Đúng một tệp, tên trường là "file"
        if (form.Files.Count != 1 || form.Files[0].Name != "file") return (400, "Hãy chọn đúng một tệp.");
        var file = form.Files[0];

        // 4. Tên tệp
        if (file.FileName.Length > MaxFileName) return (400, $"Tên tệp tối đa {MaxFileName} ký tự.");
        if (file.FileName.Any(char.IsControl)) return (400, "Tên tệp có ký tự không hợp lệ.");

        // 5. Dung lượng
        if (file.Length == 0) return (400, "Tệp rỗng.");
        if (file.Length > rule.MaxBytes)
            return (413, $"Tệp quá lớn. {rule.Label} tối đa {rule.MaxBytes / MB} MB.");

        // 6. Đuôi tệp
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!rule.Extensions.Contains(ext))
        {
            var allowed = string.Join(", ", rule.Extensions.Select(e => e[1..]));
            return (415, $"Loại tệp không được hỗ trợ. {rule.Label} chỉ nhận: {allowed}.");
        }

        // 7. Nội dung thật (12 byte đầu) phải khớp với đuôi tệp
        var head = new byte[12];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ctx.RequestAborted);
        }
        if (read < head.Length || !MatchesExtension(ext, head))
            return (415, $"Nội dung tệp không đúng định dạng {ext[1..]}. Tệp có thể bị đổi đuôi hoặc bị hỏng.");

        return null;
    }

    static bool MatchesExtension(string ext, byte[] h) => ext switch
    {
        ".jpg" or ".jpeg" => h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => h.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        ".webp" => Is(h, 0, "RIFF") && Is(h, 8, "WEBP"),
        ".wav" => Is(h, 0, "RIFF") && Is(h, 8, "WAVE"),
        ".mp3" => Is(h, 0, "ID3") || (h[0] == 0xFF && (h[1] & 0xE0) == 0xE0),
        ".mp4" or ".m4a" => Is(h, 4, "ftyp"),
        _ => false,
    };

    static bool Is(byte[] h, int offset, string text)
    {
        for (var i = 0; i < text.Length; i++)
            if (h[offset + i] != text[i]) return false;
        return true;
    }
}