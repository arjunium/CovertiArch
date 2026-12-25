using System.Windows;
using CovertiArch.App.ViewModels;

namespace CovertiArch.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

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
        }
    }

    private void RemoveSelected_Click(object sender, RoutedEventArgs e)
    {
        if (FilesGrid.SelectedItem is FileItemViewModel item)
        {
            Vm.RemoveSelectedCommand.Execute(item);
        }
    }
}
