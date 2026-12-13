using System.Windows;
using System.Windows.Input;
using SmartNotch.Managers;

namespace SmartNotch.Views;

public partial class ClipboardView : System.Windows.Controls.UserControl
{
    private ClipboardManager? _manager;

    public ClipboardView()
    {
        InitializeComponent();
    }

    public void Bind(ClipboardManager manager)
    {
        _manager = manager;
        ClipboardListBox.ItemsSource = _manager.Items;
        _manager.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_manager == null) return;
        bool hasItems = _manager.HasItems;
        EmptyState.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        ItemsContainer.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCopyItemClick(object sender, MouseButtonEventArgs e)
    {
        if (_manager != null && sender is FrameworkElement fe && fe.Tag is ClipboardEntry entry)
        {
            _manager.CopyToClipboard(entry);
        }
    }

    private void OnRemoveItemClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_manager != null && sender is FrameworkElement fe && fe.Tag is ClipboardEntry entry)
        {
            _manager.RemoveItem(entry);
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _manager?.ClearHistory();
    }
}
