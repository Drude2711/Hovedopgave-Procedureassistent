using Common.Models;
using Common.Providers;
using Microsoft.Extensions.Logging;

namespace Common.Services;

// Holder Storage opdateret med procedurerne i SharePoint-mappen
internal class SyncService
{
    private readonly ILogger _logger;
    private readonly GraphProvider _graphProvider;
    private readonly StorageProvider _storageProvider;

    public SyncService(ILogger logger)
    {
        _logger = logger;
        _graphProvider = new GraphProvider();
        _storageProvider = new StorageProvider();
    }

    // SharePoint til Storage
    internal async Task SyncAsync()
    {
        List<SharePointFile> sharePointFiles = await _graphProvider.ListFilesAsync();

        // Sikkerhed: er mappen tom eller forkert sat op, må vi ikke markere alt som slettet
        if (sharePointFiles.Count == 0)
        {
            _logger.LogWarning("Ingen filer fundet i SharePoint, så synkroniseringen stoppes.");
            return;
        }

        Dictionary<string, StoredFile> storedFiles = (await _storageProvider.ListFilesAsync())
            .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

        int uploaded = 0;
        int deleted = 0;

        // Nye og ændrede filer kopieres fra SharePoint til Storage
        foreach (SharePointFile file in sharePointFiles)
        {
            bool isNewOrChanged = !storedFiles.TryGetValue(file.Name, out StoredFile? stored)
                || stored.IsDeleted
                || stored.SharePointModified is null
                || file.LastModified > stored.SharePointModified;

            if (!isNewOrChanged)
            {
                continue;
            }

            byte[] content = await _graphProvider.DownloadFileAsync(file.Name);
            await _storageProvider.UploadAsync(file.Name, content, file.LastModified);
            _logger.LogInformation("Synkronisering: uploadede {Name}", file.Name);
            uploaded++;
        }

        // Filer, der er slettet i SharePoint, markeres som slettet i Storage
        HashSet<string> sharePointNames = sharePointFiles.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (StoredFile stored in storedFiles.Values.Where(f => !f.IsDeleted && !sharePointNames.Contains(f.Name)))
        {
            await _storageProvider.MarkDeletedAsync(stored.Name);
            _logger.LogInformation("Synkronisering: markerede {Name} som slettet", stored.Name);
            deleted++;
        }

        _logger.LogInformation("Synkronisering færdig: {Total} filer i SharePoint, {Uploaded} uploadet, {Deleted} markeret som slettet",
            sharePointFiles.Count, uploaded, deleted);
    }
}
