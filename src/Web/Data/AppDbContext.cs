/*
- Mục đích: là cầu nối giữa code C# và database. 
Các phần khác chỉ cần hỏi lớp này khi muốn lưu hoặc lấy MediaItem.
- Input và output: nhận cấu hình kết nối (SQLite lúc dev, Azure SQL lúc deploy). 
Cung cấp bảng MediaItems để đọc, thêm, sửa, xoá.

- Logic xử lý:
Nhận cấu hình kết nối từ Program.cs, nên đổi sang Azure SQL sau này chỉ cần đổi một chỗ.
Khai báo bảng MediaItems chứa các MediaItem.
Khi tạo bảng, lưu loại và trạng thái dưới dạng chữ ("Image", "Ready") thay vì số, để mở database ra vẫn đọc hiểu được.
Giới hạn độ dài tiêu đề và đặt chỉ mục theo ngày tạo, để sau này liệt kê mới nhất trước cho nhanh.
*/

using Microsoft.EntityFrameworkCore;
using Web.Models;

namespace Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<MediaItem> MediaItems => Set<MediaItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MediaItem>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(200);
            e.HasIndex(x => x.CreatedAt);
        });
    }
}