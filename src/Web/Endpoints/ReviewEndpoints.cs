using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Web.Data;
using Web.Services;

namespace Web.Endpoints;

// Trình duyệt gửi { "includeNotes": true/false }: có gửi kèm lời / ý đồ sáng tác cho LLM hay không.
public sealed record ReviewRequest(bool IncludeNotes);

public static class ReviewEndpoints
{
    // Giữ nguyên chữ có dấu khi lưu JSON vào cơ sở dữ liệu (mặc định sẽ đổi thành \uXXXX).
    private static readonly JsonSerializerOptions StoreOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void MapReviewEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/media/{id:guid}/review", ReviewAsync);
    }

    private static IResult Error(string message, int status) =>
        Results.Json(new { error = message }, statusCode: status);

    // Phân tích lại cùng một file thì số liệu không đổi, nên giữ nhận xét đã viết thay vì làm mất.
    public static string KeepReview(string? oldJson, string newJson)
    {
        if (string.IsNullOrWhiteSpace(oldJson)) return newJson;
        try
        {
            if (JsonNode.Parse(oldJson) is not JsonObject old || old["review"] is not JsonNode review) return newJson;
            if (JsonNode.Parse(newJson) is not JsonObject fresh) return newJson;
            fresh["review"] = review.DeepClone();
            return fresh.ToJsonString(StoreOptions);
        }
        catch (JsonException)
        {
            return newJson;
        }
    }

    private static async Task<IResult> ReviewAsync(
        Guid id,
        HttpContext http,
        [FromBody] ReviewRequest? request,
        AppDbContext db,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<Program> logger)
    {
        var item = await db.FindOwnedAsync(http, id);
        if (item is null) return Error("Không tìm thấy mục này.", 404);
        if (item.Type.ToString() != "Music") return Error("Chỉ viết nhận xét cho bài nhạc.", 400);
        if (string.IsNullOrWhiteSpace(item.AnalysisJson))
        {
            return Error("Hãy bấm \"Phân tích\" trước. Nhận xét được viết dựa trên số liệu đó.", 400);
        }

        JsonObject numbers;
        try
        {
            numbers = JsonNode.Parse(item.AnalysisJson) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException)
        {
            return Error("Số liệu phân tích bị hỏng. Hãy bấm \"Phân tích lại\".", 400);
        }
        numbers.Remove("review"); // chỉ gửi số liệu, không gửi lại nhận xét cũ

        var includeNotes = request?.IncludeNotes == true && !string.IsNullOrWhiteSpace(item.Notes);
        var payload = new JsonObject
        {
            ["title"] = item.Title,
            ["notes"] = includeNotes ? item.Notes : null,
            ["analysis"] = numbers,
        };
        
        var blocked = await Quota.TryUseAsync(db, http, config, "review");
        if (blocked is not null) return blocked;
        var baseUrl = (config["AiService:BaseUrl"] ?? "http://localhost:8000").TrimEnd('/');
        var client = httpFactory.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(150); // dịch vụ Python chờ OpenRouter tối đa 90 giây

        string body;
        try
        {
            using var content = new StringContent(payload.ToJsonString(StoreOptions), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync($"{baseUrl}/review-music", content);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await AnalyzeEndpoints.ReadDetailAsync(response);
                logger.LogWarning("Review request failed with {Status}: {Detail}", (int)response.StatusCode, detail);
                return Error(detail, 502);
            }
            body = await response.Content.ReadAsStringAsync();
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Cannot reach AI service at {Url}", baseUrl);
            return Error("Không kết nối được dịch vụ AI. Hãy chạy dịch vụ Python (uvicorn) rồi thử lại.", 502);
        }
        catch (TaskCanceledException)
        {
            return Error("Viết nhận xét quá lâu. Hãy thử lại sau.", 504);
        }

        string text;
        string model;
        try
        {
            using var doc = JsonDocument.Parse(body);
            text = doc.RootElement.GetProperty("text").GetString() ?? "";
            model = doc.RootElement.TryGetProperty("model", out var m) ? m.GetString() ?? "" : "";
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            logger.LogWarning("AI service returned an unreadable review for {Id}", id);
            return Error("Dịch vụ AI trả về nhận xét không hợp lệ.", 502);
        }
        if (string.IsNullOrWhiteSpace(text)) return Error("Dịch vụ AI trả về nhận xét rỗng.", 502);

        // Đọc lại số liệu hiện tại (có thể vừa được phân tích lại trong lúc chờ) rồi gắn nhận xét vào.
        var stored = JsonNode.Parse(item.AnalysisJson)!.AsObject();
        stored["review"] = new JsonObject
        {
            ["text"] = text,
            ["model"] = model,
            ["includedNotes"] = includeNotes,
            ["createdAt"] = DateTime.UtcNow.ToString("O"),
        };
        item.AnalysisJson = stored.ToJsonString(StoreOptions);
        await db.SaveChangesAsync();

        return Results.Content(item.AnalysisJson, "application/json");
    }
}