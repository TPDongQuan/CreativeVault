/*
- Mục đích: mô tả một dòng dữ liệu trong database, 
tức là một ảnh, một tranh hoặc một bài nhạc, theo đúng bảng trong hợp đồng ở README.

- Input và output: không nhận gì. AppDbContext dùng khuôn này để tạo bảng và đọc ghi dữ liệu.

- Logic xử lý:
Khai báo hai danh sách giá trị cố định: loại (MediaKind) và trạng thái (MediaStatus).
Khai báo các cột của bảng.
Cột nào có thể trống thì thêm dấu ?: bản ảnh đã cải thiện, mô tả, ghi chú, kết quả AI.
Gán sẵn giá trị mặc định: Id tự sinh, trạng thái Ready, thời gian tạo là lúc hiện tại (UTC).
*/

namespace Web.Models;

public enum MediaKind { Image, Drawing, Music }

public enum MediaStatus { Ready, Processing, Failed }

public class MediaItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public MediaKind Type { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string OriginalBlob { get; set; } = "";
    public string? EnhancedBlob { get; set; }
    public string ContentType { get; set; } = "";
    public long SizeBytes { get; set; }
    public string? Notes { get; set; }
    public string? AnalysisJson { get; set; }
    public MediaStatus Status { get; set; } = MediaStatus.Ready;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}