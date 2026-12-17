using System.Windows;

namespace DeskBox.Views;


public partial class ResultWindow : Window
{
    public ResultWindow() => InitializeComponent();

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Retry_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ViewModels.ResultViewModel viewModel)
        {
            viewModel.RetryRequested = true;
        }

        DialogResult = true;
    }
}
