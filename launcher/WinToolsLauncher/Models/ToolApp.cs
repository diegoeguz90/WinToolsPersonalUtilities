using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace WinToolsLauncher.Models;

public sealed class ToolApp : INotifyPropertyChanged
{
    private bool _isInstalled;
    private bool _isRunning;
    private string? _resolvedPath;

    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string ExeRelativePath { get; init; }
    public required string ProcessName { get; init; }
    public required string AccentHex { get; init; }
    public required string IconGlyph { get; init; }
    public string[] DevSearchSubPaths { get; init; } = [];

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (_isInstalled != value)
            {
                _isInstalled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (_isRunning != value)
            {
                _isRunning = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(PrimaryActionText));
            }
        }
    }

    public string? ResolvedPath
    {
        get => _resolvedPath;
        set
        {
            if (_resolvedPath != value)
            {
                _resolvedPath = value;
                OnPropertyChanged();
            }
        }
    }

    public string StatusText => !IsInstalled
        ? "No instalado"
        : IsRunning
            ? "En ejecución"
            : "Listo";

    public string PrimaryActionText => IsRunning ? "Abrir otra / Enfocar" : "Abrir";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
