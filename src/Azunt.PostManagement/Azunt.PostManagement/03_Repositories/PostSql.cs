namespace Azunt.PostManagement;

// Keep Dapper and ADO.NET projections, write columns and filters identical.
internal static class PostSql
{
    private const string Columns = """
        Id, Active, Created, CreatedBy, Name, Category, Title, FileName,
        FileSize, DownCount, ParentId, ParentKey, DisplayOrder
        """;

    public const string Insert = """
        INSERT INTO dbo.Posts (Active, Created, CreatedBy, Name, Category, Title, FileName,
            FileSize, DownCount, ParentId, ParentKey, DisplayOrder, IsDeleted)
        OUTPUT INSERTED.Id, INSERTED.DisplayOrder
        SELECT @Active, @Created, @CreatedBy, @Name, @Category, @Title, @FileName,
            @FileSize, @DownCount, @ParentId, @ParentKey, ISNULL(MAX(DisplayOrder), 0) + 1, 0
        FROM dbo.Posts WITH (UPDLOCK, HOLDLOCK) WHERE IsDeleted = 0;
        """;

    public const string Update = """
        UPDATE dbo.Posts SET Active = @Active, Name = @Name, Category = @Category,
            Title = @Title, FileName = @FileName, FileSize = @FileSize, DownCount = @DownCount,
            ParentId = @ParentId, ParentKey = @ParentKey
        WHERE Id = @Id AND IsDeleted = 0;
        """;

    public const string All = "SELECT " + Columns +
        " FROM dbo.Posts WHERE IsDeleted = 0 ORDER BY DisplayOrder, Id";

    public const string ById = "SELECT " + Columns +
        " FROM dbo.Posts WHERE Id = @Id AND IsDeleted = 0";

    public static string Page<T>(int pageIndex, int pageSize, string searchField, string searchQuery,
        string sortOrder, T parentIdentifier, string category, Action<string, object> add)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var where = "IsDeleted = 0";
        if (!string.IsNullOrEmpty(searchQuery))
        {
            where += searchField == "Title" ? " AND CHARINDEX(@Query, Title) > 0" : " AND CHARINDEX(@Query, Name) > 0";
            add("Query", searchQuery);
        }
        if (!string.IsNullOrWhiteSpace(category))
        {
            where += " AND Category = @Category";
            add("Category", category);
        }
        if (parentIdentifier is string key && !string.IsNullOrWhiteSpace(key))
        {
            where += " AND ParentKey = @ParentKey";
            add("ParentKey", key);
        }
        else if (parentIdentifier is int or long && Convert.ToInt64(parentIdentifier) > 0)
        {
            where += " AND ParentId = @ParentId";
            add("ParentId", Convert.ToInt64(parentIdentifier));
        }

        var orderBy = sortOrder switch
        {
            "Name" => "Name",
            "NameDesc" => "Name DESC",
            "DisplayOrderDesc" => "DisplayOrder DESC",
            _ => "DisplayOrder"
        };
        add("Offset", checked(pageIndex * pageSize));
        add("PageSize", pageSize);
        return $"""
            SELECT COUNT(*) FROM dbo.Posts WHERE {where};
            SELECT {Columns} FROM dbo.Posts WHERE {where}
            ORDER BY {orderBy}, Id OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
            """;
    }
}
