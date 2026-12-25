using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CovertiArch.App.ViewModels;

namespace CovertiArch.App;

public partial class MainWindow : Window
{
    private FileItemViewModel? _draggedItem;
    private Point _dragStart;

    public MainWindow()
    {
        InitializeComponent();
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void PickFiles(object sender, MouseButtonEventArgs e)
    {
        if (!Vm.IsBusy) Vm.AddFilesCommand.Execute(null);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            Vm.AddPaths(paths);
            e.Handled = true;
        }
    }

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (FilesGrid.SelectedItem is FileItemViewModel item)
        {
            Vm.RemoveSelectedCommand.Execute(item);
        }
    }

    private void FilesGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _draggedItem = GetRowItem(e.OriginalSource as DependencyObject);
        _dragStart = e.GetPosition(null);
    }

    private void FilesGrid_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggedItem == null || e.LeftButton != MouseButtonState.Pressed) return;

        Vector delta = _dragStart - e.GetPosition(null);
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4) return;

        var item = _draggedItem;
        _draggedItem = null;
        DragDrop.DoDragDrop(FilesGrid, item, DragDropEffects.Move);
    }

    private void FilesGrid_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(FileItemViewModel)))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
        // File drops are handled by Window_Drop via bubbling.
    }

    private void FilesGrid_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(typeof(FileItemViewModel)))
        {
            var dragged = e.Data.GetData(typeof(FileItemViewModel)) as FileItemViewModel;
            var target = GetRowItem(e.OriginalSource as DependencyObject) ?? FilesGrid.SelectedItem as FileItemViewModel;
            if (dragged != null && target != null)
                Vm.MoveItem(dragged, target);
            e.Handled = true;
        }
        else if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var paths = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            Vm.AddPaths(paths);
            e.Handled = true;
        }
    }

    private FileItemViewModel? GetRowItem(DependencyObject? source)
    {
        while (source != null && source is not DataGridRow)
            source = VisualTreeHelper.GetParent(source);

        return (source as DataGridRow)?.Item as FileItemViewModel;
    }
}
