using System.Globalization;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Common.Authentication;
using Common.Models;
using Common.Utilities;

namespace Common.Providers;

internal class StorageProvider
{
    private static BlobContainerClient? _container;

    // Metadata på hver fil, så synkroniseringen kan se, om den er ændret eller slettet
    private const string ModifiedKey = "sharepointmodified";
    private const string DeletedKey = "isdeleted";

    private static async Task<BlobContainerClient> GetContainerAsync()
    {
        if (_container is not null)
        {
            return _container;
        }

        string connectionString = await Authenticator.GetSecretAsync(AppSettings.StorageConnectionStringName);
        _container = new BlobServiceClient(connectionString).GetBlobContainerClient(AppSettings.StorageContainer);
        return _container;
    }

    internal async Task<List<ProcedureDocument>> GetDocumentsAsync()
    {
        BlobContainerClient container = await GetContainerAsync();
        var documents = new List<ProcedureDocument>();

        await foreach (BlobItem blob in container.GetBlobsAsync())
        {
            if (!blob.Name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using var memory = new MemoryStream();
            await container.GetBlobClient(blob.Name).DownloadToAsync(memory);
            memory.Position = 0;

            documents.Add(new ProcedureDocument
            {
                Name = Path.GetFileName(blob.Name),
                Url = string.Empty,
                Text = WordTextExtractor.Extract(memory)
            });
        }

        return documents;
    }

    // Lister filerne i containeren med deres metadata (bruges af synkroniseringen)
    internal async Task<List<StoredFile>> ListFilesAsync()
    {
        BlobContainerClient container = await GetContainerAsync();
        var files = new List<StoredFile>();

        await foreach (BlobItem blob in container.GetBlobsAsync(BlobTraits.Metadata, BlobStates.None, null, CancellationToken.None))
        {
            blob.Metadata.TryGetValue(ModifiedKey, out string? modified);
            blob.Metadata.TryGetValue(DeletedKey, out string? deleted);

            DateTimeOffset? sharePointModified =
                DateTimeOffset.TryParse(modified, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed)
                    ? parsed
                    : null;

            files.Add(new StoredFile(blob.Name, sharePointModified, deleted == "true"));
        }

        return files;
    }

    // Uploader en fil og overskriver den gamle version
    internal async Task UploadAsync(string name, byte[] content, DateTimeOffset sharePointModified)
    {
        BlobContainerClient container = await GetContainerAsync();
        var options = new BlobUploadOptions
        {
            Metadata = new Dictionary<string, string>
            {
                [ModifiedKey] = sharePointModified.ToString("o", CultureInfo.InvariantCulture),
                [DeletedKey] = "false"
            }
        };

        await container.GetBlobClient(name).UploadAsync(new BinaryData(content), options);
    }

    // Markerer en fil som slettet, så indexeren fjerner den fra søgeindekset
    internal async Task MarkDeletedAsync(string name)
    {
        BlobClient blob = (await GetContainerAsync()).GetBlobClient(name);
        BlobProperties properties = await blob.GetPropertiesAsync();

        var metadata = new Dictionary<string, string>(properties.Metadata) { [DeletedKey] = "true" };
        await blob.SetMetadataAsync(metadata);
    }
}
