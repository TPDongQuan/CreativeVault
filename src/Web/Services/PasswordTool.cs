using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.Configuration.UserSecrets;

namespace Web.Services;

// Công cụ đặt tên đăng nhập và mật khẩu. Chạy bằng:  dotnet run --project src\Web -- --set-password
// Mật khẩu chỉ nằm trong bộ nhớ lúc gõ. Thứ được lưu vào user-secrets là bản băm, không phải mật khẩu.
public static class PasswordTool
{
    public static int Run()
    {
        var id = Assembly.GetEntryAssembly()?.GetCustomAttribute<UserSecretsIdAttribute>()?.UserSecretsId;
        if (string.IsNullOrEmpty(id))
        {
            Console.Error.WriteLine("Dự án chưa bật user-secrets. Chạy trước: dotnet user-secrets init --project src\\Web");
            return 1;
        }

        Console.Write("Tên đăng nhập: ");
        var username = (Console.ReadLine() ?? "").Trim();
        if (username.Length == 0)
        {
            Console.Error.WriteLine("Tên đăng nhập không được để trống.");
            return 1;
        }

        var password = ReadSecret("Mật khẩu (ít nhất 10 ký tự): ");
        if (password.Length < 10)
        {
            Console.Error.WriteLine("Mật khẩu quá ngắn: cần ít nhất 10 ký tự.");
            return 1;
        }
        if (password != ReadSecret("Nhập lại mật khẩu: "))
        {
            Console.Error.WriteLine("Hai lần nhập không giống nhau.");
            return 1;
        }

        if (!Save(id, "Auth:Username", username) || !Save(id, "Auth:PasswordHash", PasswordHash.Create(password)))
        {
            return 1;
        }

        Console.WriteLine("Đã lưu tên đăng nhập và mật khẩu (dạng băm) vào user-secrets.");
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

    // Gọi "dotnet user-secrets set" và giấu kết quả in ra, để bản băm không hiện lên màn hình.
    private static bool Save(string secretsId, string name, string value)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in new[] { "user-secrets", "set", name, value, "--id", secretsId })
        {
            info.ArgumentList.Add(arg);
        }

        using var process = Process.Start(info);
        if (process is null)
        {
            Console.Error.WriteLine("Không chạy được lệnh dotnet.");
            return false;
        }
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            Console.Error.WriteLine($"Không lưu được {name} vào user-secrets: {error.Trim()}");
            return false;
        }
        return true;
    }
}