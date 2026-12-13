using System.Diagnostics;
using System.Windows;
using SmartNotch.Managers;
using DataFormats = System.Windows.DataFormats;
using DataObject = System.Windows.DataObject;
using DragDrop = System.Windows.DragDrop;
using DragDropEffects = System.Windows.DragDropEffects;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace SmartNotch.Views;

public partial class ShelfView : System.Windows.Controls.UserControl
{
    private ShelfManager? _manager;

    public ShelfView()
    {
        InitializeComponent();
    }

    public void Bind(ShelfManager manager)
    {
        _manager = manager;
        ShelfListBox.ItemsSource = _manager.Items;
        _manager.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    private void Refresh()
    {
        if (_manager == null) return;
        bool hasItems = _manager.HasItems;
        EmptyDropZone.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        ItemsContainer.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnItemMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        if (sender is FrameworkElement fe && fe.Tag is ShelfItem item)
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { item.StoredPath });
            DragDrop.DoDragDrop(fe, data, DragDropEffects.Copy);
        }
    }

    private void OnRevealClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is ShelfItem item)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{item.StoredPath}\"")
                {
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (_manager != null && sender is FrameworkElement fe && fe.Tag is ShelfItem item)
        {
            _manager.RemoveItem(item);
        }
    }

    private void OnClearAllClick(object sender, RoutedEventArgs e)
    {
        _manager?.ClearAll();
    }
}
