using SkiaSharp;

namespace MiniPaint.Drawing;

internal sealed record Layer(string Name, SKBitmap Pixels, bool Visible = true);

internal sealed class PaintDocument : IDisposable
{
    private sealed record Frame(List<Layer> Layers, int Active, long Revision);
    private readonly List<Frame> history = [];
    private readonly HashSet<SKBitmap> owned = [];
    private int position;
    private long nextRevision;
    private long savedRevision;
    private Frame Current => history[position];

    public IReadOnlyList<Layer> Layers => Current.Layers;
    public int ActiveIndex { get; private set; }
    public Layer Active => Layers[ActiveIndex];
    public int Width => Layers[0].Pixels.Width;
    public int Height => Layers[0].Pixels.Height;
    public bool Dirty => Current.Revision != savedRevision;
    public bool CanUndo => position > 0;
    public bool CanRedo => position + 1 < history.Count;
    public bool CanAdd => ValidSize(Width, Height, Layers.Count + 1);
    public event Action? Changed;

    public PaintDocument(List<Layer> layers, int active = 0)
    {
        history.Add(new(layers, active, 0));
        owned.UnionWith(layers.Select(l => l.Pixels));
        ActiveIndex = active;
    }

    public static bool ValidSize(int width, int height, int layers = 1) =>
        width is > 0 and <= 8192 && height is > 0 and <= 8192 && layers is > 0 and <= 32 &&
        (long)width * height <= 16_777_216 && (long)width * height * layers <= 67_108_864;

    public static SKBitmap Bitmap(int width, int height, SKColor color)
    {
        var pixels = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        pixels.Erase(color);
        return pixels;
    }

    public static PaintDocument Blank(int width = 1152, int height = 648) =>
        new([new("背景", Bitmap(width, height, SKColors.White))]);

    public void Select(int index)
    {
        ActiveIndex = index;
        history[position] = Current with { Active = index };
        Changed?.Invoke();
    }

    public void MarkSaved()
    {
        savedRevision = Current.Revision;
        Changed?.Invoke();
    }

    private void Commit(List<Layer> layers, int active)
    {
        history.RemoveRange(position + 1, history.Count - position - 1);
        history.Add(new(layers, active, ++nextRevision));
        owned.UnionWith(layers.Select(l => l.Pixels));
        position = history.Count - 1;
        ActiveIndex = active;
        // Unchanged layers share their pixels across history entries.
        while (history.Count > 2 && (history.Count > 50 ||
            history.SelectMany(f => f.Layers).Select(l => l.Pixels).Distinct().Sum(b => (long)b.ByteCount) > 192L * 1024 * 1024))
        {
            history.RemoveAt(0);
            position--;
        }
        var retained = history.SelectMany(f => f.Layers).Select(l => l.Pixels).ToHashSet();
        foreach (var unused in owned.Where(b => !retained.Contains(b)).ToArray())
        {
            owned.Remove(unused);
            unused.Dispose();
        }
        Changed?.Invoke();
    }

    public void Undo() { if (CanUndo) Restore(position - 1); }
    public void Redo() { if (CanRedo) Restore(position + 1); }
    private void Restore(int index)
    {
        position = index;
        ActiveIndex = Current.Active;
        Changed?.Invoke();
    }

    public void ReplaceActive(SKBitmap pixels)
    {
        var layers = Layers.ToList();
        layers[ActiveIndex] = Active with { Pixels = pixels };
        Commit(layers, ActiveIndex);
    }

    public void AddLayer()
    {
        if (!CanAdd) return;
        var layers = Layers.ToList();
        var number = 1;
        while (layers.Any(l => l.Name == $"圖層 {number}")) number++;
        layers.Insert(ActiveIndex + 1, new($"圖層 {number}", Bitmap(Width, Height, SKColors.Transparent)));
        Commit(layers, ActiveIndex + 1);
    }

    public void RemoveLayer()
    {
        if (Layers.Count == 1) return;
        var layers = Layers.ToList();
        layers.RemoveAt(ActiveIndex);
        Commit(layers, Math.Min(ActiveIndex, layers.Count - 1));
    }

    public SKRectI Paste(SKBitmap source, int x, int y)
    {
        int width = Math.Max(Width, source.Width), height = Math.Max(Height, source.Height);
        if (!ValidSize(width, height, Layers.Count + 1))
            throw new InvalidDataException("貼上的圖片超過可編輯的畫布大小或圖層數量。");
        x = Math.Clamp(x, 0, width - source.Width);
        y = Math.Clamp(y, 0, height - source.Height);
        var bitmaps = new List<SKBitmap>();
        var layers = Layers.ToList();
        try
        {
            if (width != Width || height != Height)
            {
                for (int i = 0; i < layers.Count; i++)
                {
                    var expanded = Bitmap(width, height, SKColors.Transparent);
                    bitmaps.Add(expanded);
                    using var canvas = new SKCanvas(expanded);
                    canvas.DrawBitmap(layers[i].Pixels, 0, 0);
                    layers[i] = layers[i] with { Pixels = expanded };
                }
            }
            var pasted = Bitmap(width, height, SKColors.Transparent);
            bitmaps.Add(pasted);
            using (var canvas = new SKCanvas(pasted)) canvas.DrawBitmap(source, x, y);
            layers.Insert(ActiveIndex + 1, new("貼上的圖片", pasted));
        }
        catch
        {
            foreach (var bitmap in bitmaps) bitmap.Dispose();
            throw;
        }
        Commit(layers, ActiveIndex + 1);
        return new(x, y, x + source.Width, y + source.Height);
    }

    public void ToggleLayer(int index)
    {
        var layers = Layers.ToList();
        layers[index] = layers[index] with { Visible = !layers[index].Visible };
        Commit(layers, ActiveIndex);
    }

    public void MoveLayer(int by)
    {
        var target = ActiveIndex + by;
        if (target < 0 || target >= Layers.Count) return;
        var layers = Layers.ToList();
        (layers[target], layers[ActiveIndex]) = (layers[ActiveIndex], layers[target]);
        Commit(layers, target);
    }

    public void Transform(int width, int height, Action<SKCanvas, SKBitmap> draw)
    {
        if (!ValidSize(width, height, Layers.Count)) throw new ArgumentException("畫布尺寸超過可編輯範圍。");
        var layers = new List<Layer>();
        try
        {
            foreach (var layer in Layers)
            {
                var dest = Bitmap(width, height, SKColors.Transparent);
                layers.Add(layer with { Pixels = dest });
                using var canvas = new SKCanvas(dest);
                draw(canvas, layer.Pixels);
            }
        }
        catch
        {
            foreach (var layer in layers) layer.Pixels.Dispose();
            throw;
        }
        Commit(layers, ActiveIndex);
    }

    public void Composite(SKCanvas canvas, SKBitmap? preview = null)
    {
        for (int i = 0; i < Layers.Count; i++)
            if (Layers[i].Visible)
                canvas.DrawBitmap(i == ActiveIndex && preview != null ? preview : Layers[i].Pixels, 0, 0);
    }

    public SKBitmap Flatten(SKColor background)
    {
        var bitmap = Bitmap(Width, Height, background);
        using var canvas = new SKCanvas(bitmap);
        Composite(canvas);
        return bitmap;
    }

    public void Dispose()
    {
        foreach (var bitmap in owned) bitmap.Dispose();
        owned.Clear();
        history.Clear();
    }
}
