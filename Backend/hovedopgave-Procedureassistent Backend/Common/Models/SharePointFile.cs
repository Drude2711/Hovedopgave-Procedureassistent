namespace Common.Models;

// En fil i SharePoint-mappen og hvornår den sidst blev ændret
public record SharePointFile(string Name, DateTimeOffset LastModified);
