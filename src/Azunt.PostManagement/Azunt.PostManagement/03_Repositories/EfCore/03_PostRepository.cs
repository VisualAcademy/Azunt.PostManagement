using Azunt.Models.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Azunt.PostManagement;

/// <summary>
/// Post 테이블에 대한 Entity Framework Core 기반 리포지토리 구현체입니다.
/// </summary>
public class PostRepository : IPostRepository
{
    private readonly PostDbContextFactory _factory;
    private readonly ILogger<PostRepository> _logger;
    private readonly string? _connectionString;

    public PostRepository(
        PostDbContextFactory factory,
        ILoggerFactory loggerFactory)
    {
        _factory = factory;
        _logger = loggerFactory.CreateLogger<PostRepository>();
    }

    public PostRepository(
        PostDbContextFactory factory,
        ILoggerFactory loggerFactory,
        string connectionString)
    {
        _factory = factory;
        _logger = loggerFactory.CreateLogger<PostRepository>();
        _connectionString = connectionString;
    }

    private PostDbContext CreateContext() =>
        string.IsNullOrWhiteSpace(_connectionString)
            ? _factory.CreateDbContext()
            : _factory.CreateDbContext(_connectionString);

    public async Task<Post> AddAsyncDefault(Post model)
    {
        await using var context = CreateContext();
        model.Created = DateTimeOffset.UtcNow;
        model.Active ??= true;
        model.IsDeleted = false;
        context.Posts.Add(model);
        await context.SaveChangesAsync();
        return model;
    }

    public async Task<Post> AddAsync(Post model)
    {
        await using var context = CreateContext();
        model.Created = DateTimeOffset.UtcNow;
        model.Active ??= true;
        model.IsDeleted = false;

        // 현재 가장 높은 DisplayOrder 값 조회
        var maxDisplayOrder = await context.Posts
            .Where(m => !m.IsDeleted)
            .MaxAsync(m => (int?)m.DisplayOrder) ?? 0;

        model.DisplayOrder = maxDisplayOrder + 1;

        context.Posts.Add(model);
        await context.SaveChangesAsync();
        return model;
    }

    public async Task<IEnumerable<Post>> GetAllAsync()
    {
        await using var context = CreateContext();
        return await context.Posts
            .Where(m => !m.IsDeleted)
            .OrderBy(m => m.DisplayOrder).ThenBy(m => m.Id)
            .ToListAsync();
    }

    public async Task<Post> GetByIdAsync(long id)
    {
        await using var context = CreateContext();
        return await context.Posts
            .Where(m => m.Id == id && !m.IsDeleted)
            .SingleOrDefaultAsync()
            ?? new Post();
    }

    public async Task<bool> UpdateAsync(Post model)
    {
        await using var context = CreateContext();
        // Preserve the creator, ordering and soft-delete state when saving an edited form.
        model.Active ??= true;
        return await context.Posts.Where(p => p.Id == model.Id && !p.IsDeleted)
            .ExecuteUpdateAsync(set => set
                .SetProperty(p => p.Active, model.Active)
                .SetProperty(p => p.Name, model.Name)
                .SetProperty(p => p.Title, model.Title)
                .SetProperty(p => p.Category, model.Category)
                .SetProperty(p => p.FileName, model.FileName)
                .SetProperty(p => p.FileSize, model.FileSize)
                .SetProperty(p => p.DownCount, model.DownCount)
                .SetProperty(p => p.ParentId, model.ParentId)
                .SetProperty(p => p.ParentKey, model.ParentKey)) > 0;
    }

    public async Task<bool> DeleteAsync(long id)
    {
        await using var context = CreateContext();
        return await context.Posts.Where(p => p.Id == id && !p.IsDeleted)
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.IsDeleted, true)) > 0;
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
        await using var context = CreateContext();
        var query = context.Posts
            .Where(m => !m.IsDeleted)
            .AsQueryable();

        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        if (parentIdentifier is string key && !string.IsNullOrWhiteSpace(key))
        {
            query = query.Where(m => m.ParentKey == key);
        }
        else if (parentIdentifier is int or long && Convert.ToInt64(parentIdentifier) > 0)
        {
            var id = Convert.ToInt64(parentIdentifier);
            query = query.Where(m => m.ParentId == id);
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(m => m.Category == category);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = searchField == "Title"
                ? query.Where(m => m.Title != null && m.Title.Contains(searchQuery))
                : query.Where(m => m.Name != null && m.Name.Contains(searchQuery));
        }

        var ordered = sortOrder switch
        {
            "Name" => query.OrderBy(m => m.Name),
            "NameDesc" => query.OrderByDescending(m => m.Name),
            "DisplayOrderDesc" => query.OrderByDescending(m => m.DisplayOrder),
            _ => query.OrderBy(m => m.DisplayOrder)
        };

        var totalCount = await query.CountAsync();
        var items = await ordered.ThenBy(m => m.Id)
            .Skip(checked(pageIndex * pageSize))
            .Take(pageSize)
            .ToListAsync();

        return new ArticleSet<Post, int>(items, totalCount);
    }

    public async Task<bool> MoveUpAsync(long id)
    {
        await using var context = CreateContext();
        var current = await context.Posts.AsTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (current == null) return false;

        var upper = await context.Posts.AsTracking()
            .Where(x => x.DisplayOrder < current.DisplayOrder && !x.IsDeleted)
            .OrderByDescending(x => x.DisplayOrder)
            .FirstOrDefaultAsync();

        if (upper == null) return false;

        // Swap
        int temp = current.DisplayOrder;
        current.DisplayOrder = upper.DisplayOrder;
        upper.DisplayOrder = temp;

        await context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> MoveDownAsync(long id)
    {
        await using var context = CreateContext();
        var current = await context.Posts.AsTracking().FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
        if (current == null) return false;

        var lower = await context.Posts.AsTracking()
            .Where(x => x.DisplayOrder > current.DisplayOrder && !x.IsDeleted)
            .OrderBy(x => x.DisplayOrder)
            .FirstOrDefaultAsync();

        if (lower == null) return false;

        // Swap
        int temp = current.DisplayOrder;
        current.DisplayOrder = lower.DisplayOrder;
        lower.DisplayOrder = temp;

        await context.SaveChangesAsync();
        return true;
    }
}
