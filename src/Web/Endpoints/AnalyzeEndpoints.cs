using System.Net.Http.Headers;
using System.Text.Json;
using Web.Data;
using Web.Services;

namespace Web.Endpoints;

public static class AnalyzeEndpoints
{
    public static void MapAnalyzeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/media/{id:guid}/analyze", AnalyzeAsync);
    }

    private static IResult Error(string message, int status) =>
        Results.Json(new { error = message }, statusCode: status);

    // Lấy câu báo lỗi từ phản hồi của dịch vụ Python: {"detail": "..."}.
    internal static async Task<string> ReadDetailAsync(HttpResponseMessage response)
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

    private static async Task<IResult> AnalyzeAsync(
        Guid id,
        HttpContext http,
        AppDbContext db,
        IStorageService storage,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<Program> logger)
    {
        var item = await db.FindOwnedAsync(http, id);
        if (item is null) return Error("Không tìm thấy mục này.", 404);
        if (item.Type.ToString() != "Music") return Error("Chỉ phân tích được bài nhạc.", 400);

        var blocked = await Quota.TryUseAsync(db, http, config, "analyze");
        if (blocked is not null) return blocked;
        var original = await storage.DownloadAsync(item.OriginalBlob);

        var baseUrl = (config["AiService:BaseUrl"] ?? "http://localhost:8000").TrimEnd('/');
        var client = httpFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(300); // lần đầu librosa khởi động chậm, bài dài cũng mất thời gian

        string json;
        try
        {
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(original);
            file.Headers.ContentType = MediaTypeHeaderValue.TryParse(item.ContentType, out var contentType)
                ? contentType
                : new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "file", Path.GetFileName(item.OriginalBlob));

            using var response = await client.PostAsync($"{baseUrl}/analyze-audio", form);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadDetailAsync(response);
                logger.LogWarning("AI service returned {Status}: {Detail}", (int)response.StatusCode, detail);
                return Error($"Dịch vụ AI báo lỗi: {detail}", 502);
            }
            json = await response.Content.ReadAsStringAsync();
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

        // Chỉ lưu khi đúng là JSON, để không làm hỏng dữ liệu của bài nhạc.
        try
        {
            using var check = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            logger.LogWarning("AI service returned invalid JSON for {Id}", id);
            return Error("Dịch vụ AI trả về dữ liệu không hợp lệ.", 502);
        }

        json = ReviewEndpoints.KeepReview(item.AnalysisJson, json);
        item.AnalysisJson = json;
        await db.SaveChangesAsync();

        return Results.Content(json, "application/json");
    }
}