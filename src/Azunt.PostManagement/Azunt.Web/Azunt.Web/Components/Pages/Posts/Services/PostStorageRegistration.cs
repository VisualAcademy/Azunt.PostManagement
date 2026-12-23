using Azunt.PostManagement;

namespace Azunt.Web.Components.Pages.Posts.Services;

public static class PostStorageRegistration
{
    public const string Default = "Default";
    public const string Local = "Local";
    public const string AzureBlob = "AzureBlob";

    public static IServiceCollection AddPostStorage(this IServiceCollection services, string key = AzureBlob)
    {
        if (key is not (Local or AzureBlob))
            throw new ArgumentException("PostManagement:Storage must be Local or AzureBlob.", nameof(key));

        services.AddKeyedScoped<IPostStorageService, LocalPostStorageService>(Local);
        services.AddKeyedScoped<IPostStorageService, AzureBlobStorageService>(AzureBlob);
        services.AddKeyedScoped<IPostStorageService>(Default, (sp, _) =>
            sp.GetRequiredKeyedService<IPostStorageService>(key));
        services.AddScoped<IPostStorageService>(sp => sp.GetRequiredKeyedService<IPostStorageService>(key));
        return services;
    }
}
