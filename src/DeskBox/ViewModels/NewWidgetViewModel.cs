using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeskBox.Models;
using Microsoft.Win32;

namespace DeskBox.ViewModels;


public sealed class WidgetKindOption
{
    public WidgetKind Kind { get; init; }

    public string Label { get; init; } = string.Empty;

    public string Hint { get; init; } = string.Empty;

    public override string ToString() => Label;
}


public sealed partial class NewWidgetViewModel : ObservableObject
{
    private bool _changingKind;

    public NewWidgetViewModel(string suggestedTitle, string suggestedDirectory)
    {
        _title = suggestedTitle;
        _directory = suggestedDirectory ?? string.Empty;
        _kind = WidgetKind.Category;
        _selectedKind = KindOptions[0];
    }

    public event EventHandler? RequestClose;

    public bool Confirmed { get; private set; }

    public ObservableCollection<WidgetKindOption> KindOptions { get; } = new()
    {
        new WidgetKindOption { Kind = WidgetKind.Category, Label = "分类格子", Hint = "绑定一个分类目录，移动/复制/删除均可" },
        new WidgetKindOption { Kind = WidgetKind.Files, Label = "我的文件", Hint = "展示收纳根目录中的文件，按时间分桶" },
        new WidgetKindOption { Kind = WidgetKind.Folders, Label = "我的文件夹", Hint = "展示收纳根目录中的一级文件夹" },
        new WidgetKindOption { Kind = WidgetKind.FolderMap, Label = "文件夹映射", Hint = "只读映射任意目录，不移动不删除" }
    };

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _directory;

    [ObservableProperty]
    private WidgetKind _kind;

    [ObservableProperty]
    private WidgetKindOption _selectedKind;

    public string DirectoryLabel => Kind == WidgetKind.FolderMap ? "映射目录" : "目录（不存在会自动创建）";

    public bool IsDirectoryEditable => Kind != WidgetKind.Files && Kind != WidgetKind.Folders;

    public string KindHint => SelectedKind?.Hint ?? string.Empty;

    partial void OnSelectedKindChanged(WidgetKindOption value)
    {
        if (value is null || _changingKind) return;
        Kind = value.Kind;
    }

    partial void OnKindChanged(WidgetKind value)
    {
        _changingKind = true;
        try
        {
            SelectedKind = KindOptions.FirstOrDefault(o => o.Kind == value) ?? KindOptions[0];
        }
        finally
        {
            _changingKind = false;
        }

        OnPropertyChanged(nameof(DirectoryLabel));
        OnPropertyChanged(nameof(IsDirectoryEditable));
        OnPropertyChanged(nameof(KindHint));

        if (Kind == WidgetKind.Files || Kind == WidgetKind.Folders)
        {
            Directory = string.Empty;
        }
    }

    [RelayCommand]
    private void Browse()
    {
        if (!IsDirectoryEditable) return;

        var dialog = new OpenFolderDialog
        {
            Title = Kind == WidgetKind.FolderMap ? "选择映射目录" : "选择格子绑定目录",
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
            Title = Kind switch
            {
                WidgetKind.Files => "我的文件",
                WidgetKind.Folders => "我的文件夹",
                WidgetKind.FolderMap => "文件夹映射",
                _ => "格子"
            };
        }

        if (Kind == WidgetKind.FolderMap && string.IsNullOrWhiteSpace(Directory))
        {
            return;
        }

        if (Kind == WidgetKind.FolderMap && !System.IO.Directory.Exists(Directory))
        {
            return;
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
