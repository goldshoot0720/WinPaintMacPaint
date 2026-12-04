using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MiniPaint.Drawing;
using MiniPaint.UI;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow : Window
{
    private const double DefaultZoom = 0.5;
    private PaintDocument document = PaintDocument.Blank();
    private readonly PaintSurface paper;
    private IStorageFile? currentFile;
    private bool busy, closingApproved, fitMode;
    private static readonly FilePickerFileType ProjectType = new("小畫家專案") { Patterns = ["*.wpaint"] };
    private ImageFormat? savedFormat;

    private string FileName => currentFile?.Name ?? "未命名";

    public MainWindow()
    {
        InitializeComponent();
        paper = new PaintSurface(document) { HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center };
        PaperLayer.Children.Insert(0, paper);
        BuildRibbon();
        BuildMenus();
        BuildCanvasMenu();
        BuildTextBar();
        MenuBar.PointerEntered += (_, _) => { if (autoHide) RibbonBorder.IsVisible = true; };
        WorkArea.PointerEntered += (_, _) => { if (autoHide) RibbonBorder.IsVisible = false; };
        BuildRail();
        BuildStatus();
        SetZoom(DefaultZoom);
        paper.PositionChanged += (x, y) => coords.Text = $"{x}, {y} 像素";
        paper.PointerExited += (_, _) => coords.Text = "";
        paper.SelectionChanged += RefreshSelection;
        paper.CanvasSizeChanged += (w, h) => dimensions.Text = $"{w} × {h} 像素";
        paper.ZoomStep += StepZoom;
        paper.Picked += (color, secondary) =>
        {
            SetColor(color, secondary);
            ChooseTool(Tool.Brush);
        };
        paper.TextRequested += StartText;
        paper.Message += message => Notice.Text = message;
        document.Changed += Refresh;
        WorkArea.SizeChanged += (_, _) =>
        {
            Rail.Height = Math.Clamp(WorkArea.Bounds.Height - 58, 60, 736);
            if (fitMode) Fit();
        };
        AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
        Viewport.AddHandler(PointerWheelChangedEvent, (_, e) =>
        {
            if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0) return;
            StepZoom(e.Delta.Y > 0 ? 1 : -1);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Closing += OnClosing;
        Closed += (_, _) => { paper.Dispose(); document.Dispose(); currentFile?.Dispose(); };
        Refresh();
        Opened += (_, _) => paper.Focus();
    }

    private void Refresh()
    {
        Title = $"{(document.Dirty ? "* " : "")}{FileName} - 小畫家";
        dimensions.Text = $"{document.Width} × {document.Height} 像素";
        undoButton.IsEnabled = document.CanUndo;
        redoButton.IsEnabled = document.CanRedo;
        RefreshSelection();
        if (LayerPanel.IsVisible) RefreshLayers();
        RefreshThumbnail();
    }

    private void RefreshSelection()
    {
        var rect = paper.Selection;
        selectionSize.Text = paper.EditBounds is { } r ? $"{r.Width:0} × {r.Height:0} 像素" : "";
        cropButton.IsEnabled = invertItem.IsEnabled = rect.HasValue;
        deleteItem.IsEnabled = rect.HasValue || paper.HasShape;
    }

    private void ChooseTool(Tool tool)
    {
        EndText(true);
        TextBar.IsVisible = tool == Tool.Text;
        paper.Cancel();
        if (tool != Tool.Select) paper.ClearSelection();
        else paper.FinishShape();
        paper.Tool = tool;
        foreach (var (id, button) in toolButtons)
            button.Classes.Set("selected", id == tool);
        Notice.Text = "";
    }

    private void Undo(bool redo = false)
    {
        EndText(true);
        paper.Cancel();
        paper.ClearSelection();
        if (redo) document.Redo(); else document.Undo();
    }

    private void Run(Func<Task> work, bool commitText = true)
    {
        if (!busy) _ = Guard(work, commitText);
    }

    private async Task Guard(Func<Task> work, bool commitText)
    {
        busy = true;
        paper.Cancel();
        try { if (commitText) EndText(true); await work(); }
        catch (Exception ex) { await Dialogs.Error(this, "操作未完成", ex.Message); }
        finally { busy = false; }
    }

    private async Task<bool> CanLeave()
    {
        if (!document.Dirty) return true;
        var answer = await Dialogs.Unsaved(this, FileName);
        return answer == "discard" || answer == "save" && await Save(false);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        EndText(true);
        if (closingApproved || (!busy && !document.Dirty)) return;
        e.Cancel = true;
        Run(async () =>
        {
            if (!await CanLeave()) return;
            closingApproved = true;
            Dispatcher.UIThread.Post(Close);
        });
    }

    private void Replace(PaintDocument next, IStorageFile? file)
    {
        document.Changed -= Refresh;
        var previous = document;
        document = next;
        if (file != null) Remember(file);
        currentFile?.Dispose();
        currentFile = file;
        savedFormat = ImageFormat.Find(Path.GetExtension(file?.Name ?? ""));
        paper.SetDocument(next);
        next.Changed += Refresh;
        previous.Dispose();
        SetZoom(DefaultZoom);
        Notice.Text = "";
        Refresh();
    }

    private async Task NewFile()
    {
        if (await CanLeave()) Replace(PaintDocument.Blank(), null);
    }

    private async Task OpenFile()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "開啟圖片或專案",
            SuggestedStartLocation = await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures),
            FileTypeFilter = [new("所有支援的檔案") { Patterns = [.. ImageFormat.All.SelectMany(f => f.Picker.Patterns!).Distinct(), "*.wpaint", "*.webp"] },
                ProjectType, .. ImageFormat.All.Select(f => f.Picker)] });
        if (files.Count == 0) return;
        var file = files[0];
        PaintDocument? next = null;
        try
        {
            using (var stream = await file.OpenReadAsync()) next = PaintFiles.Read(stream, file.Name);
            if (!await CanLeave()) return;
            Replace(next, file);
            next = null;
        }
        finally
        {
            next?.Dispose();
            if (!ReferenceEquals(file, currentFile)) file.Dispose();
        }
    }

    private async Task<bool> Save(bool choose, bool export = false, ImageFormat? preferred = null, bool projectOnly = false)
    {
        var ext = Path.GetExtension(currentFile?.Name ?? "").ToLowerInvariant();
        bool layered = document.Layers.Count > 1 || !document.Active.Visible;
        bool project = projectOnly || (!choose && !export && (layered || ext == ".wpaint"));
        var selected = preferred ?? savedFormat;
        var target = currentFile;
        if (choose || export || target == null || (project && ext != ".wpaint") ||
            (ext != ".wpaint" && ImageFormat.Find(ext) == null))
        {
            FilePickerFileType[] types = project ? [ProjectType] : ImageFormat.All.Select(f => f.Picker).ToArray();
            var suggested = preferred ?? (export ? null : savedFormat) ?? ImageFormat.Png;
            using var folder = currentFile == null ? await StorageProvider.TryGetWellKnownFolderAsync(WellKnownFolder.Pictures)
                : await currentFile.GetParentAsync();
            var result = await StorageProvider.SaveFilePickerWithResultAsync(new FilePickerSaveOptions
            {
                Title = export ? "匯出圖片" : "另存新檔",
                SuggestedFileName = Path.GetFileNameWithoutExtension(FileName), SuggestedStartLocation = folder,
                SuggestedFileType = project ? ProjectType : suggested.Picker,
                DefaultExtension = project ? "wpaint" : suggested.Extensions[0][1..], FileTypeChoices = types, ShowOverwritePrompt = true
            });
            target = result.File;
            if (target == null) return false;
            selected = ImageFormat.All.FirstOrDefault(f => f.Picker == result.SelectedFileType) ?? ImageFormat.Find(Path.GetExtension(target.Name));
        }
        try
        {
            var name = target.Name;
            if (project != name.EndsWith(".wpaint", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("請使用符合所選格式的副檔名。");
            await WriteFile(target, selected);
            if (export || (layered && !project)) Notice.Text = $"已匯出 {name}";
            else
            {
                if (!ReferenceEquals(currentFile, target)) currentFile?.Dispose();
                currentFile = target;
                Remember(target);
                savedFormat = selected;
                document.MarkSaved();
                Notice.Text = $"已儲存 {name}";
            }
            return true;
        }
        finally { if (!ReferenceEquals(currentFile, target)) target.Dispose(); }
    }

    private async Task WriteFile(IStorageFile file, ImageFormat? selected)
    {
        // Finish encoding before replacing an existing file.
        if (file.TryGetLocalPath() is { } local)
        {
            string temp = Path.Combine(Path.GetDirectoryName(local)!, $".minipaint-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    PaintFiles.Write(document, output, file.Name, selected);
                File.Move(temp, local, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        else
        {
            using var data = new MemoryStream();
            PaintFiles.Write(document, data, file.Name, selected);
            using var output = await file.OpenWriteAsync();
            output.SetLength(0);
            data.Position = 0;
            await data.CopyToAsync(output);
        }
    }

    private void Crop()
    {
        if (paper.Selection is not { } r) return;
        paper.ClearSelection();
        document.Transform(r.Width, r.Height, (c, b) => c.DrawBitmap(b, -r.Left, -r.Top));
        if (fitMode) Fit();
    }

    private async Task ResizeImage()
    {
        var size = await Dialogs.Dimensions(this, document.Width, document.Height, document.Layers.Count);
        if (size is not { } s || s == (document.Width, document.Height)) return;
        paper.ClearSelection();
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
        document.Transform(s.W, s.H, (c, b) => c.DrawBitmap(b, new SKRect(0, 0, s.W, s.H), paint));
        if (fitMode) Fit();
    }

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        if (busy) return;
        bool command = e.KeyModifiers.HasFlag(OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (textEditor?.IsKeyboardFocusWithin == true || TextBar.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape || command && e.Key == Key.Enter)
            {
                EndText(e.Key != Key.Escape); paper.Focus(); e.Handled = true;
            }
            if (!command || e.Key is not (Key.S or Key.N or Key.O)) return;
        }
        if (command)
        {
            switch (e.Key)
            {
                case Key.N: Run(NewFile); break;
                case Key.O: Run(OpenFile); break;
                case Key.S: Run(() => Save(shift, projectOnly: shift)); break;
                case Key.R: ToggleGuides(true); break;
                case Key.G: ToggleGuides(false); break;
                case Key.E: Run(ResizeImage); break;
                case Key.W: Run(ResizeTarget); break;
                case Key.I when shift: paper.InvertColors(); break;
                case Key.V: Run(PasteImage); break;
                case Key.C: Run(() => CopySelection(false, shift)); break;
                case Key.X: Run(() => CopySelection(true)); break;
                case Key.Z: Undo(shift); break;
                case Key.Y: Undo(true); break;
                case Key.A: ChooseTool(Tool.Select); paper.SelectAll(); break;
                case Key.D0: SetZoom(1); break;
                case Key.Add: case Key.OemPlus: StepZoom(1); break;
                case Key.Subtract: case Key.OemMinus: StepZoom(-1); break;
                default: return;
            }
        }
        else
        {
            if (e.KeyModifiers != KeyModifiers.None) return;
            switch (e.Key)
            {
                case Key.F11: ToggleFullscreen(); break;
                case Key.Escape: if (WindowState == WindowState.FullScreen) ToggleFullscreen(); paper.Cancel(); paper.ClearSelection(); break;
                case Key.Delete: case Key.Back: paper.DeleteSelection(); break;
                case Key.B: ChooseTool(Tool.Brush); break;
                case Key.P: ChooseTool(Tool.Pencil); break;
                case Key.E: ChooseTool(Tool.Eraser); break;
                case Key.G: ChooseTool(Tool.Bucket); break;
                case Key.I: ChooseTool(Tool.Picker); break;
                case Key.T: ChooseTool(Tool.Text); break;
                case Key.M: ChooseTool(Tool.Select); break;
                default: return;
            }
        }
        e.Handled = true;
    }
}
