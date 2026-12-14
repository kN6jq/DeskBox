using System.Collections.ObjectModel;
using DeskBox.Models;

namespace DeskBox.ViewModels;

/// <summary>Dry-Run 预览：确认前不改动任何文件。</summary>
public sealed class OrganizePreviewViewModel
{
    public OrganizePreviewViewModel(OrganizePlan plan)
    {
        Items = new ObservableCollection<OrganizeItem>(plan.Items);
        FolderTarget = plan.Targets.FolderDirectory;
        FileTarget = plan.Targets.FileDirectory;
        Summary = $"将移动 {Items.Count} 个项目，共 {DesktopEntry.FormatSize(plan.TotalSize)}";
        SkipSummary = BuildSkipSummary(plan.Skipped);
        HasItems = Items.Count > 0;
    }

    public ObservableCollection<OrganizeItem> Items { get; }

    /// <summary>文件夹窗格目录。</summary>
    public string FolderTarget { get; }

    /// <summary>文件窗格目录。</summary>
    public string FileTarget { get; }

    public string Summary { get; }

    public string SkipSummary { get; }

    public bool HasItems { get; }

    private static string BuildSkipSummary(IReadOnlyList<DesktopEntry> skipped)
    {
        if (skipped.Count == 0) return "无跳过项";

        var groups = skipped
            .GroupBy(s => s.SkipReason ?? "其他")
            .Select(g => $"{g.Key} {g.Count()} 项")
            .ToList();

        return $"跳过 {skipped.Count} 项：{string.Join("、", groups)}";
    }
}
