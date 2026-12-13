using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Wallpaper4x.Core.Models;

public enum ModelKind
{
    SuperResolution,
    SubjectSegmentation
}

public sealed record AIModelDescriptor(
    string Id,
    string DisplayName,
    string Subtitle,
    string Filename,
    string DownloadUrl,
    int ScaleFactor,
    int ApproxSizeMB,
    string BestFor,
    ModelKind Kind = ModelKind.SuperResolution)
{
    public static IReadOnlyList<AIModelDescriptor> Catalog { get; } =
    [
        new(
            Id: "realesrgan-x4v3",
            DisplayName: "RealESRGAN x4v3",
            Subtitle: "Fast general-purpose 4x super-resolution (ONNX)",
            Filename: "realesr-general-x4v3.onnx",
            DownloadUrl: "https://huggingface.co/Heliosoph/realesrgan-onnx/resolve/main/realesr-general-x4v3.onnx",
            ScaleFactor: 4,
            ApproxSizeMB: 5,
            BestFor: "Photos, landscapes, fast 4K/5K upscaling"),
        new(
            Id: "realesrgan-x4plus",
            DisplayName: "RealESRGAN x4plus",
            Subtitle: "RRDBNet 23-block high-fidelity 4x upscaler (ONNX)",
            Filename: "real-esrgan-x4plus-128.onnx",
            DownloadUrl: "https://huggingface.co/bukuroo/RealESRGAN-ONNX/resolve/main/real-esrgan-x4plus-128.onnx",
            ScaleFactor: 4,
            ApproxSizeMB: 64,
            BestFor: "Maximum detail & texture fidelity"),
        new(
            Id: "rmbg-1.4",
            DisplayName: "RMBG-1.4 Subject Mask (FP16)",
            Subtitle: "AI foreground subject segmentation for Bokeh",
            Filename: "model_fp16.onnx",
            DownloadUrl: "https://huggingface.co/briaai/RMBG-1.4/resolve/main/onnx/model_fp16.onnx",
            ScaleFactor: 1,
            ApproxSizeMB: 84,
            BestFor: "AI Subject Bokeh & foreground isolation",
            Kind: ModelKind.SubjectSegmentation)
    ];
}

public sealed class OnnxModelManager
{
    public static OnnxModelManager Shared { get; } = new();

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(15)
    };

    public string ModelsDirectory { get; }
    public HashSet<string> InstalledModelIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string ActiveModelId { get; set; } = "realesrgan-x4v3";
    public string? CustomModelPath { get; set; }

    public event Action? ModelsChanged;

    private OnnxModelManager()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        ModelsDirectory = Path.Combine(localAppData, "Wallpaper4x", "Models");
        Directory.CreateDirectory(ModelsDirectory);
        RefreshInstalledModels();
    }

    public void RefreshInstalledModels()
    {
        InstalledModelIds.Clear();
        foreach (var item in AIModelDescriptor.Catalog)
        {
            if (GetModelPath(item.Id) is not null)
                InstalledModelIds.Add(item.Id);
        }

        if (!InstalledModelIds.Contains(ActiveModelId))
        {
            var firstSr = AIModelDescriptor.Catalog
                .FirstOrDefault(m => m.Kind == ModelKind.SuperResolution && InstalledModelIds.Contains(m.Id));
            if (firstSr is not null)
                ActiveModelId = firstSr.Id;
        }

        var customFile = GetCustomModelFile();
        if (customFile is not null)
        {
            CustomModelPath = customFile;
            InstalledModelIds.Add("custom");
        }

        ModelsChanged?.Invoke();
    }

    public string? GetModelPath(string modelId)
    {
        if (string.Equals(modelId, "custom", StringComparison.OrdinalIgnoreCase))
            return CustomModelPath ?? GetCustomModelFile();

        var dir = Path.Combine(ModelsDirectory, modelId);
        if (!Directory.Exists(dir)) return null;

        return Directory.EnumerateFiles(dir, "*.onnx", SearchOption.TopDirectoryOnly).FirstOrDefault();
    }

    private string? GetCustomModelFile()
    {
        var dir = Path.Combine(ModelsDirectory, "custom");
        if (!Directory.Exists(dir)) return null;
        return Directory.EnumerateFiles(dir, "*.onnx", SearchOption.TopDirectoryOnly).FirstOrDefault();
    }

    public string? GetActiveSuperResModelPath() => GetModelPath(ActiveModelId);

    public string? GetSegmentationModelPath() => GetModelPath("rmbg-1.4");

    public async Task<string> DownloadModelAsync(
        AIModelDescriptor descriptor,
        IProgress<(double Progress, string Status)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var targetDir = Path.Combine(ModelsDirectory, descriptor.Id);
        Directory.CreateDirectory(targetDir);
        var destPath = Path.Combine(targetDir, descriptor.Filename);
        var tempPath = destPath + ".downloading";

        progress?.Report((0.02, $"Connecting to HuggingFace for {descriptor.DisplayName}..."));

        using var response = await Http.GetAsync(descriptor.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? -1L;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                totalRead += read;
                if (totalBytes > 0)
                {
                    double pct = Math.Clamp((double)totalRead / totalBytes, 0.02, 0.98);
                    progress?.Report((pct, $"Downloading {descriptor.DisplayName} ({totalRead / (1024 * 1024)} / {totalBytes / (1024 * 1024)} MB)..."));
                }
            }
        }

        if (File.Exists(destPath)) File.Delete(destPath);
        File.Move(tempPath, destPath);

        RefreshInstalledModels();
        if (descriptor.Kind == ModelKind.SuperResolution)
            ActiveModelId = descriptor.Id;

        progress?.Report((1.0, $"{descriptor.DisplayName} ready for DirectML GPU."));
        return destPath;
    }

    public string ImportCustomModel(string sourceOnnxPath)
    {
        if (!File.Exists(sourceOnnxPath))
            throw new FileNotFoundException("ONNX model file not found.", sourceOnnxPath);

        var dir = Path.Combine(ModelsDirectory, "custom");
        Directory.CreateDirectory(dir);
        foreach (var existing in Directory.EnumerateFiles(dir, "*.onnx"))
            File.Delete(existing);

        var dest = Path.Combine(dir, Path.GetFileName(sourceOnnxPath));
        File.Copy(sourceOnnxPath, dest, overwrite: true);

        CustomModelPath = dest;
        ActiveModelId = "custom";
        RefreshInstalledModels();
        return dest;
    }

    public void DeleteModel(string modelId)
    {
        var dir = Path.Combine(ModelsDirectory, modelId);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);

        if (string.Equals(modelId, "custom", StringComparison.OrdinalIgnoreCase))
            CustomModelPath = null;

        RefreshInstalledModels();
    }
}
