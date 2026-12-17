using System.Windows;
using System.Windows.Input;

namespace DeskBox.Views;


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
            
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}
