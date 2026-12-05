using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using SkiaSharp;

namespace RollespilsBilledbibliotek;

internal static class ImagePreview
{
    private static readonly SemaphoreSlim ThumbnailSlots = new(3);

    public static async Task<Bitmap> LoadAsync(string path, int maxEdge, bool thumbnail, CancellationToken token)
    {
        if (thumbnail)
            await ThumbnailSlots.WaitAsync(token);

        try
        {
            return await Task.Run(() => Decode(path, maxEdge, token), token);
        }
        finally
        {
            if (thumbnail)
                ThumbnailSlots.Release();
        }
    }

    private static Bitmap Decode(string path, int maxEdge, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        SKImageInfo info;
        using (var input = new SKManagedStream(stream, false))
        using (var codec = SKCodec.Create(input) ?? throw new InvalidDataException("Billedformatet kunne ikke læses."))
            info = codec.Info;

        token.ThrowIfCancellationRequested();
        stream.Position = 0;
        if (Math.Max(info.Width, info.Height) <= maxEdge)
            return new Bitmap(stream);

        // Separate the requested edge from the aspect ratio so tall maps stay bounded too.
        return info.Width >= info.Height
            ? Bitmap.DecodeToWidth(stream, maxEdge, BitmapInterpolationMode.MediumQuality)
            : Bitmap.DecodeToHeight(stream, maxEdge, BitmapInterpolationMode.MediumQuality);
    }
}

public sealed class Thumbnail : Border
{
    public static readonly StyledProperty<Entry?> EntryProperty =
        AvaloniaProperty.Register<Thumbnail, Entry?>(nameof(Entry));

    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _label = new()
    {
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        Foreground = Brushes.White
    };
    private CancellationTokenSource? _request;
    private Bitmap? _bitmap;
    private bool _attached;

    public Entry? Entry { get => GetValue(EntryProperty); set => SetValue(EntryProperty, value); }

    public Thumbnail()
    {
        Background = new SolidColorBrush(Color.Parse("#202B3A"));
        CornerRadius = new CornerRadius(4);
        ClipToBounds = true;
        Child = new Grid { Children = { _image, _label } };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        Refresh();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == EntryProperty && _attached)
            Refresh();
    }

    private async void Refresh()
    {
        _request?.Cancel();
        _image.Source = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _label.IsVisible = true;

        if (!_attached || Entry is not { } entry)
            return;
        _label.Text = entry.IsFolder ? "Mappe" : "…";
        if (entry.IsFolder)
            return;

        using var request = new CancellationTokenSource();
        _request = request;
        try
        {
            var bitmap = await ImagePreview.LoadAsync(entry.FullPath, 160, true, request.Token);
            if (request.IsCancellationRequested)
            {
                bitmap.Dispose();
                return;
            }

            _bitmap = bitmap;
            _image.Source = bitmap;
            _label.IsVisible = false;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            if (!request.IsCancellationRequested)
                _label.Text = "—";
        }
        finally
        {
            if (_request == request)
                _request = null;
        }
    }
}
