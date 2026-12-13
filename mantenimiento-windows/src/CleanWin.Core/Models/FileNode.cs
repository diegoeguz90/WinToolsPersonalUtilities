using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CleanWin.Core.Models;

/// <summary>
/// Represents a category, folder, file, or Windows Update cache item in the scan tree.
/// </summary>
public sealed class FileNode : INotifyPropertyChanged
{
    private bool _isSelected;
    private long _sizeBytes;
    private bool _isExpanded;

    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public bool IsDirectory { get; init; }
    public bool IsSystemCache { get; init; }
    public DateTime? ModifiedDate { get; init; }
    public ScanCategory Category { get; init; }
    public List<FileNode> Children { get; init; } = [];

    public event PropertyChangedEventHandler? PropertyChanged;

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (_sizeBytes != value)
            {
                _sizeBytes = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsChecked));
                OnPropertyChanged(nameof(IsPartiallySelected));
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>
    /// Tri-state checkbox binding for WPF TreeView.
    /// </summary>
    public bool? IsChecked
    {
        get
        {
            if (Children.Count == 0)
                return IsSelected;

            if (IsPartiallySelected)
                return null;

            return Children.All(c => c.IsSelected);
        }
        set
        {
            bool next = value ?? false;
            SetSelectedRecursively(next);
            NotifyHierarchyChanged();
        }
    }

    /// <summary>
    /// Total bytes currently selected within this node's subtree.
    /// </summary>
    public long SelectedBytes =>
        Children.Count == 0
            ? (IsSelected ? SizeBytes : 0)
            : Children.Sum(c => c.SelectedBytes);

    /// <summary>
    /// Count of selectable leaf items currently checked.
    /// </summary>
    public int SelectedLeafCount =>
        Children.Count == 0
            ? (IsSelected ? 1 : 0)
            : Children.Sum(c => c.SelectedLeafCount);

    /// <summary>
    /// Returns true when some (but not all) children are selected.
    /// </summary>
    public bool IsPartiallySelected
    {
        get
        {
            if (Children.Count == 0) return false;
            int selectedCount = Children.Count(c => c.IsSelected || c.IsPartiallySelected);
            bool allSelected = Children.All(c => c.IsSelected && !c.IsPartiallySelected);
            return selectedCount > 0 && !allSelected;
        }
    }

    public void SetSelectedRecursively(bool selected)
    {
        IsSelected = selected;
        foreach (var child in Children)
        {
            child.SetSelectedRecursively(selected);
        }
        NotifyHierarchyChanged();
    }

    public void SyncSelectionFromChildren()
    {
        if (Children.Count == 0) return;
        foreach (var child in Children)
        {
            child.SyncSelectionFromChildren();
        }
        IsSelected = Children.All(c => c.IsSelected);
        NotifyHierarchyChanged();
    }

    public void NotifyHierarchyChanged()
    {
        OnPropertyChanged(nameof(IsSelected));
        OnPropertyChanged(nameof(IsChecked));
        OnPropertyChanged(nameof(IsPartiallySelected));
        OnPropertyChanged(nameof(SelectedBytes));
        OnPropertyChanged(nameof(SelectedLeafCount));
    }

    /// <summary>
    /// Collects all selected leaf nodes.
    /// </summary>
    public List<FileNode> SelectedTargets()
    {
        if (Children.Count == 0)
        {
            return IsSelected ? [this] : [];
        }

        var list = new List<FileNode>();
        foreach (var child in Children)
        {
            list.AddRange(child.SelectedTargets());
        }
        return list;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
