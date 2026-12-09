namespace Common.Models;

// En fil i Storage, med hvornår den blev ændret i SharePoint, og om den er slettet
public record StoredFile(string Name, DateTimeOffset? SharePointModified, bool IsDeleted);
