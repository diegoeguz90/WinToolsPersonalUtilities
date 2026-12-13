using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media.Imaging;
using SmartNotch.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Streams;
using WinClipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace SmartNotch.Managers;

public enum ClipboardItemKind
{
    Text,
    Image
}

public sealed record ClipboardEntry(
    Guid Id,
    ClipboardItemKind Kind,
    string? Text,
    BitmapImage? Image,
    byte[]? ImageBytes,
    string ContentHash,
    DateTime CopiedAt)
{
    public string PreviewText => Kind switch
    {
        ClipboardItemKind.Text => (Text ?? string.Empty).Trim().Replace("\r\n", " ").Replace('\n', ' '),
        ClipboardItemKind.Image => Image != null
            ? $"Imagen ({Image.PixelWidth}×{Image.PixelHeight})"
            : "Imagen",
        _ => string.Empty
    };

    public string TimeLabel => CopiedAt.ToString("HH:mm");
}

/// <summary>
/// Monitor de historial del portapapeles de Windows 11 (texto e imágenes).
/// </summary>
public sealed class ClipboardManager : ObservableObject, IDisposable
{
    private const int MaxHistoryItems = 20;
    private bool _started;
    private bool _ignoreNextChange;

    public ObservableCollection<ClipboardEntry> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    public void Start()
    {
        if (_started) return;
        _started = true;
        try
        {
            WinClipboard.ContentChanged += OnClipboardContentChanged;
            _ = CaptureCurrentClipboardAsync();
        }
        catch
        {
            // Ignorar si no hay contexto de UI/STA para Clipboard.
        }
    }

    private void OnClipboardContentChanged(object? sender, object e)
    {
        if (_ignoreNextChange)
        {
            _ignoreNextChange = false;
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(async () => await CaptureCurrentClipboardAsync());
        }
        else
        {
            _ = CaptureCurrentClipboardAsync();
        }
    }

    private async Task CaptureCurrentClipboardAsync()
    {
        try
        {
            DataPackageView view = WinClipboard.GetContent();
            if (view.Contains(StandardDataFormats.Text))
            {
                string text = await view.GetTextAsync();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    AddTextEntry(text);
                    return;
                }
            }

            if (view.Contains(StandardDataFormats.Bitmap))
            {
                IRandomAccessStreamReference bmpRef = await view.GetBitmapAsync();
                using IRandomAccessStreamWithContentType stream = await bmpRef.OpenReadAsync();
                using var netStream = stream.AsStreamForRead();
                using var mem = new MemoryStream();
                await netStream.CopyToAsync(mem);
                byte[] bytes = mem.ToArray();
                if (bytes.Length > 0)
                {
                    AddImageEntry(bytes);
                }
            }
        }
        catch
        {
            // Portapapeles temporalmente bloqueado por otra app.
        }
    }

    internal void AddTextEntry(string text)
    {
        string hash = ComputeHash(System.Text.Encoding.UTF8.GetBytes(text));
        PromoteOrInsert(new ClipboardEntry(
            Guid.NewGuid(),
            ClipboardItemKind.Text,
            text,
            null,
            null,
            hash,
            DateTime.Now));
    }

    internal void AddImageEntry(byte[] bytes)
    {
        string hash = ComputeHash(bytes);
        BitmapImage? bitmap = null;
        try
        {
            using var mem = new MemoryStream(bytes);
            bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = 160;
            bitmap.StreamSource = mem;
            bitmap.EndInit();
            bitmap.Freeze();
        }
        catch
        {
            return;
        }

        PromoteOrInsert(new ClipboardEntry(
            Guid.NewGuid(),
            ClipboardItemKind.Image,
            null,
            bitmap,
            bytes,
            hash,
            DateTime.Now));
    }

    private void PromoteOrInsert(ClipboardEntry entry)
    {
        var existing = Items.FirstOrDefault(i => i.ContentHash == entry.ContentHash);
        if (existing != null)
        {
            Items.Remove(existing);
        }

        Items.Insert(0, entry);
        while (Items.Count > MaxHistoryItems)
        {
            Items.RemoveAt(Items.Count - 1);
        }

        OnPropertyChanged(nameof(HasItems));
    }

    public void CopyToClipboard(ClipboardEntry entry)
    {
        try
        {
            _ignoreNextChange = true;
            if (entry.Kind == ClipboardItemKind.Text && entry.Text != null)
            {
                System.Windows.Clipboard.SetText(entry.Text);
            }
            else if (entry.Kind == ClipboardItemKind.Image && entry.Image != null)
            {
                System.Windows.Clipboard.SetImage(entry.Image);
            }
        }
        catch
        {
            _ignoreNextChange = false;
        }
    }

    public void RemoveItem(ClipboardEntry entry)
    {
        if (Items.Remove(entry))
        {
            OnPropertyChanged(nameof(HasItems));
        }
    }

    public void ClearHistory()
    {
        Items.Clear();
        OnPropertyChanged(nameof(HasItems));
    }

    private static string ComputeHash(byte[] data)
    {
        byte[] hash = SHA256.HashData(data);
        return Convert.ToHexString(hash);
    }

    public void Dispose()
    {
        if (!_started) return;
        _started = false;
        try
        {
            WinClipboard.ContentChanged -= OnClipboardContentChanged;
        }
        catch
        {
        }
    }
}
