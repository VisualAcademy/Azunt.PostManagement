using Azunt.PostManagement;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;

namespace Azunt.Web.Components.Pages.Posts.Services;

public class AzureBlobStorageService : IPostStorageService
{
    private readonly Lazy<BlobContainerClient> _container;
    private readonly string _subFolder;

    public AzureBlobStorageService(IConfiguration config, string subFolder = "posts")
    {
        _subFolder = subFolder;
        // Reading the list must not require a network call or permission to create containers.
        _container = new Lazy<BlobContainerClient>(() =>
        {
            var connection = config["AzureBlobStorage:Default:ConnectionString"];
            var name = config["AzureBlobStorage:Default:ContainerName"];
            if (string.IsNullOrWhiteSpace(connection) || connection == "..." || string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("Azure Blob Storage configuration is missing.");
            return new BlobContainerClient(connection, name);
        });
    }

    private BlobClient GetBlob(string name) =>
        _container.Value.GetBlobClient($"{_subFolder}/{PostFileName.Validate(name)}");

    public async Task<string> UploadAsync(Stream stream, string fileName)
    {
        PostFileName.Validate(fileName);
        var container = _container.Value;
        if (!(await container.ExistsAsync()).Value)
            await container.CreateIfNotExistsAsync();

        // Browser streams may be non-seekable. Never overwrite another upload on a name collision.
        for (var i = 0; ; i++)
        {
            var name = PostFileName.WithSuffix(fileName, i);
            var blob = GetBlob(name);
            if ((await blob.ExistsAsync()).Value) continue;
            await blob.UploadAsync(stream, overwrite: false);
            return name;
        }
    }

    public async Task<Stream> DownloadAsync(string fileName)
    {
        try
        {
            return (await GetBlob(fileName).DownloadStreamingAsync()).Value.Content;
        }
        catch (RequestFailedException ex) when (ex.ErrorCode == BlobErrorCode.BlobNotFound.ToString())
        {
            throw new FileNotFoundException("Attachment not found.", ex);
        }
    }

    public async Task DeleteAsync(string fileName) => await GetBlob(fileName).DeleteIfExistsAsync();
}
