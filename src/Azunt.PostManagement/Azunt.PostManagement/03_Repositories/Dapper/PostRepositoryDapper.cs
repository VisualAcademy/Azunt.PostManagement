using Azunt.Models.Common;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Azunt.PostManagement;

public class PostRepositoryDapper : IPostRepository
{
    private readonly string _connectionString;
    private readonly ILogger<PostRepositoryDapper> _logger;

    public PostRepositoryDapper(string connectionString, ILoggerFactory loggerFactory)
    {
        _connectionString = connectionString;
        _logger = loggerFactory.CreateLogger<PostRepositoryDapper>();
    }

    private SqlConnection GetConnection() => new(_connectionString);

    public async Task<Post> AddAsync(Post model)
    {
        model.Created = DateTimeOffset.UtcNow;
        model.Active ??= true;
        model.IsDeleted = false;
        using var conn = GetConnection();
        (model.Id, model.DisplayOrder) = await conn.QuerySingleAsync<(long, int)>(PostSql.Insert, model);
        return model;
    }

    public async Task<IEnumerable<Post>> GetAllAsync()
    {
        using var conn = GetConnection();
        return await conn.QueryAsync<Post>(PostSql.All);
    }

    public async Task<Post> GetByIdAsync(long id)
    {
        using var conn = GetConnection();
        return await conn.QuerySingleOrDefaultAsync<Post>(PostSql.ById, new { Id = id }) ?? new Post();
    }

    public async Task<bool> UpdateAsync(Post model)
    {
        using var conn = GetConnection();
        model.Active ??= true;
        var affected = await conn.ExecuteAsync(PostSql.Update, model);
        return affected > 0;
    }

    public async Task<bool> DeleteAsync(long id)
    {
        const string sql = @"
            UPDATE Posts SET IsDeleted = 1
            WHERE Id = @Id AND IsDeleted = 0";

        using var conn = GetConnection();
        var affected = await conn.ExecuteAsync(sql, new { Id = id });
        return affected > 0;
    }

    public async Task<ArticleSet<Post, int>> GetAllAsync<TParentIdentifier>(
        int pageIndex,
        int pageSize,
        string searchField,
        string searchQuery,
        string sortOrder,
        TParentIdentifier parentIdentifier,
        string category = "")
    {
        using var conn = GetConnection();
        var parameters = new DynamicParameters();
        var sql = PostSql.Page(pageIndex, pageSize, searchField, searchQuery, sortOrder,
            parentIdentifier, category, (key, value) => parameters.Add(key, value));
        using var result = await conn.QueryMultipleAsync(sql, parameters);
        var totalCount = await result.ReadSingleAsync<int>();
        var items = (await result.ReadAsync<Post>()).AsList();
        return new ArticleSet<Post, int>(items, totalCount);
    }

    public async Task<bool> MoveUpAsync(long id)
    {
        const string getCurrent = "SELECT Id, DisplayOrder FROM Posts WHERE Id = @Id AND IsDeleted = 0";
        const string getUpper = @"
            SELECT TOP 1 Id, DisplayOrder
            FROM Posts
            WHERE DisplayOrder < @DisplayOrder AND IsDeleted = 0
            ORDER BY DisplayOrder DESC";
        const string update = "UPDATE Posts SET DisplayOrder = @DisplayOrder WHERE Id = @Id";

        using var conn = GetConnection();
        await conn.OpenAsync();

        var current = await conn.QuerySingleOrDefaultAsync<(long Id, int DisplayOrder)>(getCurrent, new { Id = id });
        if (current.Id == 0) return false;

        var upper = await conn.QuerySingleOrDefaultAsync<(long Id, int DisplayOrder)>(getUpper, new { DisplayOrder = current.DisplayOrder });
        if (upper.Id == 0) return false;

        using var tx = conn.BeginTransaction();
        try
        {
            await conn.ExecuteAsync(update, new { DisplayOrder = upper.DisplayOrder, Id = current.Id }, tx);
            await conn.ExecuteAsync(update, new { DisplayOrder = current.DisplayOrder, Id = upper.Id }, tx);
            await tx.CommitAsync();
            return true;
        }
        catch
        {
            await tx.RollbackAsync();
            return false;
        }
    }

    public async Task<bool> MoveDownAsync(long id)
    {
        const string getCurrent = "SELECT Id, DisplayOrder FROM Posts WHERE Id = @Id AND IsDeleted = 0";
        const string getLower = @"
            SELECT TOP 1 Id, DisplayOrder
            FROM Posts
            WHERE DisplayOrder > @DisplayOrder AND IsDeleted = 0
            ORDER BY DisplayOrder ASC";
        const string update = "UPDATE Posts SET DisplayOrder = @DisplayOrder WHERE Id = @Id";

        using var conn = GetConnection();
        await conn.OpenAsync();

        var current = await conn.QuerySingleOrDefaultAsync<(long Id, int DisplayOrder)>(getCurrent, new { Id = id });
        if (current.Id == 0) return false;

        var lower = await conn.QuerySingleOrDefaultAsync<(long Id, int DisplayOrder)>(getLower, new { DisplayOrder = current.DisplayOrder });
        if (lower.Id == 0) return false;

        using var tx = conn.BeginTransaction();
        try
        {
            await conn.ExecuteAsync(update, new { DisplayOrder = lower.DisplayOrder, Id = current.Id }, tx);
            await conn.ExecuteAsync(update, new { DisplayOrder = current.DisplayOrder, Id = lower.Id }, tx);
            await tx.CommitAsync();
            return true;
        }
        catch
        {
            await tx.RollbackAsync();
            return false;
        }
    }
}
