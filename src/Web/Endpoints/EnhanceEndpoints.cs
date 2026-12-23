using System.Net.Http.Headers;
using System.Text.Json;
using Web.Data;
using Web.Services;

namespace Web.Endpoints;

public static class EnhanceEndpoints
{
    public static void MapEnhanceEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/media/{id:guid}/enhance", EnhanceAsync);
    }

    private static IResult Error(string message, int status) =>
        Results.Json(new { error = message }, statusCode: status);

    // Lấy câu báo lỗi từ phản hồi của dịch vụ Python: {"detail": "..."}.
    private static async Task<string> ReadDetailAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
            {
                return detail.GetString() ?? $"Lỗi {(int)response.StatusCode}";
            }
        }
        catch (JsonException)
        {
            // phản hồi không phải JSON
        }
        return $"Lỗi {(int)response.StatusCode}";
    }

    private static async Task<IResult> EnhanceAsync(
        Guid id,
        HttpContext http,
        string? mode,
        AppDbContext db,
        IStorageService storage,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<Program> logger)
    {
        var item = await db.FindOwnedAsync(http, id);
        if (item is null) return Error("Không tìm thấy mục này.", 404);

        var type = item.Type.ToString();
        if (type == "Music") return Error("Chỉ làm rõ được ảnh và tranh vẽ.", 400);

        // Mặc định: tranh vẽ dùng "drawing", ảnh dùng "photo". Có thể ghi đè bằng ?mode=
        mode = string.IsNullOrWhiteSpace(mode) ? (type == "Drawing" ? "drawing" : "photo") : mode.Trim().ToLowerInvariant();
        if (mode != "photo" && mode != "drawing") return Error("mode chỉ có thể là photo hoặc drawing.", 400);

         var blocked = await Quota.TryUseAsync(db, http, config, "enhance");
        if (blocked is not null) return blocked;
        var original = await storage.DownloadAsync(item.OriginalBlob);

        var baseUrl = (config["AiService:BaseUrl"] ?? "http://localhost:8000").TrimEnd('/');
        var client = httpFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(120);

        byte[] enhanced;
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(original);
            file.Headers.ContentType = new MediaTypeHeaderValue(item.ContentType);
            form.Add(file, "file", Path.GetFileName(item.OriginalBlob));

            using var response = await client.PostAsync($"{baseUrl}/enhance-image?mode={mode}", form);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadDetailAsync(response);
                logger.LogWarning("AI service returned {Status}: {Detail}", (int)response.StatusCode, detail);
                return Error($"Dịch vụ AI báo lỗi: {detail}", 502);
            }
            enhanced = await response.Content.ReadAsByteArrayAsync();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Cannot reach AI service at {Url}", baseUrl);
            return Error("Không kết nối được dịch vụ AI. Hãy chạy dịch vụ Python (uvicorn) rồi thử lại.", 502);
        }
        catch (TaskCanceledException)
        {
            return Error("Dịch vụ AI xử lý quá lâu. Hãy thử lại sau.", 504);
        }

        using var stream = new MemoryStream(enhanced);
        var newBlob = await storage.UploadAsync(stream, "image/jpeg", ".jpg", "enhanced");

        var oldBlob = item.EnhancedBlob;
        item.EnhancedBlob = newBlob;
        await db.SaveChangesAsync();

        // Làm rõ lại lần nữa thì xoá bản cũ để khỏi thừa file.
        if (!string.IsNullOrEmpty(oldBlob)) await storage.DeleteAsync(oldBlob);

        return Results.Ok(new { id = item.Id, mode, enhancedUrl = storage.GetReadUrl(newBlob, null) });
    }
}