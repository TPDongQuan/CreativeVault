using Microsoft.EntityFrameworkCore;
using Web.Models;

namespace Web.Data;

// Nâng cấp database cũ lên kiểu nhiều tài khoản mà không mất dữ liệu.
// EnsureCreated chỉ tạo database MỚI, không sửa database đã có, nên ở đây ta tự thêm phần còn thiếu.
// Mọi bước đều chạy lại được nhiều lần mà không hỏng gì.
public static class SchemaUpgrade
{
    public static async Task RunAsync(AppDbContext db, IConfiguration config, ILogger logger)
    {
        // 1. Cột OwnerId (chủ sở hữu) cho bảng MediaItems. Mục cũ tạm có chủ là Guid.Empty (chưa ai).
        if (!await ColumnExistsAsync(db, "MediaItems", "OwnerId"))
        {
            BackupDatabase(db, logger);
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE MediaItems ADD COLUMN OwnerId TEXT NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'");
            logger.LogInformation("Đã thêm cột OwnerId vào bảng MediaItems.");
        }
        await db.Database.ExecuteSqlRawAsync(
            "CREATE INDEX IF NOT EXISTS IX_MediaItems_OwnerId ON MediaItems (OwnerId)");

        // 2. Bảng Users (tài khoản). Tên đăng nhập không phân biệt hoa thường và không được trùng.
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS Users (" +
            "Id TEXT NOT NULL CONSTRAINT PK_Users PRIMARY KEY, " +
            "Username TEXT NOT NULL COLLATE NOCASE, " +
            "PasswordHash TEXT NOT NULL, " +
            "CreatedAt TEXT NOT NULL)");
        await db.Database.ExecuteSqlRawAsync(
            "CREATE UNIQUE INDEX IF NOT EXISTS IX_Users_Username ON Users (Username)");

        // 3. Bảng UsageEvents (mỗi lần dùng phân tích, làm rõ, nhận xét ghi một dòng, để tính giới hạn mỗi ngày).
        await db.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS UsageEvents (" +
            "Id TEXT NOT NULL CONSTRAINT PK_UsageEvents PRIMARY KEY, " +
            "UserId TEXT NOT NULL, " +
            "Kind TEXT NOT NULL, " +
            "CreatedAt TEXT NOT NULL)");
        await db.Database.ExecuteSqlRawAsync(
            "CREATE INDEX IF NOT EXISTS IX_UsageEvents_UserId_Kind_CreatedAt ON UsageEvents (UserId, Kind, CreatedAt)");
            
        // 4. Chuyển tài khoản cũ (đang nằm trong user-secrets) vào bảng Users, rồi giao các mục chưa có chủ cho tài khoản đầu tiên.
        await AdoptOldAccountAsync(db, config, logger);
    }

    private static async Task AdoptOldAccountAsync(AppDbContext db, IConfiguration config, ILogger logger)
    {
        if (!await db.Users.AnyAsync())
        {
            var name = config["Auth:Username"]?.Trim();
            var hash = config["Auth:PasswordHash"];
            if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(hash))
            {
                db.Users.Add(new AppUser { Username = name, PasswordHash = hash });
                await db.SaveChangesAsync();
                logger.LogInformation("Đã chuyển tài khoản \"{User}\" từ user-secrets vào bảng Users.", name);
            }
        }

        var first = await db.Users.OrderBy(u => u.CreatedAt).FirstOrDefaultAsync();
        if (first is null) return;

        var adopted = await db.MediaItems
            .Where(m => m.OwnerId == Guid.Empty)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.OwnerId, first.Id));
        if (adopted > 0)
        {
            logger.LogInformation("Đã giao {Count} mục chưa có chủ cho tài khoản \"{User}\".", adopted, first.Username);
        }
    }

    private static async Task<bool> ColumnExistsAsync(AppDbContext db, string table, string column)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    // Trước khi sửa database cũ, chép nó sang một tệp dự phòng (chỉ làm một lần).
    private static void BackupDatabase(AppDbContext db, ILogger logger)
    {
        var source = db.Database.GetDbConnection().DataSource;
        if (string.IsNullOrWhiteSpace(source) || source.Contains(":memory:", StringComparison.OrdinalIgnoreCase)) return;

        var path = Path.GetFullPath(source);
        if (!File.Exists(path)) return;

        var backup = Path.Combine(
            Path.GetDirectoryName(path)!,
            Path.GetFileNameWithoutExtension(path) + ".before-multiuser" + Path.GetExtension(path));
        if (File.Exists(backup)) return;

        File.Copy(path, backup);
        logger.LogWarning("Đã sao lưu database cũ vào {Backup}", backup);
    }
}