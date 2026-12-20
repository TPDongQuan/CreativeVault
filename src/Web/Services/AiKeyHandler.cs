namespace Web.Services;

// Gắn khoá X-API-Key vào mọi yêu cầu gửi tới dịch vụ AI (Python). Chỉ gắn khi địa chỉ đích đúng là AiService:BaseUrl,
// nên khoá không bao giờ bị gửi nhầm tới một trang web khác.
// Cách làm này gắn khoá cho cả 3 chỗ đang gọi Python (làm rõ ảnh, phân tích nhạc, nhận xét), nên không phải sửa từng tệp endpoint.

public sealed class AiKeyHandler(IConfiguration config) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = config["AiService:ApiKey"];
        var baseUrl = config["AiService:BaseUrl"] ?? "http://localhost:8000";

        if (!string.IsNullOrWhiteSpace(key)
            && request.RequestUri is { IsAbsoluteUri: true } target
            && Uri.TryCreate(baseUrl, UriKind.Absolute, out var ai)
            && string.Equals(target.Host, ai.Host, StringComparison.OrdinalIgnoreCase)
            && target.Port == ai.Port)
        {
            request.Headers.Remove("X-API-Key");
            request.Headers.Add("X-API-Key", key.Trim());
        }

        return base.SendAsync(request, cancellationToken);
    }
}