using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.ViewModels;


public sealed partial class WidgetFileItemViewModel : ObservableObject
{
    private readonly WidgetPanelViewModel _owner;
    private readonly IShellService _shell;

    public WidgetFileItemViewModel(
        FileEntry entry,
        WidgetPanelViewModel owner,
        IShellService shell,
        IShellIconService icons)
    {
        Entry = entry;
        _owner = owner;
        _shell = shell;
        Icon = icons.GetIcon(entry.FullPath, entry.IsDirectory);
    }

    public FileEntry Entry { get; }

    public string FullPath => Entry.FullPath;

    public string Name => Entry.Name;

    public bool IsDirectory => Entry.IsDirectory;

    public ImageSource? Icon { get; }

    public string MetaText => Entry.IsDirectory ? "文件夹" : Entry.SizeText;

    public string TimeText => Entry.ModifiedText;

    public string ToolTipText => $"{Entry.Name}\n{Entry.FullPath}";

    
    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Open()
    {
        if (IsDirectory) _shell.OpenFolder(FullPath);
        else _shell.OpenPath(FullPath);
    }

    [RelayCommand]
    private void CopyPath() => _shell.CopyToClipboard(FullPath);

    [RelayCommand]
    private void HideFromList() => _owner.HidePath(FullPath);
}
