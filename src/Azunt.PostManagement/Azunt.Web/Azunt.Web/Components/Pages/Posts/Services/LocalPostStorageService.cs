using Azunt.PostManagement;

namespace Azunt.Web.Components.Pages.Posts.Services;

public class LocalPostStorageService : IPostStorageService
{
    private readonly string _rootPath;
    private readonly ILogger<LocalPostStorageService> _logger;

    public LocalPostStorageService(IWebHostEnvironment env, ILogger<LocalPostStorageService> logger,
        string subFolder = "posts")
    {
        _logger = logger;
        // Serve attachments only via PostFileController, outside wwwroot.
        _rootPath = Path.Combine(env.ContentRootPath, "App_Data", PostFileName.Validate(subFolder));
    }

    private string GetPath(string name) => Path.Combine(_rootPath, PostFileName.Validate(name));

    public async Task<string> UploadAsync(Stream stream, string fileName)
    {
        PostFileName.Validate(fileName);
        Directory.CreateDirectory(_rootPath);
        for (var i = 0; ; i++)
        {
            var name = PostFileName.WithSuffix(fileName, i);
            var path = GetPath(name);
            FileStream file;
            try
            {
                file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            }
            catch (IOException) when (File.Exists(path))
            {
                continue;
            }

            try
            {
                await using (file) await stream.CopyToAsync(file);
                return name;
            }
            catch
            {
                try { File.Delete(path); }
                catch (IOException ex) { _logger.LogWarning(ex, "Unable to clean up incomplete attachment."); }
                throw;
            }
        }
    }

    public Task<Stream> DownloadAsync(string fileName)
    {
        var path = GetPath(fileName);
        if (!File.Exists(path)) throw new FileNotFoundException("Attachment not found.");
        return Task.FromResult<Stream>(File.OpenRead(path));
    }

    public Task DeleteAsync(string fileName)
    {
        var path = GetPath(fileName);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}
