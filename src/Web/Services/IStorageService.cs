namespace Web.Services;

public interface IStorageService
{
    Task<string> UploadAsync(Stream content, string contentType, string extension, string folder = "originals");
    Task<byte[]> DownloadAsync(string blobName);
    string GetReadUrl(string blobName, TimeSpan? lifetime = null);
    Task DeleteAsync(string blobName);
}