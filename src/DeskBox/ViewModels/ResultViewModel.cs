using System.Collections.ObjectModel;
using DeskBox.Models;

namespace DeskBox.ViewModels;

/// <summary>结果明细中的一行。</summary>
public sealed class ResultRowViewModel
{
    public string Name { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public string PathText { get; init; } = string.Empty;
}

/// <summary>整理/还原完成后的摘要与明细。</summary>
public sealed class ResultViewModel
{
    public string Title { get; init; } = string.Empty;

    public string Summary { get; init; } = string.Empty;

    public ObservableCollection<ResultRowViewModel> Rows { get; } = new();

    public bool HasRows => Rows.Count > 0;

    public static ResultViewModel FromOrganize(OrganizeResult result)
    {
        var viewModel = new ResultViewModel
        {
            Title = "整理完成",
            Summary = $"成功 {result.Succeeded} 项，跳过 {result.Skipped} 项，失败 {result.Failed} 项"
        };

        foreach (var entry in result.Manifest.Entries)
        {
            viewModel.Rows.Add(new ResultRowViewModel
            {
                Name = Path.GetFileName(entry.Source),
                Status = entry.Status,
                Detail = entry.UsedCopyFallback
                    ? $"跨盘回退：{(string.IsNullOrEmpty(entry.Note) ? "已复制到目标" : entry.Note)}"
                    : entry.Note ?? string.Empty,
                PathText = $"{entry.Source}  →  {entry.Target}"
            });
        }

        if (!string.IsNullOrEmpty(result.ManifestPath))
        {
            viewModel.Rows.Add(new ResultRowViewModel
            {
                Name = "操作清单",
                Status = "已保存",
                Detail = "可用「还原整理」撤销本次操作",
                PathText = result.ManifestPath
            });
        }

        return viewModel;
    }

    public static ResultViewModel FromRestore(RestoreResult result, ManifestRecord manifest)
    {
        var viewModel = new ResultViewModel
        {
            Title = "还原完成",
            Summary = $"已还原 {result.Restored} 项，跳过 {result.Skipped} 项，失败 {result.Failed} 项" +
                      $"\n清单时间：{manifest.Timestamp:yyyy-MM-dd HH:mm:ss}"
        };

        foreach (var entry in result.Entries)
        {
            viewModel.Rows.Add(new ResultRowViewModel
            {
                Name = Path.GetFileName(entry.Source),
                Status = entry.Status,
                Detail = entry.Note ?? string.Empty,
                PathText = $"{entry.Target}  →  {entry.Source}"
            });
        }

        return viewModel;
    }
}
