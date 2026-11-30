using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using MiniPaint.Drawing;
using MiniPaint.UI;
using SkiaSharp;

namespace MiniPaint;

public partial class MainWindow
{
    private CanvasTextEditor? textEditor;
    private TextAlignment textAlignment = TextAlignment.Left;
    private bool textUsesSecondary;

    private void BuildTextBar()
    {
        var families = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order().ToArray();
        TextFont.ItemsSource = families;
        TextFont.SelectedItem = new[] { "Calibri", "Microsoft JhengHei UI", "Arial" }.FirstOrDefault(families.Contains) ?? families.FirstOrDefault();
        TextFont.SelectionChanged += (_, _) => { FormatText(); textEditor?.FocusInput(); };
        FontPoints.ValueChanged += (_, _) => FormatText();
        foreach (var button in new ToggleButton[] { TextBold, TextItalic, TextUnderline, TextStrike, TextBackground })
            button.Click += (_, _) => { FormatText(); textEditor?.FocusInput(); };
        foreach (var (alignment, label, icon) in new[] { (TextAlignment.Left,"靠左對齊","alignLeft"),
            (TextAlignment.Center,"置中對齊","alignCenter"), (TextAlignment.Right,"靠右對齊","alignRight") })
        {
            var button = IconButton(icon, label, () =>
            {
                textAlignment = alignment;
                foreach (var child in TextAlignments.Children.OfType<Button>()) child.Classes.Set("selected", Equals(child.Tag, alignment));
                FormatText(); textEditor?.FocusInput();
            }, 32, 29, 16);
            button.Tag = alignment; button.Classes.Set("selected", alignment == textAlignment);
            TextAlignments.Children.Add(button);
        }
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is not Visual source || source != PaperHost && !PaperHost.IsVisualAncestorOf(source)) return;
            if (textEditor != null && source != textEditor && !textEditor.IsVisualAncestorOf(source))
            {
                EndText(true);
                paper.Focus();
                e.Handled = e.GetCurrentPoint(paper).Properties.IsLeftButtonPressed;
            }
            if (source != paper && !paper.IsVisualAncestorOf(source) && textEditor == null) paper.FinishShape();
        }, RoutingStrategies.Tunnel);
    }

    private void StartText(SKRectI area, bool secondary)
    {
        EndText(true);
        bool click = area.Width * paper.Zoom < 4 && area.Height * paper.Zoom < 4;
        int w = Math.Min(document.Width, click ? 160 : Math.Max(12, area.Width));
        int h = Math.Min(document.Height, click ? Math.Max(34, (int)(FontPoints.Value ?? 11) * 2) : Math.Max(12, area.Height));
        int x = Math.Clamp(area.Left, 0, document.Width - w), y = Math.Clamp(area.Top, 0, document.Height - h);
        textUsesSecondary = secondary;
        textEditor = new CanvasTextEditor(TextOverlay, new SKRectI(x, y, x + w, y + h), new Size(document.Width, document.Height));
        TextOverlay.Children.Add(textEditor);
        textEditor.SetZoom(paper.Zoom);
        FormatText();
        textEditor.FocusInput();
    }

    private void FormatText()
    {
        var ink = textUsesSecondary ? paper.Secondary : paper.Primary;
        textEditor?.Format(new FontFamily(TextFont.SelectedItem as string ?? FontFamily.Default.Name),
            (double)(FontPoints.Value ?? 11) * 96 / 72, TextBold.IsChecked == true, TextItalic.IsChecked == true,
            TextUnderline.IsChecked == true, TextStrike.IsChecked == true, textAlignment,
            Swatch(ink.WithAlpha((byte)Math.Round(ink.Alpha * paper.OpacityPercent / 100))),
            TextBackground.IsChecked == true ? Swatch(paper.Secondary) : Brushes.Transparent);
    }

    private void EndText(bool commit)
    {
        if (textEditor is not { } editor) return;
        if (commit && editor.HasText)
        {
            var bitmap = document.Active.Pixels.Copy();
            using (var canvas = new SKCanvas(bitmap)) editor.DrawOn(canvas);
            document.ReplaceActive(bitmap);
        }
        TextOverlay.Children.Remove(editor);
        textEditor = null;
    }
}
