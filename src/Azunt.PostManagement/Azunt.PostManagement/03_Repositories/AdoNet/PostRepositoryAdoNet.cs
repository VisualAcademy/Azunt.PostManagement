using Azunt.Models.Common;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using System.Data;

namespace Azunt.PostManagement;

public class PostRepositoryAdoNet : IPostRepository
{
    private readonly string _connectionString;
    private readonly ILogger<PostRepositoryAdoNet> _logger;

    public PostRepositoryAdoNet(string connectionString, ILoggerFactory loggerFactory)
    {
        _connectionString = connectionString;
        _logger = loggerFactory.CreateLogger<PostRepositoryAdoNet>();
    }

    private SqlConnection GetConnection() => new(_connectionString);

    private static void AddFields(SqlCommand cmd, Post model)
    {
        model.Active ??= true;
        cmd.Parameters.AddWithValue("@Active", model.Active.Value);
        cmd.Parameters.Add("@Name", SqlDbType.NVarChar, 255).Value = (object?)model.Name ?? DBNull.Value;
        cmd.Parameters.Add("@Category", SqlDbType.NVarChar, 255).Value = (object?)model.Category ?? DBNull.Value;
        cmd.Parameters.Add("@Title", SqlDbType.NVarChar, 512).Value = (object?)model.Title ?? DBNull.Value;
        cmd.Parameters.Add("@FileName", SqlDbType.NVarChar, 255).Value = (object?)model.FileName ?? DBNull.Value;
        cmd.Parameters.Add("@FileSize", SqlDbType.Int).Value = (object?)model.FileSize ?? DBNull.Value;
        cmd.Parameters.Add("@DownCount", SqlDbType.Int).Value = (object?)model.DownCount ?? DBNull.Value;
        cmd.Parameters.Add("@ParentId", SqlDbType.BigInt).Value = (object?)model.ParentId ?? DBNull.Value;
        cmd.Parameters.Add("@ParentKey", SqlDbType.NVarChar, 255).Value = (object?)model.ParentKey ?? DBNull.Value;
    }

    private static Post ReadPost(SqlDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        Active = reader.IsDBNull(1) ? null : reader.GetBoolean(1),
        Created = reader.IsDBNull(2) ? default : reader.GetDateTimeOffset(2),
        CreatedBy = reader.IsDBNull(3) ? null : reader.GetString(3),
        Name = reader.IsDBNull(4) ? null : reader.GetString(4),
        Category = reader.IsDBNull(5) ? null : reader.GetString(5),
        Title = reader.IsDBNull(6) ? null : reader.GetString(6),
        FileName = reader.IsDBNull(7) ? null : reader.GetString(7),
        FileSize = reader.IsDBNull(8) ? null : reader.GetInt32(8),
        DownCount = reader.IsDBNull(9) ? null : reader.GetInt32(9),
        ParentId = reader.IsDBNull(10) ? null : reader.GetInt64(10),
        ParentKey = reader.IsDBNull(11) ? null : reader.GetString(11),
        DisplayOrder = reader.IsDBNull(12) ? 0 : reader.GetInt32(12)
    };

    public async Task<Post> AddAsync(Post model)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = PostSql.Insert;
        model.Created = DateTimeOffset.UtcNow;
        model.IsDeleted = false;
        AddFields(cmd, model);
        cmd.Parameters.AddWithValue("@Created", model.Created);
        cmd.Parameters.Add("@CreatedBy", SqlDbType.NVarChar, 255).Value = (object?)model.CreatedBy ?? DBNull.Value;

