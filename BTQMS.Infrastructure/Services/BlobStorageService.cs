using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace BTQMS.Infrastructure.Services;

// ── Blob Storage Interface ────────────────────────────────────────────────────
public interface IBlobStorageService
{
    Task<string> UploadAsync(string blobName, Stream content,
        string contentType, CancellationToken ct = default);
    Task DeleteAsync(string blobName, CancellationToken ct = default);
    string GetUrl(string blobName);
}

// ── Azure Blob Storage Implementation ────────────────────────────────────────
public class AzureBlobStorageService : IBlobStorageService
{
    private readonly BlobContainerClient              _container;
    private readonly ILogger<AzureBlobStorageService> _logger;

    public AzureBlobStorageService(IConfiguration config,
        ILogger<AzureBlobStorageService> logger)
    {
        _logger = logger;
        var connectionString = config["Azure:BlobStorage:ConnectionString"]
            ?? throw new InvalidOperationException(
                "Azure:BlobStorage:ConnectionString is not configured.");
        var containerName = config["Azure:BlobStorage:ContainerName"] ?? "btqms-images";
        _container = new BlobContainerClient(connectionString, containerName);
    }

    public async Task<string> UploadAsync(string blobName, Stream content,
        string contentType, CancellationToken ct = default)
    {
        await _container.CreateIfNotExistsAsync(
            PublicAccessType.Blob, cancellationToken: ct);

        var blobClient = _container.GetBlobClient(blobName);
        await blobClient.UploadAsync(content,
            new BlobHttpHeaders { ContentType = contentType }, cancellationToken: ct);

        _logger.LogInformation("Blob uploaded: {BlobName}", blobName);
        return blobClient.Uri.ToString();
    }

    public async Task DeleteAsync(string blobName, CancellationToken ct = default)
    {
        var blobClient = _container.GetBlobClient(blobName);
        await blobClient.DeleteIfExistsAsync(cancellationToken: ct);
        _logger.LogInformation("Blob deleted: {BlobName}", blobName);
    }

    public string GetUrl(string blobName) =>
        _container.GetBlobClient(blobName).Uri.ToString();
}
