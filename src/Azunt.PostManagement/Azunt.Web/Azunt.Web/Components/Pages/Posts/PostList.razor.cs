using Azunt.PostManagement;
using Azunt.Web.Components.Pages.Posts.Components;
using Azunt.Web.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Azunt.Web.Components.Pages.Posts.Services;
using Microsoft.JSInterop;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PostModel = Azunt.PostManagement.Post;

namespace Azunt.Web.Pages.Posts;

public partial class PostList : ComponentBase
{
    public bool SimpleMode { get; set; } = true;
    private int timeZoneOffsetMinutes;

    #region Parameters
    [Parameter] public int ParentId { get; set; } = 0;
    [Parameter] public string ParentKey { get; set; } = "";
    [Parameter] public string UserId { get; set; } = "";
    [Parameter] public string UserName { get; set; } = "";
    [Parameter] public string Category { get; set; } = "";
    #endregion

    #region Injectors
    [Inject] public NavigationManager NavigationManagerInjector { get; set; } = null!;
    [Inject] public IJSRuntime JSRuntimeInjector { get; set; } = null!;
    [Inject(Key = PostRepositoryKeys.Default)] public IPostRepository RepositoryReference { get; set; } = null!;
    [Inject] public UserManager<ApplicationUser> UserManagerRef { get; set; } = null!;
    [CascadingParameter] private Task<AuthenticationState>? AuthenticationStateTask { get; set; }
    [Inject] private ILogger<PostList> Logger { get; set; } = null!;
    [Inject(Key = PostStorageRegistration.Default)] private IPostStorageService PostStorage { get; set; } = null!;
    #endregion

    #region Properties
    public string EditorFormTitle { get; set; } = "CREATE";
    public ModalForm EditorFormReference { get; set; } = null!;
    private PostModel? pendingDelete;
    private bool isDeleting;
    private bool focusDeleteCancel;
    private ElementReference cancelDeleteButton;
    private string? deleteError;
    private string? deleteNotice;
    private int comboRevision;
    protected List<PostModel> models = new();
    protected PostModel model = new();
    public bool IsInlineDialogShow { get; set; } = false;
    private string searchQuery = "";
    private string sortOrder = "";
    protected DulPager.DulPagerBase pager = new()
    {
        PageNumber = 1,
        PageIndex = 0,
        PageSize = 10,
        PagerButtonCount = 5
    };
    #endregion

    #region Lifecycle
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (focusDeleteCancel && pendingDelete != null)
        {
            focusDeleteCancel = false;
            try { await cancelDeleteButton.FocusAsync(); }
            catch (JSDisconnectedException) { }
            catch (JSException ex) { Logger.LogDebug(ex, "Could not focus the cancel button."); }
        }

        if (firstRender)
        {
            try
            {
                timeZoneOffsetMinutes = await JSRuntimeInjector.InvokeAsync<int>("Azunt.TimeZone.getLocalOffsetMinutes");
                StateHasChanged();
            }
            catch (JSDisconnectedException) { }
            catch (JSException ex) { Logger.LogWarning(ex, "Displaying post times in UTC."); }
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (string.IsNullOrEmpty(UserId) || string.IsNullOrEmpty(UserName))
            await GetUserIdAndUserName();

        var filter = (ParentId, ParentKey, Category);
        if (lastFilter != filter)
        {
            if (!isDeleting) CancelDelete();
            deleteNotice = null;
            lastFilter = filter;
            pager.PageIndex = 0;
            pager.PageNumber = 1;
            await DisplayData();
        }
    }
    #endregion

    private (int ParentId, string ParentKey, string Category)? lastFilter;
    private long loadId;

    #region Data Load
    private async Task DisplayData()
    {
        var requestId = ++loadId;
        var articleSet = !string.IsNullOrWhiteSpace(ParentKey)
            ? await RepositoryReference.GetAllAsync<string>(pager.PageIndex, pager.PageSize, "", searchQuery, sortOrder, ParentKey, Category)
            : await RepositoryReference.GetAllAsync<int>(pager.PageIndex, pager.PageSize, "", searchQuery, sortOrder, ParentId, Category);

        if (requestId != loadId) return;
        // A delete can remove the only row on the last page.
        var lastPage = Math.Max(0, (articleSet.TotalCount - 1) / pager.PageSize);
        if (pager.PageIndex > lastPage)
        {
            await PageIndexChanged(lastPage);
            return;
        }
        pager.RecordCount = articleSet.TotalCount;
        models = articleSet.Items.ToList();
        StateHasChanged();
    }

