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

    public string KindText => Entry.KindText;

    public string SearchText => $"{Entry.Name}\n{Entry.FullPath}\n{Entry.KindText}";

    public bool IsBucketHeader => Entry.Bucket.Length > 0 && string.IsNullOrEmpty(Entry.FullPath);

    public string BucketText => Entry.Bucket;

    public string BucketGlyph => _owner.IsBucketCollapsed(Entry.Bucket) ? "▸" : "▾";

    public string BucketToolTip => _owner.IsBucketCollapsed(Entry.Bucket) ? "展开分组" : "折叠分组";

    public string ToolTipText => IsBucketHeader
        ? BucketText
        : $"{Entry.Name}\n{Entry.FullPath}\n{KindText} · {Entry.SizeText}\n修改时间：{Entry.Modified:yyyy-MM-dd HH:mm:ss}";

    public void NotifyBucketStateChanged()
    {
        OnPropertyChanged(nameof(BucketGlyph));
        OnPropertyChanged(nameof(BucketToolTip));
    }

    
    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Open()
    {
        if (IsBucketHeader) return;
        if (IsDirectory) _shell.OpenFolder(FullPath);
        else _shell.OpenPath(FullPath);
    }

    [RelayCommand]
    private void CopyPath()
    {
        if (!IsBucketHeader) _shell.CopyToClipboard(FullPath);
    }

    [RelayCommand]
    private void HideFromList()
    {
        if (!IsBucketHeader) _owner.HidePath(FullPath);
    }
}
