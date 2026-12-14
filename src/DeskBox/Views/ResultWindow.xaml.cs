using System.Windows;

namespace DeskBox.Views;

/// <summary>整理/还原结果窗口（明细可展开）。</summary>
public partial class ResultWindow : Window
{
    public ResultWindow() => InitializeComponent();

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
