using Azunt.Models.Common;
using Azunt.PostManagement;

internal sealed class SampleRepository : IPostRepository
{
    public Task<IEnumerable<Post>> GetAllAsync() =>
        Task.FromResult<IEnumerable<Post>>([new Post { Id = 7, Name = "KeyedSample", Title = "Test title" }]);

    public Task<Post> AddAsync(Post model) => throw new NotSupportedException();
    public Task<Post> GetByIdAsync(long id) => throw new NotSupportedException();
    public Task<bool> UpdateAsync(Post model) => throw new NotSupportedException();
    public Task<bool> DeleteAsync(long id) => throw new NotSupportedException();
    public Task<bool> MoveUpAsync(long id) => throw new NotSupportedException();
    public Task<bool> MoveDownAsync(long id) => throw new NotSupportedException();
    public Task<ArticleSet<Post, int>> GetAllAsync<T>(int pageIndex, int pageSize,
        string searchField, string searchQuery, string sortOrder, T parentIdentifier, string category = "") =>
        throw new NotSupportedException();
}
