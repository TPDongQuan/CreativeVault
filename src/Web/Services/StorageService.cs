/*
- Mục đích: là nơi duy nhất trong code nói chuyện với Azure Blob. 
Các phần khác (API, AI) chỉ gọi lớp này để cất, lấy, xoá file, không cần biết Azure hoạt động thế nào.

- Các hàm của lớp:
Hàm	Mục đích	Input → Output
UploadAsync	Cất một file lên Blob	Nội dung file, loại file, đuôi file, thư mục → tên blob
DownloadAsync	Lấy nội dung file về (để gửi sang Python)	Tên blob → mảng byte
GetReadUrl	Tạo link xem tạm thời để trình duyệt hiển thị ảnh hoặc phát nhạc	Tên blob, thời hạn → URL có chữ ký
DeleteAsync	Xoá file	Tên blob → không có

- Logic xử lý:
Khi app khởi động, đọc connection string từ secret và tên container media, rồi tạo kết nối tới container.
Upload: đặt cho file một tên ngẫu nhiên (không dùng tên gốc, để tránh trùng và tránh ký tự lạ), gửi lên kèm loại file, rồi trả tên đó để lưu vào database.
Download: gọi Azure lấy file và trả về dạng byte.
Tạo link xem: container là private, nên mỗi lần cần xem phải tạo link có chữ ký, chỉ đọc được và tự hết hạn (mặc định 30 phút).
Xoá: xoá nếu file tồn tại, không báo lỗi nếu file đã mất.
*/

using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;

namespace Web.Services;

public class StorageService : IStorageService
{
    private readonly BlobContainerClient _container;

    public StorageService(IConfiguration config)
    {
        var connectionString = config["Storage:ConnectionString"]
            ?? throw new InvalidOperationException(
                "Missing Storage:ConnectionString. Set it with dotnet user-secrets.");
        var containerName = config["Storage:Container"] ?? "media";
        _container = new BlobContainerClient(connectionString, containerName);
    }

    public async Task<string> UploadAsync(
        Stream content, string contentType, string extension, string folder = "originals")
    {
        var blobName = $"{folder}/{Guid.NewGuid():N}{extension}";
        var blob = _container.GetBlobClient(blobName);
        await blob.UploadAsync(content, new BlobHttpHeaders { ContentType = contentType });
        return blobName;
    }

    public async Task<byte[]> DownloadAsync(string blobName)
    {
        var result = await _container.GetBlobClient(blobName).DownloadContentAsync();
        return result.Value.Content.ToArray();
    }

    public string GetReadUrl(string blobName, TimeSpan? lifetime = null)
    {
        var blob = _container.GetBlobClient(blobName);
        var expires = DateTimeOffset.UtcNow.Add(lifetime ?? TimeSpan.FromMinutes(30));
        return blob.GenerateSasUri(BlobSasPermissions.Read, expires).ToString();
    }

    public Task DeleteAsync(string blobName) =>
        _container.DeleteBlobIfExistsAsync(blobName);
}