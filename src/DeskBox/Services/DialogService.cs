using System.Windows;
using DeskBox.ViewModels;
using DeskBox.Views;
using Microsoft.Win32;

namespace DeskBox.Services;


public sealed class DialogService : IDialogService
{
    public bool? ShowOrganizePreview(OrganizePreviewViewModel viewModel)
    {
        var window = new OrganizePreviewWindow { DataContext = viewModel };
        return ShowDialog(window);
    }

    public void ShowResult(ResultViewModel viewModel)
    {
        var window = new ResultWindow { DataContext = viewModel };
        ShowDialog(window);
    }

    public bool? ShowSettings(SettingsViewModel viewModel)
    {
        var window = new SettingsWindow { DataContext = viewModel };
        viewModel.RequestClose += (_, _) => window.DialogResult = viewModel.Saved;
        return ShowDialog(window);
    }

    public bool? ShowNewWidget(NewWidgetViewModel viewModel)
    {
        var window = new NewWidgetWindow { DataContext = viewModel };
        viewModel.RequestClose += (_, _) => window.DialogResult = viewModel.Confirmed;
        return ShowDialog(window);
    }

    public bool Confirm(string title, string message)
    {
        var owner = GetOwner();
        var result = owner is null
            ? MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)
            : MessageBox.Show(owner, message, title, MessageBoxButton.YesNo, MessageBoxImage.Question);

        return result == MessageBoxResult.Yes;
    }

    public void ShowMessage(string title, string message)
    {
        var owner = GetOwner();
        if (owner is null)
        {
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(owner, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    public string? PromptText(string title, string label, string initialValue)
    {
        var window = new InputDialogWindow(title, label, initialValue ?? string.Empty);
        return ShowDialog(window) == true ? window.InputText : null;
    }

    public string? PickManifestFile(string historyDirectory)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择操作清单",
            Filter = "操作清单 (*.json)|*.json|所有文件 (*.*)|*.*",
            InitialDirectory = Directory.Exists(historyDirectory) ? historyDirectory : null,
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog(GetOwner()) == true ? dialog.FileName : null;
    }

    private static bool? ShowDialog(Window window)
    {
        var owner = GetOwner();
        if (owner is not null) window.Owner = owner;

        window.ShowInTaskbar = owner is null;
        window.WindowStartupLocation = owner is null
            ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;

        return window.ShowDialog();
    }

    private static Window? GetOwner()
    {
        
        
        var main = Application.Current?.MainWindow;
        return main is { IsVisible: true } ? main : null;
    }
}
