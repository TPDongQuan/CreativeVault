using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Models;

namespace Web.Services;

// Mục đích: gom vào một chỗ mọi việc "ai đang đăng nhập" và "mục nào là của người đó".
// Mọi API đều lấy dữ liệu qua OwnedBy hoặc FindOwnedAsync, nên không quên lọc theo chủ sở hữu được.
public static class CurrentUser
{
    // Mã tài khoản đang đăng nhập (nằm trong cookie, đã được kiểm tra ở AuthSetup).
    // Nếu thiếu thì báo lỗi thay vì đoán, để không bao giờ lẫn sang dữ liệu của người khác.
    public static Guid UserId(this ClaimsPrincipal user)
    {
        if (Guid.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) && id != Guid.Empty)
        {
            return id;
        }
        throw new InvalidOperationException("Yêu cầu không có tài khoản đăng nhập hợp lệ.");
    }

    // Chỉ các mục của người đang đăng nhập.
    public static IQueryable<MediaItem> OwnedBy(this AppDbContext db, HttpContext http)
    {
        var me = http.User.UserId();
        return db.MediaItems.Where(x => x.OwnerId == me);
    }

    // Một mục theo mã, chỉ khi nó là của người đang đăng nhập. Mục của người khác trả về null,
    // nên API trả 404 giống hệt như mục không tồn tại (không để lộ mã đó có thật).
    public static Task<MediaItem?> FindOwnedAsync(this AppDbContext db, HttpContext http, Guid id) =>
        db.OwnedBy(http).FirstOrDefaultAsync(x => x.Id == id);
}

public static class UserStamp
{
    // "Dấu vân tay" của mật khẩu hiện tại. Đổi mật khẩu thì dấu đổi, nên cookie đăng nhập cũ hết hiệu lực.
    public static string Of(string passwordHash) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash)))[..16];
}