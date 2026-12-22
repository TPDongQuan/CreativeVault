namespace Web.Models;

// Một tài khoản đăng nhập. Mỗi ảnh, tranh, bài nhạc (MediaItem) thuộc về đúng một tài khoản qua OwnerId.
public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // Tên đăng nhập: chỉ chữ cái, số, dấu chấm, gạch dưới, gạch ngang. Không phân biệt hoa thường.
    public string Username { get; set; } = "";

    // Mật khẩu đã băm (pbkdf2-sha256$số-vòng$muối$băm). Không bao giờ lưu mật khẩu thật.
    public string PasswordHash { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}