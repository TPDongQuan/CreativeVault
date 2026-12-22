using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Web.Data;
using Web.Models;

namespace Web.Services;

// Công cụ tạo tài khoản (hoặc đặt lại mật khẩu). Chỉ người chạy máy chủ dùng được, bằng lệnh:
//     cd src\Web   rồi   dotnet run -- --add-user
// (chạy trong thư mục src\Web để dùng đúng tệp database của trang web; nên dừng web trước khi chạy)
// Không có trang đăng ký công khai: người lạ không tự tạo được tài khoản.
// Mật khẩu chỉ nằm trong bộ nhớ lúc gõ. Cái được lưu vào database là bản băm, không phải mật khẩu.
public static class UserTool
{
    private static readonly Regex NameRule = new(@"^[A-Za-z0-9._-]{3,32}\z", RegexOptions.CultureInvariant);

    public static async Task<int> RunAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // In ra tệp database đang dùng, để người chạy kiểm tra đúng là tệp của trang web.
        Console.WriteLine("Database: " + Path.GetFullPath(db.Database.GetDbConnection().DataSource));
        Console.Write("Tên đăng nhập (3 đến 32 ký tự: chữ cái không dấu, số, dấu chấm, gạch dưới, gạch ngang): ");
        var username = (Console.ReadLine() ?? "").Trim();
        if (!NameRule.IsMatch(username))
        {
            Console.Error.WriteLine("Tên đăng nhập không hợp lệ. Chỉ dùng chữ cái không dấu, số, . _ - và dài 3 đến 32 ký tự.");
            return 1;
        }

        var lower = username.ToLowerInvariant();
        var existing = await db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == lower);
        if (existing is not null)
        {
            Console.Write($"Tài khoản \"{existing.Username}\" đã có. Đặt lại mật khẩu cho tài khoản này? (y/N): ");
            if (!string.Equals((Console.ReadLine() ?? "").Trim(), "y", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine("Không thay đổi gì.");
                return 0;
            }
        }

        var password = ReadSecret("Mật khẩu (10 đến 128 ký tự): ");
        if (password.Length is < 10 or > 128)
        {
            Console.Error.WriteLine("Mật khẩu cần từ 10 đến 128 ký tự.");
            return 1;
        }
        if (password != ReadSecret("Nhập lại mật khẩu: "))
        {
            Console.Error.WriteLine("Hai lần nhập không giống nhau.");
            return 1;
        }

        var hash = PasswordHash.Create(password);
        if (existing is not null)
        {
            existing.PasswordHash = hash;
        }
        else
        {
            db.Users.Add(new AppUser { Username = username, PasswordHash = hash });
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            Console.Error.WriteLine("Không lưu được. Có thể tên này vừa được tạo ở nơi khác. Hãy thử lại.");
            return 1;
        }

        Console.WriteLine(existing is null
            ? $"Đã tạo tài khoản \"{username}\"."
            : $"Đã đặt lại mật khẩu cho \"{existing.Username}\". Người đó sẽ phải đăng nhập lại (trong vòng 30 giây).");
        return 0;
    }

    // Đọc mật khẩu không hiện ký tự lên màn hình. Nếu đầu vào bị chuyển hướng (không phải bàn phím) thì đọc cả dòng.
    private static string ReadSecret(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine() ?? "";
        }

        var text = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return text.ToString();
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (text.Length > 0)
                {
                    text.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                text.Append(key.KeyChar);
            }
        }
    }
}