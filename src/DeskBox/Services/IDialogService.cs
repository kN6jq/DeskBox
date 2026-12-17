using DeskBox.Models;
using DeskBox.ViewModels;

namespace DeskBox.Services;




public interface IDialogService
{
    
    bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel);

    
    void ShowResult(ResultViewModel viewModel);

    
    bool? ShowSettings(SettingsViewModel viewModel);

    
    bool? ShowNewWidget(NewWidgetViewModel viewModel);

    bool Confirm(string title, string message);

    void ShowMessage(string title, string message);

    
    string? PromptText(string title, string label, string initialValue);

    
    string? PickManifestFile(string historyDirectory);
}
