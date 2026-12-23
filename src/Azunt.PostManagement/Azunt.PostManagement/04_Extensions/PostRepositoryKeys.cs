using Azunt.Models.Enums;

namespace Azunt.PostManagement;

/// <summary>Keys for IPostRepository. Default follows the application's configured provider.</summary>
public static class PostRepositoryKeys
{
    public const string Default = "Default";
    public const string EfCore = nameof(RepositoryMode.EfCore);
    public const string Dapper = nameof(RepositoryMode.Dapper);
    public const string AdoNet = nameof(RepositoryMode.AdoNet);
}
