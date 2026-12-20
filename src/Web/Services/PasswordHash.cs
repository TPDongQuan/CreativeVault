using System.Security.Cryptography;

namespace Web.Services;

// Băm mật khẩu bằng PBKDF2-SHA256 kèm muối ngẫu nhiên. Chuỗi lưu có dạng: pbkdf2-sha256$số-vòng$muối$băm
// Số vòng nằm ngay trong chuỗi, nên sau này tăng số vòng thì mật khẩu cũ vẫn kiểm tra được.
public static class PasswordHash
{
    private const string Prefix = "pbkdf2-sha256";
    private const int Iterations = 600_000;
    private const int HashBytes = 32;

    public static string Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"{Prefix}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string password, string? stored)
    {
        var parts = stored?.Split('$');
        if (parts is not { Length: 4 } || parts[0] != Prefix || !int.TryParse(parts[1], out var iterations) || iterations < 1)
        {
            return false;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}