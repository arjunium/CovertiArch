using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using System.IO;
using System.Windows.Media.Imaging;

namespace CovertiArch.App.ViewModels;

public partial class EditorViewModel : ObservableObject
{
    private readonly PdfEditor editor;
    private readonly string destination;
    private readonly CancellationToken token;
    private readonly Stack<(PagePlan[] Pages, int Selected)> history = new();
    private CancellationTokenSource? render;
    [ObservableProperty] private PagePlan[] pages;
    [ObservableProperty] private int selected = -1;
    [ObservableProperty] private BitmapSource? preview;
    [ObservableProperty] private string message = "";
    [ObservableProperty] private bool ready = true;
    [ObservableProperty] private bool allPages;
    public ProcessResult? Result { get; private set; }
    public event Action? Saved;

    public EditorViewModel(PdfEditor editor, string destination, CancellationToken token)
    {
        this.editor = editor;
        this.destination = destination;
        this.token = token;
        pages = Enumerable.Range(0, editor.Count).Select(i => new PagePlan(i, [])).ToArray();
    }

    partial void OnSelectedChanged(int value)
    {
        if (value >= 0 && value < Pages.Length) _ = ShowAsync(Pages[value]);
    }

    private async Task ShowAsync(PagePlan plan)
    {
        render?.Cancel();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        render = cancel;
        Message = "Rendering preview…";
        Preview = null;
        try
        {
            var png = await Task.Run(() => editor.PreviewAsync(plan, cancel.Token));
            cancel.Token.ThrowIfCancellationRequested();
            using var stream = new MemoryStream(png);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            Preview = image;
            Message = $"Page {Selected + 1} of {Pages.Length}   ·   {Path.GetFileName(destination)}";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!cancel.IsCancellationRequested) Message = ex.Message + " Undo the last change or select another page."; }
        finally { if (render == cancel) render = null; }
    }

    public void Stop() => render?.Cancel();

    private void Update(PagePlan[] next, int index, bool remember = true)
    {
        if (remember) history.Push((Pages, Selected));
        Selected = -1;
        Pages = next;
        Selected = index;
    }

    public void Apply(PageEdit edit)
    {
        if (Selected < 0 || Preview == null) return;
        Update(Pages.Select((p, i) => i == Selected || (AllPages && edit.Kind == EditKind.Crop)
            ? p with { Edits = [.. p.Edits, edit] } : p).ToArray(), Selected);
    }

    [RelayCommand]
    private void Manage(string action)
    {
        if (!Ready) return;
        if (action == "undo")
        {
            if (history.TryPop(out var old)) Update(old.Pages, old.Selected, false);
            return;
        }
        int i = Selected;
        if (i < 0) return;
        var next = Pages.ToList();
        switch (action)
        {
            case "up" when i > 0: (next[i-1], next[i]) = (next[i], next[i-1]); i--; break;
            case "down" when i+1 < next.Count: (next[i+1], next[i]) = (next[i], next[i+1]); i++; break;
            case "delete" when next.Count > 1: next.RemoveAt(i); i = Math.Min(i, next.Count - 1); break;
            case "duplicate": next.Insert(i+1, next[i]); i++; break;
            case "rotate": Apply(new(EditKind.Rotate, [])); return;
            default: return;
        }
        Update(next.ToArray(), i);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (Preview == null) { Message = "Wait for the preview or undo the last change."; return; }
        Ready = false;
        Message = "Saving a new PDF…";
        try
        {
            Result = await Task.Run(() => editor.Save(Pages, destination, token));
            Saved?.Invoke();
        }
        catch (Exception ex) { Message = ex.Message; }
        finally { Ready = true; }
    }
}
