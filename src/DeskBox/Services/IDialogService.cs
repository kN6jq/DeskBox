using DeskBox.Models;
using DeskBox.ViewModels;

namespace DeskBox.Services;

/// <summary>
/// 对话框抽象：让 ViewModel 不直接依赖具体窗口。
/// </summary>
public interface IDialogService
{
    /// <summary>显示 Dry-Run 预览，用户点「确认整理」返回 true。</summary>
    bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel);

    /// <summary>显示操作结果（可展开明细）。</summary>
    void ShowResult(ResultViewModel viewModel);

    /// <summary>显示设置窗口，保存返回 true。</summary>
    bool? ShowSettings(SettingsViewModel viewModel);

    /// <summary>显示新建小窗窗口，确认返回 true。</summary>
    bool? ShowNewWidget(NewWidgetViewModel viewModel);

    bool Confirm(string title, string message);

    void ShowMessage(string title, string message);

    /// <summary>单行文本输入，取消返回 null。</summary>
    string? PromptText(string title, string label, string initialValue);

    /// <summary>选择一份历史 manifest，取消返回 null。</summary>
    string? PickManifestFile(string historyDirectory);
}
