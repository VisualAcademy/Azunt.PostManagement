using Azunt.PostManagement;
using Azunt.Web.Components.Pages.Posts.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace Azunt.Web.Components.Pages.Posts.Components;

public partial class ModalForm : ComponentBase
{
    private const long MaxFileSize = 10 * 1024 * 1024;
    private IBrowserFile? selectedFile;
    private bool saving;
    private string? error;
    private Post? original;

    public bool IsShow { get; set; }
    [Parameter] public string UserName { get; set; } = "";
    [Parameter] public RenderFragment EditorFormTitle { get; set; } = null!;
    [Parameter] public Post ModelSender { get; set; } = null!;
    public Post ModelEdit { get; set; } = new();
    [Parameter] public EventCallback CreateCallback { get; set; }
    [Parameter] public EventCallback<bool> EditCallback { get; set; }
    [Parameter] public int ParentId { get; set; }
    [Parameter] public string ParentKey { get; set; } = "";
    [Parameter] public string Category { get; set; } = "";

    [Inject(Key = PostRepositoryKeys.Default)]
    public IPostRepository RepositoryReference { get; set; } = null!;

    [Inject(Key = PostStorageRegistration.Default)]
    private IPostStorageService PostStorage { get; set; } = null!;

    [Inject] private ILogger<ModalForm> Logger { get; set; } = null!;

    public void Show()
    {
        original = null;
        selectedFile = null;
        error = null;
        IsShow = true;
    }

    public void Hide()
    {
        if (!saving) IsShow = false;
    }

    protected override void OnParametersSet()
    {
        if (!IsShow || ModelSender == original) return;
        original = ModelSender;
        var m = ModelSender;
        var creating = m.Id == 0;
        ModelEdit = new Post
        {
            Id = m.Id, Name = m.Name, Title = m.Title, Active = m.Active ?? true,
            Created = m.Created, CreatedBy = creating ? UserName : m.CreatedBy,
            DisplayOrder = m.DisplayOrder, FileName = m.FileName, FileSize = m.FileSize,
            DownCount = m.DownCount, Category = creating ? Category : m.Category,
            ParentId = creating ? ParentId : m.ParentId, ParentKey = creating ? ParentKey : m.ParentKey
        };
    }

    private void HandlePostChange(InputFileChangeEventArgs e)
    {
        selectedFile = e.FileCount == 0 ? null : e.File;
        error = null;
        if (selectedFile == null) return;
        if (selectedFile.Size > MaxFileSize)
        {
            error = "The file must be 10 MB or smaller.";
            return;
        }
        if (string.IsNullOrWhiteSpace(ModelEdit.Name)) ModelEdit.Name = selectedFile.Name;
    }

    private async Task HandleValidSubmit()
    {
        if (saving || selectedFile?.Size > MaxFileSize) return;
        saving = true;
        error = null;
        var creating = ModelEdit.Id == 0;
        var oldName = ModelSender.FileName;
        try
        {
            if (selectedFile != null)
            {
                await using var stream = selectedFile.OpenReadStream(MaxFileSize);
                ModelEdit.FileName = await PostStorage.UploadAsync(stream, selectedFile.Name);
                ModelEdit.FileSize = checked((int)selectedFile.Size);
                selectedFile = null;
            }
            if (creating)
                await RepositoryReference.AddAsync(ModelEdit);
            else if (!await RepositoryReference.UpdateAsync(ModelEdit))
            {
                error = "This post is no longer available. Refresh the list.";
                return;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Unable to save post {Id}.", ModelEdit.Id);
            error = "Save failed. Check the file and storage settings, then try again.";
            return;
        }
        finally { saving = false; }

        IsShow = false;
        if (!creating && !string.IsNullOrEmpty(oldName) && oldName != ModelEdit.FileName)
        {
            try { await PostStorage.DeleteAsync(oldName); }
            catch (Exception ex) { Logger.LogWarning(ex, "Attachment cleanup failed for post {Id}.", ModelEdit.Id); }
        }
        if (creating) await CreateCallback.InvokeAsync();
        else await EditCallback.InvokeAsync(true);
    }
}
