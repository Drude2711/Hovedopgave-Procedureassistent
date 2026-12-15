using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Core;
using Common.Authentication;
using Common.Models;
using Common.Utilities;

namespace Common.Providers;

internal class GraphProvider
{
    private static readonly HttpClient _http = new() { BaseAddress = new Uri("https://graph.microsoft.com/v1.0/") };
    private static readonly HttpClient _download = new();
    private static string? _siteId;
    private static readonly ConcurrentDictionary<string, string?> _webUrls = new(StringComparer.OrdinalIgnoreCase);

    // Henter ét dokument
    internal async Task<ProcedureDocument> GetDocumentAsync(string fileName)
    {
        string siteId = await GetSiteIdAsync();

        using JsonDocument item = await GetJsonAsync(
            $"sites/{siteId}/drive/root:/{Uri.EscapeDataString(fileName).Replace("%2F", "/")}");

        string itemId = item.RootElement.GetProperty("id").GetString()!;
        string webUrl = item.RootElement.GetProperty("webUrl").GetString()!;

        byte[] bytes = item.RootElement.TryGetProperty("@microsoft.graph.downloadUrl", out JsonElement downloadUrl)
            ? await DownloadWithRetryAsync(downloadUrl.GetString()!)
            : await DownloadContentAsync(siteId, itemId);
        using var memory = new MemoryStream(bytes);

        return new ProcedureDocument
        {
            Name = Path.GetFileName(fileName),
            Url = webUrl,
            Text = WordTextExtractor.Extract(memory)
        };
    }

    // Bygger link til læsevisning
    internal async Task<string?> GetWebUrlAsync(string fileName)
    {
        if (_webUrls.TryGetValue(fileName, out string? cached))
        {
            return cached;
        }

        string siteId = await GetSiteIdAsync();
        string path = $"{AppSettings.SharePointFolder}/{fileName}";

        using JsonDocument item = await GetJsonAsync(
            $"sites/{siteId}/drive/root:/{Uri.EscapeDataString(path).Replace("%2F", "/")}?$select=sharepointIds");

        string documentId = item.RootElement.GetProperty("sharepointIds").GetProperty("listItemUniqueId").GetString()!;
        string? webUrl = $"https://{AppSettings.SharePointHostname}{AppSettings.SharePointSitePath}/_layouts/15/Doc.aspx?sourcedoc={{{documentId}}}&action=view";
        _webUrls[fileName] = webUrl;
        return webUrl;
    }

    // Tjekker brugerens adgang
    internal async Task<bool> UserHasAccessAsync(string fileName, string userGraphToken)
    {
        string siteId = await GetSiteIdAsync();
        string path = $"{AppSettings.SharePointFolder}/{fileName}";

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"sites/{siteId}/drive/root:/{Uri.EscapeDataString(path).Replace("%2F", "/")}?$select=id");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userGraphToken);

        using HttpResponseMessage response = await _http.SendAsync(request);
        return response.IsSuccessStatusCode;
    }

    // Lister SharePoint-filer
    internal async Task<List<SharePointFile>> ListFilesAsync()
    {
        string siteId = await GetSiteIdAsync();
        string folder = Uri.EscapeDataString(AppSettings.SharePointFolder).Replace("%2F", "/");

        using JsonDocument json = await GetJsonAsync(
            $"sites/{siteId}/drive/root:/{folder}:/children?$select=name,lastModifiedDateTime,file&$top=999");

        var files = new List<SharePointFile>();
        foreach (JsonElement item in json.RootElement.GetProperty("value").EnumerateArray())
        {
            string name = item.GetProperty("name").GetString()!;
            if (!item.TryGetProperty("file", out _) || !name.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            files.Add(new SharePointFile(name, item.GetProperty("lastModifiedDateTime").GetDateTimeOffset()));
        }

        return files;
    }

    // Henter filens indhold
    internal async Task<byte[]> DownloadFileAsync(string fileName)
    {
        string siteId = await GetSiteIdAsync();
        string path = $"{AppSettings.SharePointFolder}/{fileName}";

        using JsonDocument item = await GetJsonAsync(
            $"sites/{siteId}/drive/root:/{Uri.EscapeDataString(path).Replace("%2F", "/")}");

        string itemId = item.RootElement.GetProperty("id").GetString()!;
        return item.RootElement.TryGetProperty("@microsoft.graph.downloadUrl", out JsonElement downloadUrl)
            ? await DownloadWithRetryAsync(downloadUrl.GetString()!)
            : await DownloadContentAsync(siteId, itemId);
    }

    // Download med genforsøg
    private static async Task<byte[]> DownloadWithRetryAsync(string url)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await _download.GetByteArrayAsync(url);
            }
            catch (HttpRequestException) when (attempt < 3)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt));
            }
        }
    }

    // Download via Graph
    private static async Task<byte[]> DownloadContentAsync(string siteId, string itemId)
    {
        using HttpRequestMessage request = await CreateRequestAsync($"sites/{siteId}/drive/items/{itemId}/content");
        using HttpResponseMessage response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }

    // Henter site-ID
    private async Task<string> GetSiteIdAsync()
    {
        if (_siteId is not null)
        {
            return _siteId;
        }

        using JsonDocument site = await GetJsonAsync($"sites/{AppSettings.SharePointHostname}:{AppSettings.SharePointSitePath}");
        _siteId = site.RootElement.GetProperty("id").GetString()!;
        return _siteId;
    }

    // GET-kald til Graph
    private async Task<JsonDocument> GetJsonAsync(string path)
    {
        using HttpRequestMessage request = await CreateRequestAsync(path);
        using HttpResponseMessage response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    // Request med app-token
    private static async Task<HttpRequestMessage> CreateRequestAsync(string path)
    {
        TokenCredential credential = await Authenticator.GetGraphCredentialAsync();
        AccessToken token = await credential.GetTokenAsync(
            new TokenRequestContext(new[] { "https://graph.microsoft.com/.default" }), CancellationToken.None);

        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return request;
    }
}