        await conn.OpenAsync();
        using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("No post ID returned.");
        model.Id = reader.GetInt64(0);
        model.DisplayOrder = reader.GetInt32(1);
        return model;
    }

    public async Task<IEnumerable<Post>> GetAllAsync()
    {
        var result = new List<Post>();
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = PostSql.All;
        await conn.OpenAsync();
        using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync()) result.Add(ReadPost(reader));
        return result;
    }

    public async Task<Post> GetByIdAsync(long id)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = PostSql.ById;
        cmd.Parameters.AddWithValue("@Id", id);
        await conn.OpenAsync();
        using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadPost(reader) : new Post();
    }

    public async Task<bool> UpdateAsync(Post model)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = PostSql.Update;
        AddFields(cmd, model);
        cmd.Parameters.AddWithValue("@Id", model.Id);
        await conn.OpenAsync();
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> DeleteAsync(long id)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Posts SET IsDeleted = 1 WHERE Id = @Id AND IsDeleted = 0";
        cmd.Parameters.AddWithValue("@Id", id);

        await conn.OpenAsync();
        return await cmd.ExecuteNonQueryAsync() > 0;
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
        var items = new List<Post>();
        int totalCount = 0;

        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();

        cmd.CommandText = PostSql.Page(pageIndex, pageSize, searchField, searchQuery, sortOrder,
            parentIdentifier, category, (key, value) => cmd.Parameters.AddWithValue("@" + key, value));

        await conn.OpenAsync();
        using var reader = await cmd.ExecuteReaderAsync();

        if (await reader.ReadAsync())
        {
            totalCount = reader.GetInt32(0);
        }

        await reader.NextResultAsync();
        while (await reader.ReadAsync())
        {
            items.Add(ReadPost(reader));
        }

        return new ArticleSet<Post, int>(items, totalCount);
    }

    public async Task<bool> MoveUpAsync(long id)
    {
        using var conn = GetConnection();
        await conn.OpenAsync();

        using var cmd1 = conn.CreateCommand();
        cmd1.CommandText = "SELECT Id, DisplayOrder FROM Posts WHERE Id = @Id AND IsDeleted = 0";
        cmd1.Parameters.AddWithValue("@Id", id);

        using var reader1 = await cmd1.ExecuteReaderAsync();
        if (!await reader1.ReadAsync()) return false;

        long currentId = reader1.GetInt64(0);
        int currentOrder = reader1.GetInt32(1);
        await reader1.CloseAsync();

        using var cmd2 = conn.CreateCommand();
        cmd2.CommandText = @"
        SELECT TOP 1 Id, DisplayOrder 
        FROM Posts 
        WHERE DisplayOrder < @CurrentOrder AND IsDeleted = 0 
        ORDER BY DisplayOrder DESC";
        cmd2.Parameters.AddWithValue("@CurrentOrder", currentOrder);

        using var reader2 = await cmd2.ExecuteReaderAsync();
        if (!await reader2.ReadAsync()) return false;

        long upperId = reader2.GetInt64(0);
        int upperOrder = reader2.GetInt32(1);
        await reader2.CloseAsync();

        using var tx = conn.BeginTransaction();
        try
        {
            using var cmdUpdate1 = conn.CreateCommand();
            cmdUpdate1.Transaction = tx;
            cmdUpdate1.CommandText = "UPDATE Posts SET DisplayOrder = @NewOrder WHERE Id = @Id";
            cmdUpdate1.Parameters.AddWithValue("@NewOrder", upperOrder);
            cmdUpdate1.Parameters.AddWithValue("@Id", currentId);
            await cmdUpdate1.ExecuteNonQueryAsync();

            using var cmdUpdate2 = conn.CreateCommand();
            cmdUpdate2.Transaction = tx;
            cmdUpdate2.CommandText = "UPDATE Posts SET DisplayOrder = @NewOrder WHERE Id = @Id";
            cmdUpdate2.Parameters.AddWithValue("@NewOrder", currentOrder);
            cmdUpdate2.Parameters.AddWithValue("@Id", upperId);
            await cmdUpdate2.ExecuteNonQueryAsync();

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
        using var conn = GetConnection();
        await conn.OpenAsync();

        using var cmd1 = conn.CreateCommand();
        cmd1.CommandText = "SELECT Id, DisplayOrder FROM Posts WHERE Id = @Id AND IsDeleted = 0";
        cmd1.Parameters.AddWithValue("@Id", id);

        using var reader1 = await cmd1.ExecuteReaderAsync();
        if (!await reader1.ReadAsync()) return false;

        long currentId = reader1.GetInt64(0);
        int currentOrder = reader1.GetInt32(1);
        await reader1.CloseAsync();

        using var cmd2 = conn.CreateCommand();
        cmd2.CommandText = @"
        SELECT TOP 1 Id, DisplayOrder 
        FROM Posts 
        WHERE DisplayOrder > @CurrentOrder AND IsDeleted = 0 
        ORDER BY DisplayOrder ASC";
        cmd2.Parameters.AddWithValue("@CurrentOrder", currentOrder);

        using var reader2 = await cmd2.ExecuteReaderAsync();
        if (!await reader2.ReadAsync()) return false;

        long lowerId = reader2.GetInt64(0);
        int lowerOrder = reader2.GetInt32(1);
        await reader2.CloseAsync();

        using var tx = conn.BeginTransaction();
        try
        {
            using var cmdUpdate1 = conn.CreateCommand();
            cmdUpdate1.Transaction = tx;
            cmdUpdate1.CommandText = "UPDATE Posts SET DisplayOrder = @NewOrder WHERE Id = @Id";
            cmdUpdate1.Parameters.AddWithValue("@NewOrder", lowerOrder);
            cmdUpdate1.Parameters.AddWithValue("@Id", currentId);
            await cmdUpdate1.ExecuteNonQueryAsync();

            using var cmdUpdate2 = conn.CreateCommand();
            cmdUpdate2.Transaction = tx;
            cmdUpdate2.CommandText = "UPDATE Posts SET DisplayOrder = @NewOrder WHERE Id = @Id";
            cmdUpdate2.Parameters.AddWithValue("@NewOrder", currentOrder);
            cmdUpdate2.Parameters.AddWithValue("@Id", lowerId);
            await cmdUpdate2.ExecuteNonQueryAsync();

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