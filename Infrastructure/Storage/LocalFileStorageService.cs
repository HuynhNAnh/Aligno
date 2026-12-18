using Aligno.Application.Common;
using Aligno.Application.Interfaces;
using Aligno.Domain.Exceptions;

namespace Aligno.Infrastructure.Storage;

public class LocalFileStorageService : IFileStorageService
{
    private readonly string _rootFullPath;
    private readonly long _maxFileSizeBytes;
    private readonly HashSet<string> _allowedExtensions;
    private static readonly HashSet<string> AvatarExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp"
    };

    public LocalFileStorageService(IConfiguration configuration, IWebHostEnvironment env)
    {
        var configuredRoot = configuration["Storage:RootPath"] ?? "App_Data/uploads";
        _rootFullPath = Path.GetFullPath(Path.IsPathRooted(configuredRoot)
            ? configuredRoot
            : Path.Combine(env.ContentRootPath, configuredRoot));

        _maxFileSizeBytes = configuration.GetValue<long>("Storage:MaxFileSizeBytes", 20_971_520);
        var exts = configuration.GetSection("Storage:AllowedExtensions").Get<string[]>()
                   ?? [".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".csv", ".zip", ".rar", ".7z"];
        _allowedExtensions = new HashSet<string>(exts, StringComparer.OrdinalIgnoreCase);

        Directory.CreateDirectory(_rootFullPath);
    }

    public async Task<StoredFileResult> SaveTaskAttachmentAsync(Guid projectId, Guid taskId, IFormFile file, CancellationToken ct = default)
    {
        ValidateFile(file, _allowedExtensions, _maxFileSizeBytes);

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var relativePath = Path.Combine(projectId.ToString("N"), taskId.ToString("N"), $"{Guid.NewGuid():N}{ext}")
            .Replace('\\', '/');

        var fullPath = ResolveSafeFullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await file.CopyToAsync(stream, ct);

        var contentType = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
        return new StoredFileResult(relativePath, contentType, file.Length);
    }

    public async Task<string> SaveUserAvatarAsync(Guid userId, IFormFile file, CancellationToken ct = default)
    {
        ValidateFile(file, AvatarExtensions, 5_242_880); // 5MB max for avatars

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var relativePath = Path.Combine("avatars", userId.ToString("N"), $"{Guid.NewGuid():N}{ext}")
            .Replace('\\', '/');

        var fullPath = ResolveSafeFullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await file.CopyToAsync(stream, ct);

        return $"/api/v1/users/{userId}/avatar/{Path.GetFileName(fullPath)}";
    }

    public Task<(Stream Content, string ContentType)> OpenReadAsync(string storedPath, string contentType, CancellationToken ct = default)
    {
        var fullPath = ResolveSafeFullPath(storedPath);
        if (!File.Exists(fullPath))
        {
            throw new NotFoundException("Tệp đính kèm không tồn tại trên bộ nhớ lưu trữ.");
        }

        Stream stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult((stream, string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType));
    }

    public Task DeleteAsync(string storedPath, CancellationToken ct = default)
    {
        var fullPath = ResolveSafeFullPath(storedPath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
        return Task.CompletedTask;
    }

    public long CalculateTotalStorageBytes()
    {
        if (!Directory.Exists(_rootFullPath)) return 0;
        long total = 0;
        foreach (var file in Directory.EnumerateFiles(_rootFullPath, "*", SearchOption.AllDirectories))
        {
            try
            {
                total += new FileInfo(file).Length;
            }
            catch
            {
                // Ignore transient locked/deleted files
            }
        }
        return total;
    }

    private static void ValidateFile(IFormFile file, HashSet<string> allowedExtensions, long maxBytes)
    {
        if (file is null || file.Length <= 0)
        {
            throw new ValidationAppException("Tệp tải lên rỗng hoặc không hợp lệ.", ErrorCodes.ValidationFailed);
        }

        if (file.Length > maxBytes)
        {
            throw new ValidationAppException(
                $"Dung lượng tệp vượt quá giới hạn tối đa {maxBytes / (1024 * 1024)} MB.",
                ErrorCodes.FileTooLarge);
        }

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !allowedExtensions.Contains(ext))
        {
            throw new ValidationAppException(
                $"Định dạng tệp '{ext}' không được phép tải lên.",
                ErrorCodes.FileTypeNotAllowed);
        }
    }

    private string ResolveSafeFullPath(string relativePath)
    {
        var normalized = relativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(_rootFullPath, normalized));

        if (!combined.StartsWith(_rootFullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new ForbiddenException("Đường dẫn tệp không hợp lệ.", ErrorCodes.Forbidden);
        }

        return combined;
    }
}
