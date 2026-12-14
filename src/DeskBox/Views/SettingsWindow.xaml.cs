using System.Windows;
using System.Windows.Input;

namespace DeskBox.Views;

/// <summary>设置窗口。</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow() => InitializeComponent();

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 鼠标已释放，忽略
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
