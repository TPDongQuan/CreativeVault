namespace Web.Models;

// Một lần dùng tính năng tốn tài nguyên (phân tích nhạc, làm rõ ảnh, nhận xét AI). Mỗi lần ghi một dòng.
// Đếm số dòng của một người trong ngày hôm nay (tính theo giờ UTC) là biết người đó đã dùng bao nhiêu lượt.
public class UsageEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }

    // "analyze", "enhance" hoặc "review".
    public string Kind { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}