namespace Web.Services;

public class LocalStorageService : IStorageService
{
    private readonly string _root;

    public LocalStorageService(IWebHostEnvironment env, ILogger<LocalStorageService> logger)
    {
        _root = Path.GetFullPath(Path.Combine(env.ContentRootPath, "uploads"));
        Directory.CreateDirectory(_root);
        logger.LogWarning(
            "Using LOCAL disk storage at {Root}. Set Storage:ConnectionString to use Azure Blob.", _root);
    }

    public async Task<string> UploadAsync(
        Stream content, string contentType, string extension, string folder = "originals")
    {
        var blobName = $"{folder}/{Guid.NewGuid():N}{extension}";
        var path = ToPath(blobName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file);
        return blobName;
    }

    public Task<byte[]> DownloadAsync(string blobName) =>
        File.ReadAllBytesAsync(ToPath(blobName));

    public string GetReadUrl(string blobName, TimeSpan? lifetime = null) =>
        $"/files/{blobName}";

    public Task DeleteAsync(string blobName)
    {
        var path = ToPath(blobName);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    // Mở tệp để phát từng đoạn (không đọc cả tệp vào bộ nhớ). Không có tệp thì trả về null.
    public Stream? OpenRead(string blobName)
    {
        var path = ToPath(blobName);
        if (!File.Exists(path)) return null;
        return new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 81920, FileOptions.Asynchronous);
    }

    private string ToPath(string blobName)
    {
        var full = Path.GetFullPath(Path.Combine(_root, blobName));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid blob name.");
        return full;
    }
}