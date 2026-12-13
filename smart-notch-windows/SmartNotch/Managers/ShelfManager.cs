using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using SmartNotch.Core;
using DataFormats = System.Windows.DataFormats;
using IDataObject = System.Windows.IDataObject;

namespace SmartNotch.Managers;

public sealed record ShelfItem(
    Guid Id,
    string FileName,
    string StoredPath,
    long SizeBytes,
    bool IsDirectory,
    DateTime AddedAt)
{
    public string FormattedSize => IsDirectory ? "Carpeta" : FormatBytes(SizeBytes);

    private static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return idx == 0 ? $"{bytes} B" : $"{val:0.#} {units[idx]}";
    }
}

/// <summary>
/// Bandeja temporal de archivos (Drag & Drop) en la Isla Dinámica.
/// </summary>
public sealed class ShelfManager : ObservableObject
{
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(15)
    };

    private readonly string _shelfDirectory;

    public ObservableCollection<ShelfItem> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    public ShelfManager(string? customDirectory = null)
    {
        _shelfDirectory = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SmartNotch",
            "Shelf");

        Directory.CreateDirectory(_shelfDirectory);
        LoadExistingItems();
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        bool changed = false;
        foreach (string sourcePath in paths)
        {
            if (string.IsNullOrWhiteSpace(sourcePath)) continue;
            if (!File.Exists(sourcePath) && !Directory.Exists(sourcePath)) continue;

            try
            {
                bool isDir = Directory.Exists(sourcePath);
                string fileName = Path.GetFileName(sourcePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrWhiteSpace(fileName)) continue;

                string destPath = GetUniqueDestinationPath(fileName);
                long sizeBytes = 0;

                if (isDir)
                {
                    CopyDirectory(sourcePath, destPath);
                }
                else
                {
                    File.Copy(sourcePath, destPath, overwrite: false);
                    sizeBytes = new FileInfo(destPath).Length;
                }

                Items.Insert(0, new ShelfItem(
                    Guid.NewGuid(),
                    fileName,
                    destPath,
                    sizeBytes,
                    isDir,
                    DateTime.Now));
                changed = true;
            }
            catch
            {
                // Ignorar archivos bloqueados o sin permisos de lectura.
            }
        }

        if (changed)
        {
            OnPropertyChanged(nameof(HasItems));
        }
    }

    public void AddBytes(string fileName, byte[] data)
    {
        if (string.IsNullOrWhiteSpace(fileName) || data.Length == 0) return;

        try
        {
            string safeName = SanitizeFileName(fileName);
            string destPath = GetUniqueDestinationPath(safeName);
            File.WriteAllBytes(destPath, data);

            Items.Insert(0, new ShelfItem(
                Guid.NewGuid(),
                safeName,
                destPath,
                data.Length,
                false,
                DateTime.Now));
            OnPropertyChanged(nameof(HasItems));
        }
        catch
        {
        }
    }

    public static bool CanAcceptDrop(IDataObject data)
    {
        return data.GetDataPresent(DataFormats.FileDrop)
            || data.GetDataPresent("FileContents")
            || data.GetDataPresent(DataFormats.Bitmap)
            || data.GetDataPresent(DataFormats.Html)
            || data.GetDataPresent("UniformResourceLocatorW")
            || data.GetDataPresent(DataFormats.UnicodeText)
            || data.GetDataPresent(DataFormats.Text);
    }

    public async Task<bool> AddFromDataObjectAsync(IDataObject data)
    {
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files)
        {
            AddPaths(files);
            return true;
        }

        if (TryAddVirtualFile(data))
        {
            return true;
        }

        if (data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is BitmapSource bitmap)
        {
            byte[] png = EncodeBitmapToPng(bitmap);
            if (png.Length > 0)
            {
                AddBytes($"imagen_{DateTime.Now:HHmmss}.png", png);
                return true;
            }
        }

        if (data.GetDataPresent(DataFormats.Html) && data.GetData(DataFormats.Html) is string html)
        {
            string? imgSrc = ExtractFirstImageSrc(html);
            if (!string.IsNullOrWhiteSpace(imgSrc))
            {
                if (TryDecodeDataUri(imgSrc, out string ext, out byte[] raw))
                {
                    AddBytes($"imagen_{DateTime.Now:HHmmss}.{ext}", raw);
                    return true;
                }
                if (Uri.TryCreate(imgSrc, UriKind.Absolute, out var imgUri) &&
                    (imgUri.Scheme == Uri.UriSchemeHttp || imgUri.Scheme == Uri.UriSchemeHttps))
                {
                    if (await TryDownloadToShelfAsync(imgUri)) return true;
                }
            }
        }

        string? urlText = ExtractDroppedUrl(data);
        if (!string.IsNullOrWhiteSpace(urlText) &&
            Uri.TryCreate(urlText, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            if (await TryDownloadToShelfAsync(uri)) return true;

            // Respaldo: guardar acceso directo .url
            string shortcutName = SanitizeFileName(string.IsNullOrWhiteSpace(uri.Host) ? "enlace.url" : $"{uri.Host}.url");
            if (!shortcutName.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) shortcutName += ".url";
            AddBytes(shortcutName, Encoding.UTF8.GetBytes($"[InternetShortcut]\r\nURL={uri.AbsoluteUri}\r\n"));
            return true;
        }

        return false;
    }

    private bool TryAddVirtualFile(IDataObject data)
    {
        try
        {
            if (!data.GetDataPresent("FileContents")) return false;
            object? contentsObj = data.GetData("FileContents");
            if (contentsObj is not Stream stream) return false;

            string fileName = $"archivo_{DateTime.Now:HHmmss}.bin";
            if (data.GetDataPresent("FileGroupDescriptorW") && data.GetData("FileGroupDescriptorW") is Stream descStream)
            {
                string? parsed = ReadFirstDescriptorFileName(descStream);
                if (!string.IsNullOrWhiteSpace(parsed)) fileName = parsed;
            }

            using var mem = new MemoryStream();
            stream.CopyTo(mem);
            byte[] bytes = mem.ToArray();
            if (bytes.Length == 0) return false;

            AddBytes(fileName, bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string? ReadFirstDescriptorFileName(Stream descStream)
    {
        using var mem = new MemoryStream();
        descStream.CopyTo(mem);
        byte[] buf = mem.ToArray();
        // FILEGROUPDESCRIPTORW: 4 bytes cItems + FILEDESCRIPTORW (cFileName UTF-16LE empieza en offset 76)
        if (buf.Length < 80) return null;
        int offset = 76;
        int end = offset;
        while (end + 1 < buf.Length && (buf[end] != 0 || buf[end + 1] != 0))
        {
            end += 2;
        }
        return Encoding.Unicode.GetString(buf, offset, end - offset);
    }

    private async Task<bool> TryDownloadToShelfAsync(Uri uri)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) SmartNotch/1.0");
            using var resp = await SharedHttpClient.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return false;

            string? mediaType = resp.Content.Headers.ContentType?.MediaType;
            byte[] bytes = await resp.Content.ReadAsByteArrayAsync();
            if (bytes.Length == 0) return false;

            string fileName = Path.GetFileName(uri.AbsolutePath);
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.Contains('.'))
            {
                string ext = mediaType switch
                {
                    "image/png" => "png",
                    "image/jpeg" => "jpg",
                    "image/webp" => "webp",
                    "image/gif" => "gif",
                    "image/svg+xml" => "svg",
                    _ => "dat"
                };
                fileName = $"imagen_{DateTime.Now:HHmmss}.{ext}";
            }

            AddBytes(fileName, bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] EncodeBitmapToPng(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var mem = new MemoryStream();
        encoder.Save(mem);
        return mem.ToArray();
    }

    private static string? ExtractFirstImageSrc(string html)
    {
        var match = Regex.Match(html, "<img[^>]+src=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
        return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value) : null;
    }

    private static bool TryDecodeDataUri(string uri, out string ext, out byte[] bytes)
    {
        ext = "png";
        bytes = [];
        var match = Regex.Match(uri, @"^data:image/(?<type>[a-zA-Z0-9+.-]+);base64,(?<data>.+)$");
        if (!match.Success) return false;

        string type = match.Groups["type"].Value.ToLowerInvariant();
        ext = type == "jpeg" ? "jpg" : (type.Contains("svg") ? "svg" : type);
        try
        {
            bytes = Convert.FromBase64String(match.Groups["data"].Value);
            return bytes.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    private static string? ExtractDroppedUrl(IDataObject data)
    {
        if (data.GetDataPresent("UniformResourceLocatorW") && data.GetData("UniformResourceLocatorW") is Stream urlStream)
        {
            using var mem = new MemoryStream();
            urlStream.CopyTo(mem);
            string decoded = Encoding.Unicode.GetString(mem.ToArray()).TrimEnd('\0', '\r', '\n');
            if (!string.IsNullOrWhiteSpace(decoded)) return decoded;
        }
        if (data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string uText)
        {
            return uText.Trim();
        }
        if (data.GetDataPresent(DataFormats.Text) && data.GetData(DataFormats.Text) is string text)
        {
            return text.Trim();
        }
        return null;
    }

    private static string SanitizeFileName(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        return string.IsNullOrWhiteSpace(name) ? $"archivo_{DateTime.Now:HHmmss}" : name;
    }

    public void RemoveItem(ShelfItem item)
    {
        if (!Items.Remove(item)) return;
        DeletePathSafe(item.StoredPath, item.IsDirectory);
        OnPropertyChanged(nameof(HasItems));
    }

    public void ClearAll()
    {
        foreach (var item in Items.ToList())
        {
            DeletePathSafe(item.StoredPath, item.IsDirectory);
        }
        Items.Clear();
        OnPropertyChanged(nameof(HasItems));
    }

    private void LoadExistingItems()
    {
        if (!Directory.Exists(_shelfDirectory)) return;

        foreach (string entry in Directory.GetFileSystemEntries(_shelfDirectory))
        {
            bool isDir = Directory.Exists(entry);
            long size = isDir ? 0 : new FileInfo(entry).Length;
            Items.Add(new ShelfItem(
                Guid.NewGuid(),
                Path.GetFileName(entry),
                entry,
                size,
                isDir,
                File.GetCreationTime(entry)));
        }

        if (Items.Count > 0)
        {
            OnPropertyChanged(nameof(HasItems));
        }
    }

    private string GetUniqueDestinationPath(string fileName)
    {
        string candidate = Path.Combine(_shelfDirectory, fileName);
        if (!File.Exists(candidate) && !Directory.Exists(candidate))
        {
            return candidate;
        }

        string nameOnly = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int counter = 1;
        while (true)
        {
            string next = Path.Combine(_shelfDirectory, $"{nameOnly} ({counter}){ext}");
            if (!File.Exists(next) && !Directory.Exists(next))
            {
                return next;
            }
            counter++;
        }
    }

    private static void CopyDirectory(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (string file in Directory.GetFiles(sourceDir))
        {
            string destFile = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: false);
        }
        foreach (string subDir in Directory.GetDirectories(sourceDir))
        {
            string destSubDir = Path.Combine(destinationDir, Path.GetFileName(subDir));
            CopyDirectory(subDir, destSubDir);
        }
    }

    private static void DeletePathSafe(string path, bool isDirectory)
    {
        try
        {
            if (isDirectory && Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
            else if (!isDirectory && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }
}
