namespace MedFlow.Api.Services;

/// <summary>
/// Where patient attachment files live. They are never under wwwroot, so the static file middleware can not serve
/// them; every read goes through a controller that checks permissions and writes the audit entry.
/// </summary>
public interface IAttachmentStorage
{
    Task SaveAsync(int patientId, string storedFileName, IFormFile file);

    /// <summary>Full path of an existing file, or null when it is missing.</summary>
    string? Find(int patientId, string storedFileName);

    void Delete(int patientId, string storedFileName);
}

public sealed class LocalAttachmentStorage : IAttachmentStorage
{
    private readonly string _root;
    private readonly string _legacyRoot;

    public LocalAttachmentStorage(IConfiguration config, IWebHostEnvironment env)
    {
        var configured = config["Storage:AttachmentsPath"];
        _root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(env.ContentRootPath, "App_Data", "uploads", "attachments")
            : Path.GetFullPath(configured);
        // Files uploaded before the move still sit here; they are read (and deleted) from it, never written to it
        _legacyRoot = Path.Combine(env.ContentRootPath, "wwwroot", "uploads", "attachments");
    }

    public async Task SaveAsync(int patientId, string storedFileName, IFormFile file)
    {
        var dir = Path.Combine(_root, patientId.ToString());
        Directory.CreateDirectory(dir);
        await using var stream = new FileStream(Path.Combine(dir, SafeName(storedFileName)), FileMode.Create);
        await file.CopyToAsync(stream);
    }

    public string? Find(int patientId, string storedFileName) =>
        new[] { _root, _legacyRoot }
            .Select(r => Path.Combine(r, patientId.ToString(), SafeName(storedFileName)))
            .FirstOrDefault(File.Exists);

    public void Delete(int patientId, string storedFileName)
    {
        foreach (var root in new[] { _root, _legacyRoot })
        {
            var path = Path.Combine(root, patientId.ToString(), SafeName(storedFileName));
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // Stored names are generated server-side (GUID + extension); refuse anything that is not a bare file name
    private static string SafeName(string name) =>
        name == Path.GetFileName(name) && name.Length > 0 ? name : throw new ArgumentException("Invalid stored file name.", nameof(name));
}
