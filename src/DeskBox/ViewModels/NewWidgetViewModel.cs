using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace DeskBox.ViewModels;


public sealed partial class NewWidgetViewModel : ObservableObject
{
    public NewWidgetViewModel(string suggestedTitle, string suggestedDirectory)
    {
        _title = suggestedTitle;
        _directory = suggestedDirectory ?? string.Empty;
    }

    public event EventHandler? RequestClose;

    public bool Confirmed { get; private set; }

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _directory;

    [RelayCommand]
    private void Browse()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "选择格子绑定目录",
            Multiselect = false
        };

        if (dialog.ShowDialog() == true)
        {
            Directory = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void Confirm()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            Title = "格子";
        }

        Confirmed = true;
        RequestClose?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Confirmed = false;
        RequestClose?.Invoke(this, EventArgs.Empty);
    }
}
