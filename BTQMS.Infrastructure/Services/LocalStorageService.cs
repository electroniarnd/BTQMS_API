using BTQMS.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Infrastructure.Services;

// ── Local / Network Drive Blob Storage ───────────────────────────────────────
// Drop-in replacement for AzureBlobStorageService.
// Stores images on a local or UNC network path (e.g. D:\BoutiqueImages or \\SERVER\Images).
// Returns a URL that maps to the physical path via a static files middleware route.
//
// Config keys needed in appsettings.json:
//   "LocalStorage": {
//     "ImagesPath":    "D:\\BoutiqueImages",   // physical save path
//     "ImagesBaseUrl": "https://localhost:5001/images" // URL prefix for responses
//   }
//
// To serve files, add in Program.cs:
//   app.UseStaticFiles(new StaticFileOptions {
//       FileProvider = new PhysicalFileProvider(
//           builder.Configuration["LocalStorage:ImagesPath"]!),
//       RequestPath = "/images"
//   });

public class LocalStorageService : IBlobStorageService
{
    private readonly string                       _imagesPath;
    private readonly string                       _baseUrl;
    private readonly ILogger<LocalStorageService> _logger;

    public LocalStorageService(IConfiguration config,
        ILogger<LocalStorageService> logger)
    {
        _logger     = logger;
        _imagesPath = config["LocalStorage:ImagesPath"]
            ?? throw new InvalidOperationException(
                "LocalStorage:ImagesPath is not configured in appsettings.json");
        _baseUrl = config["LocalStorage:ImagesBaseUrl"]
            ?? throw new InvalidOperationException(
                "LocalStorage:ImagesBaseUrl is not configured in appsettings.json");

        // Ensure root images directory exists on startup
        Directory.CreateDirectory(_imagesPath);
    }

    // ── UPLOAD ────────────────────────────────────────────────────────────────
    public async Task<string> UploadAsync(string blobName, Stream content,
        string contentType, CancellationToken ct = default)
    {
        // blobName arrives as "variants/1/abcdef123.jpg"
        // Convert path separators for the OS
        var relativePath = blobName.Replace('/', Path.DirectorySeparatorChar);
        var fullPath     = Path.Combine(_imagesPath, relativePath);

        // Create subdirectory if it doesn't exist
        var dir = Path.GetDirectoryName(fullPath)!;
        Directory.CreateDirectory(dir);

        // Write the file
        await using var fileStream = new FileStream(
            fullPath, FileMode.Create, FileAccess.Write, FileShare.None,
            bufferSize: 81920, useAsync: true);
        await content.CopyToAsync(fileStream, ct);

        _logger.LogInformation(
            "Image saved to local storage: {Path} ({Size} bytes)",
            fullPath, fileStream.Length);

        // Return the URL — blobName uses forward slashes for URL
        return GetUrl(blobName);
    }

    // ── DELETE ────────────────────────────────────────────────────────────────
    public Task DeleteAsync(string blobName, CancellationToken ct = default)
    {
        var relativePath = blobName.Replace('/', Path.DirectorySeparatorChar);
        var fullPath     = Path.Combine(_imagesPath, relativePath);

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
            _logger.LogInformation("Image deleted from local storage: {Path}", fullPath);
        }
        else
        {
            _logger.LogWarning(
                "Image not found on disk (may have been deleted already): {Path}", fullPath);
        }

        // Also try to remove the parent variant directory if empty
        var variantDir = Path.GetDirectoryName(fullPath);
        if (variantDir != null && Directory.Exists(variantDir) &&
            !Directory.EnumerateFileSystemEntries(variantDir).Any())
        {
            Directory.Delete(variantDir);
            _logger.LogInformation("Empty variant image directory removed: {Dir}", variantDir);
        }

        return Task.CompletedTask;
    }

    // ── GET URL ───────────────────────────────────────────────────────────────
    public string GetUrl(string blobName)
    {
        // blobName: "variants/1/abc.jpg"
        // Result:   "https://localhost:5001/images/variants/1/abc.jpg"
        var urlPath = blobName.Replace('\\', '/').TrimStart('/');
        return $"{_baseUrl.TrimEnd('/')}/{urlPath}";
    }
}
