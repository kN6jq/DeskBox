using System.Windows;

namespace DeskBox.Views;

/// <summary>Dry-Run 预览窗口：确认后 DialogResult = true。</summary>
public partial class OrganizePreviewWindow : Window
{
    public OrganizePreviewWindow() => InitializeComponent();

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
