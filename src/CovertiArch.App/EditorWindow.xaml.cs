using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CovertiArch.App.ViewModels;
using CovertiArch.Core.Services;
using Microsoft.Win32;

namespace CovertiArch.App;

public partial class EditorWindow : Window
{
    private readonly EditorViewModel vm;
    private EditKind mode;
    private readonly List<PagePoint> points = [];
    private readonly Polyline line = new() { Stroke = Brushes.RoyalBlue, StrokeThickness = 4 };
    private readonly Rectangle box = new() { Fill = new SolidColorBrush(Color.FromArgb(72, 35, 100, 240)), Stroke = Brushes.RoyalBlue, StrokeThickness = 3 };

    public EditorWindow(EditorViewModel model, bool crop)
    {
        InitializeComponent();
        DataContext = vm = model;
        vm.Saved += () => DialogResult = true;
        Mode.SelectedIndex = crop ? 0 : 1;
        Loaded += (_, _) => vm.Selected = 0;
        Closing += (_, e) => e.Cancel = !vm.Ready && vm.Result == null;
        Closed += (_, _) => vm.Stop();
    }

    private void ModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Mode.SelectedItem is not ComboBoxItem item) return;
        mode = Enum.Parse<EditKind>((string)item.Tag);
        All.Visibility = mode == EditKind.Crop ? Visibility.Visible : Visibility.Collapsed;
        FindPanel.Visibility = Replace.Visibility = mode == EditKind.Replace ? Visibility.Visible : Visibility.Collapsed;
        TextPanel.Visibility = mode is EditKind.Text or EditKind.Replace ? Visibility.Visible : Visibility.Collapsed;
        SizePanel.Visibility = mode is EditKind.Text or EditKind.Pen ? Visibility.Visible : Visibility.Collapsed;
        SizeValue.Text = mode == EditKind.Pen ? "2" : "16";
        Hint.Text = mode switch
        {
            EditKind.Text => "Type your text, then click the page to place it.",
            EditKind.Picture => "Drag a box, then choose an image. Its proportions will be preserved.",
            EditKind.Highlight => "Drag over the area to highlight in yellow.",
            EditKind.Pen => "Draw on the page with the blue pen.",
            EditKind.Replace => "Case-sensitive, basic Latin text only. Scans, custom fonts and split words may not match. Text does not reflow. Check the preview.",
            _ => "Drag around the area to keep. Cropping hides the margins; it does not redact content."
        };
    }

    private void ReplaceClicked(object sender, RoutedEventArgs e) =>
        vm.Apply(new(EditKind.Replace, [], Value.Text, Find.Text));

    private PagePoint Position(MouseEventArgs e)
    {
        var p = e.GetPosition(Surface);
        return new(Math.Clamp(p.X / Surface.ActualWidth, 0, 1), Math.Clamp(p.Y / Surface.ActualHeight, 0, 1));
    }

    private void Start(object sender, MouseButtonEventArgs e)
    {
        if (vm.Preview == null || mode == EditKind.Replace) return;
        if (!double.TryParse(SizeValue.Text, out var size) || !double.IsFinite(size) || size is < 1 or > 300)
        { vm.Message = "Enter a size from 1 to 300."; return; }
        if (mode == EditKind.Text)
        {
            if (string.IsNullOrWhiteSpace(Value.Text)) { vm.Message = "Type the text first."; return; }
            vm.Apply(new(mode, [Position(e)], Value.Text, Size: size));
            return;
        }
        points.Clear();
        points.Add(Position(e));
        line.Points.Clear();
        line.Points.Add(e.GetPosition(Surface));
        Surface.Children.Clear();
        box.Width = box.Height = 0;
        Surface.Children.Add(mode == EditKind.Pen ? line : box);
        Surface.CaptureMouse();
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (!Surface.IsMouseCaptured) return;
        var p = Position(e);
        if (mode == EditKind.Pen)
        {
            points.Add(p);
            line.Points.Add(e.GetPosition(Surface));
            return;
        }
        Canvas.SetLeft(box, Math.Min(p.X, points[0].X) * Surface.ActualWidth);
        Canvas.SetTop(box, Math.Min(p.Y, points[0].Y) * Surface.ActualHeight);
        box.Width = Math.Abs(p.X - points[0].X) * Surface.ActualWidth;
        box.Height = Math.Abs(p.Y - points[0].Y) * Surface.ActualHeight;
    }

    private void Finish(object sender, MouseButtonEventArgs e)
    {
        if (!Surface.IsMouseCaptured) return;
        Surface.ReleaseMouseCapture();
        Surface.Children.Clear();
        points.Add(Position(e));
        if (mode != EditKind.Pen && (box.Width < 3 || box.Height < 3)) { vm.Message = "Drag a larger rectangle."; return; }
        string path = "";
        if (mode == EditKind.Picture)
        {
            var dialog = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.webp;*.heic" };
            if (dialog.ShowDialog(this) != true) return;
            path = dialog.FileName;
        }
        if (double.TryParse(SizeValue.Text, out var size)) vm.Apply(new(mode, points.ToArray(), path, Size: size));
    }
}
