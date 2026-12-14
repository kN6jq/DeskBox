using System.Windows;
using System.Windows.Input;

namespace DeskBox.Views;

/// <summary>单行文本输入对话框（用于重命名等）。</summary>
public partial class InputDialogWindow : Window
{
    public InputDialogWindow() : this("输入", "请输入：", string.Empty)
    {
    }

    public InputDialogWindow(string title, string label, string initialValue)
    {
        InitializeComponent();

        Title = title;
        LabelText.Text = label;
        ValueBox.Text = initialValue;

        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    public string InputText => ValueBox.Text;

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ValueBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            DialogResult = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
        }
    }
}