    protected async Task PageIndexChanged(int pageIndex)
    {
        pager.PageIndex = pageIndex;
        pager.PageNumber = pageIndex + 1;
        await DisplayData();
    }
    #endregion

    #region CRUD Events
    protected void ShowEditorForm()
    {
        EditorFormTitle = "CREATE";
        model = new PostModel();
        EditorFormReference.Show();
    }

    protected void EditBy(PostModel m)
    {
        EditorFormTitle = "EDIT";
        model = m;
        EditorFormReference.Show();
    }

    protected void DeleteBy(PostModel m)
    {
        if (isDeleting || pendingDelete != null) return;
        pendingDelete = m;
        deleteError = null;
        deleteNotice = null;
        focusDeleteCancel = true;
    }

    private void CancelDelete()
    {
        if (isDeleting) return;
        pendingDelete = null;
        focusDeleteCancel = false;
        deleteError = null;
    }

    private void HandleDeleteKey(Microsoft.AspNetCore.Components.Web.KeyboardEventArgs args)
    {
        if (args.Key == "Escape") CancelDelete();
    }

    protected async Task CreateOrEdit()
    {
        EditorFormReference.Hide();
        comboRevision++;
        model = new PostModel();
        await DisplayData();
    }

    private async Task DeleteClick()
    {
        if (isDeleting || pendingDelete is not { } item) return;

        isDeleting = true;
        deleteError = null;
        try
        {
            bool deleted;
            try
            {
                deleted = await RepositoryReference.DeleteAsync(item.Id);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Could not delete post {Id}.", item.Id);
                deleteError = "Could not delete the post. Please try again.";
                return;
            }

            if (!deleted)
            {
                deleteNotice = "This post was already deleted or is no longer available.";
            }
            else if (!string.IsNullOrEmpty(item.FileName))
            {
                try { await PostStorage.DeleteAsync(item.FileName); }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Attachment cleanup failed for post {Id}.", item.Id);
                    deleteNotice = "Post deleted. The attachment could not be removed. Check the storage settings.";
                }
            }

            pendingDelete = null;
            models.RemoveAll(m => m.Id == item.Id);
            try
            {
                await DisplayData();
                comboRevision++;
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Could not refresh posts after deleting {Id}.", item.Id);
                deleteNotice = $"{deleteNotice} Could not reload the list. Refresh this page.".TrimStart();
            }
        }
        finally
        {
            isDeleting = false;
        }
    }
    #endregion

    #region Toggle Active
    protected void ToggleBy(PostModel m)
    {
        model = m;
        IsInlineDialogShow = true;
    }

    protected void ToggleClose()
    {
        IsInlineDialogShow = false;
        model = new PostModel();
    }

    protected async Task ToggleClick()
    {
        model.Active = !(model.Active ?? false);
        await RepositoryReference.UpdateAsync(model);

        IsInlineDialogShow = false;
        model = new PostModel();
        await DisplayData();
    }
    #endregion

    #region Search & Sort
    protected async Task Search(string query)
    {
        pager.PageIndex = 0;
        pager.PageNumber = 1;
        searchQuery = query;
        await DisplayData();
    }

    protected async Task SortByName()
    {
        sortOrder = sortOrder switch
        {
            "" => "Name",
            "Name" => "NameDesc",
            _ => ""
        };

        await DisplayData();
    }

    protected async Task SortBy(string column)
    {
        // 이미 다른 컬럼 정렬 중이면 초기화
        if (!sortOrder.StartsWith(column))
        {
            sortOrder = "";
        }

        // 토글 방식으로 정렬 상태 전환
        if (sortOrder == "")
        {
            sortOrder = column;
        }
        else if (sortOrder == column)
        {
            sortOrder = $"{column}Desc";
        }
        else
        {
            sortOrder = "";
        }

        await DisplayData();
    }
    #endregion

    #region User Info
    private async Task GetUserIdAndUserName()
    {
        var user = AuthenticationStateTask is null ? null : (await AuthenticationStateTask).User;

        if (user?.Identity?.IsAuthenticated == true)
        {
            var currentUser = await UserManagerRef.GetUserAsync(user);
            UserId = currentUser?.Id ?? "";
            UserName = user.Identity?.Name ?? "Anonymous";
        }
        else
        {
            UserId = "";
            UserName = "Anonymous";
        }
    }
    #endregion

    private async Task MoveUp(long id)
    {
        await RepositoryReference.MoveUpAsync(id);
        await DisplayData();
    }

    private async Task MoveDown(long id)
    {
        await RepositoryReference.MoveDownAsync(id);
        await DisplayData();
    }
}
