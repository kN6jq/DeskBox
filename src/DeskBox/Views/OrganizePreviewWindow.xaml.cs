using System.Windows;

namespace DeskBox.Views;


public partial class OrganizePreviewWindow : Window
{
    public OrganizePreviewWindow() => InitializeComponent();

    private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
