using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using DeskBox.Services;

namespace DeskBox.ViewModels;

/// <summary>一个时间分桶（今天 / 本周 / 更早）。</summary>
public sealed class BucketGroupViewModel
{
    public BucketGroupViewModel(string header) => Header = header;

    public string Header { get; }

    public int Count => Items.Count;

    public ObservableCollection<WidgetFileItemViewModel> Items { get; } = new();
}

/// <summary>钉在面板底部的常用文件夹。</summary>
public sealed class PinnedFolderViewModel
{
    private readonly WidgetPanelViewModel _owner;

    public PinnedFolderViewModel(string path, WidgetPanelViewModel owner)
    {
        Path = path;
        _owner = owner;
        OpenCommand = new RelayCommand(() => _owner.OpenPinned(Path));
        UnpinCommand = new RelayCommand(() => _owner.Unpin(Path));
    }

    public string Path { get; }

    public string Name
    {
        get
        {
            try
            {
                var name = new DirectoryInfo(Path).Name;
                return string.IsNullOrEmpty(name) ? Path : name;
            }
            catch
            {
                return Path;
            }
        }
    }

    public IRelayCommand OpenCommand { get; }

    public IRelayCommand UnpinCommand { get; }
}

/// <summary>小窗列表中的一个条目，承载打开/定位/隐藏/回收站删除等命令。</summary>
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
        Icon = icons.GetSmallIcon(entry.FullPath, entry.IsDirectory);
    }

    public FileEntry Entry { get; }

    public string FullPath => Entry.FullPath;

    public string Name => Entry.Name;

    public bool IsDirectory => Entry.IsDirectory;

    public ImageSource? Icon { get; }

    public string MetaText => Entry.IsDirectory ? "文件夹" : Entry.SizeText;

    public string TimeText => Entry.ModifiedText;

    public string ToolTipText => FullPath;

    [RelayCommand]
    private void Open()
    {
        if (IsDirectory) _shell.OpenFolder(FullPath);
        else _shell.OpenPath(FullPath);
    }

    [RelayCommand]
    private void Reveal() => _shell.RevealInExplorer(FullPath);

    [RelayCommand]
    private void CopyPath() => _shell.CopyToClipboard(FullPath);

    [RelayCommand]
    private void HideFromList() => _owner.HidePath(FullPath);

    [RelayCommand]
    private void DeleteToRecycleBin() => _owner.DeleteEntry(FullPath, IsDirectory);
}
