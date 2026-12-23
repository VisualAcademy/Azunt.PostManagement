using Azunt.Web.Components.Pages.Posts.Controls;
using Microsoft.AspNetCore.Components.Web;
using DocumentFormat.OpenXml.Packaging;
using Azunt.Apis.Posts;
using Azunt.Models.Enums;
using Azunt.PostManagement;
using Azunt.Web.Components.Pages.Posts.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

const string connection = "Server=localhost;Database=AzuntSmoke;Integrated Security=true";
var directory = Directory.CreateTempSubdirectory("AzuntPosts-");
var app = WebApplication.CreateBuilder();
app.Environment.ContentRootPath = directory.FullName;
try
{
    var modes = new Dictionary<RepositoryMode, Type>
    {
        [RepositoryMode.EfCore] = typeof(PostRepository),
        [RepositoryMode.Dapper] = typeof(PostRepositoryDapper),
        [RepositoryMode.AdoNet] = typeof(PostRepositoryAdoNet)
    };
    foreach (var (mode, expected) in modes)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKeyedPostRepositories(connection, mode.ToString());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions
            { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;
        foreach (var (key, type) in modes)
            Check(sp.GetRequiredKeyedService<IPostRepository>(key.ToString()).GetType() == type, $"Resolve {key}");
        var repo = sp.GetRequiredKeyedService<IPostRepository>(PostRepositoryKeys.Default);
        Check(repo.GetType() == expected, $"Default {mode}");
        Check(ReferenceEquals(repo, sp.GetRequiredService<IPostRepository>()), "Unkeyed alias");
        Check(ReferenceEquals(repo, sp.GetRequiredKeyedService<IPostRepository>(mode.ToString())), "Named alias");
        Check(sp.GetServices<IPostRepository>().Count() == 1, "Single unkeyed repository");
        Check(sp.GetKeyedService<IPostRepository>("unknown") is null, "Missing key");
        using var other = provider.CreateScope();
        Check(!ReferenceEquals(repo, other.ServiceProvider.GetRequiredService<IPostRepository>()), "Isolated scopes");
        var db = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(
            sp.GetRequiredService<PostDbContext>().Database.GetConnectionString());
        Check(db.DataSource == "localhost" && db.InitialCatalog == "AzuntSmoke" && db.IntegratedSecurity, "Connection");
        ActivatorUtilities.CreateInstance<PostExportController>(sp);

        var legacy = new ServiceCollection();
        legacy.AddLogging();
        legacy.AddDependencyInjectionContainerForPostApp(connection, mode);
        using var single = legacy.BuildServiceProvider();
        Check(single.GetRequiredService<IPostRepository>().GetType() == expected, "Legacy registration");
        Console.WriteLine($"PASS {mode}");
    }

    // This service provider intentionally has no unkeyed fallback.
    var keyedOnly = new ServiceCollection();
    keyedOnly.AddLogging();
    keyedOnly.AddKeyedSingleton<IPostRepository, SampleRepository>(PostRepositoryKeys.Default);
    using (var sp = keyedOnly.BuildServiceProvider())
    {
        await using var renderer = new HtmlRenderer(sp,
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PostComboBox>()).ToHtmlString());
        Check(html.Contains("KeyedSample"), "Blazor keyed injection");

        var export = ActivatorUtilities.CreateInstance<PostExportController>(sp);
        var file = (FileContentResult)await export.ExportToExcel();
        using var book = SpreadsheetDocument.Open(new MemoryStream(file.FileContents), false);
        var sheet = book.WorkbookPart!.WorksheetParts.Single().Worksheet;
        Check(sheet?.InnerText.Contains("Test title") == true, "MVC keyed injection and Excel title");
        Console.WriteLine("PASS Blazor rendering and Excel export (keyed only)");
    }

    ExpectInvalid(() => new ServiceCollection().AddKeyedPostRepositories(connection, "Default"));
    ExpectInvalid(() => new ServiceCollection().AddPostStorage("invalid"));
    foreach (var key in new[] { PostStorageRegistration.Local, PostStorageRegistration.AzureBlob })
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IWebHostEnvironment>(app.Environment);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddPostStorage(key);
        using var provider = services.BuildServiceProvider(true);
        using var scope = provider.CreateScope();
        var sp = scope.ServiceProvider;
        var storage = sp.GetRequiredKeyedService<IPostStorageService>(PostStorageRegistration.Default);
        Check(ReferenceEquals(storage, sp.GetRequiredService<IPostStorageService>()), "Storage alias");
        Check(ReferenceEquals(storage, sp.GetRequiredKeyedService<IPostStorageService>(key)), "Storage selection");
        var controller = ActivatorUtilities.CreateInstance<PostFileController>(sp);
        if (key == PostStorageRegistration.AzureBlob)
        {
            Check(storage is AzureBlobStorageService, "Lazy Azure resolution");
            Console.WriteLine("PASS AzureBlob DI (offline)");
            continue;
        }

        Check(storage is LocalPostStorageService, "Local storage");
        const string name = "게시글 + 자료.txt";
        var first = await storage.UploadAsync(new MemoryStream([1, 2]), name);
        var second = await storage.UploadAsync(new MemoryStream([3]), name);
        Check(first == name && second != first, "Unique filenames");
        var result = (FileStreamResult)await controller.Download(first);
        await using (var stream = result.FileStream)
            Check(stream.ReadByte() == 1 && stream.ReadByte() == 2, "Download unchanged bytes");
        foreach (var invalid in new[] { "../a", @"..\a", "/a", "a:b", ".." })
            Check(await controller.Download(invalid) is BadRequestObjectResult, "Invalid name rejected");
        await storage.DeleteAsync(first);
        Check(await controller.Download(first) is NotFoundObjectResult, "Deleted file returns 404");
        await using (var stream = await storage.DownloadAsync(second))
            Check(stream.ReadByte() == 3, "Second file preserved");
        Console.WriteLine("PASS Local upload, collision, download, invalid names, delete");
    }
}
finally { directory.Delete(true); }

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectInvalid(Action action)
{
    try { action(); }
    catch (ArgumentException) { return; }
    throw new InvalidOperationException("Invalid key was accepted.");
}
