using System.Text.Json;
using System.Text.Json.Serialization;
using CleanWin.Core.Models;
using CleanWin.Core.Services;

namespace CleanWin.CLI;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
        {
            PrintHelp();
            return 0;
        }

        string command = args[0].ToLowerInvariant();
        string[] rest = args.Skip(1).ToArray();
        bool jsonOutput = rest.Contains("--json", StringComparer.OrdinalIgnoreCase);

        switch (command)
        {
            case "status":
                HandleStatus(jsonOutput);
                return 0;
            case "scan":
                await HandleScanAsync(rest, jsonOutput);
                return 0;
            case "clean":
                return await HandleCleanAsync(rest, jsonOutput);
            case "apps":
                HandleApps(jsonOutput);
                return 0;
            case "inspect":
                return HandleInspect(rest, jsonOutput);
            case "uninstall":
                return await HandleUninstallAsync(rest, jsonOutput);
            case "health":
                HandleHealth(jsonOutput);
                return 0;
            default:
                Console.Error.WriteLine($"Comando desconocido: {command}");
                PrintHelp();
                return 2;
        }
    }

    private static void HandleStatus(bool json)
    {
        var disk = new DiskSpaceService().CurrentDiskSpace();
        bool isAdmin = new PermissionService().IsAdministrator();

        if (json)
        {
            EmitJson(new
            {
                isAdministrator = isAdmin,
                driveName = disk.DriveName,
                fileSystem = disk.FileSystem,
                totalBytes = disk.TotalBytes,
                availableBytes = disk.AvailableBytes,
                usedBytes = disk.UsedBytes,
                purgeableBytes = disk.PurgeableBytes,
                formattedAvailable = ByteFormatter.Format(disk.AvailableBytes)
            });
        }
        else
        {
            Console.WriteLine("CleanWin CLI Status");
            Console.WriteLine($"  Administrator:   {(isAdmin ? "yes" : "no")}");
            Console.WriteLine($"  Volume:          {disk.DriveName} ({disk.FileSystem})");
            Console.WriteLine($"  Available Space: {ByteFormatter.Format(disk.AvailableBytes)} / {ByteFormatter.Format(disk.TotalBytes)}");
            Console.WriteLine($"  Recycle Bin:     {ByteFormatter.Format(disk.PurgeableBytes)}");
        }
    }

    private static async Task HandleScanAsync(string[] args, bool json)
    {
        var config = ParseScanConfig(args);
        var results = await new ScannerService().ScanAsync(config);

        if (json)
        {
            var payload = results.Select(root => new
            {
                category = root.Category.ToString(),
                displayName = root.Category.GetDisplayName(),
                sizeBytes = root.SizeBytes,
                selectedBytes = root.SelectedBytes,
                itemCount = root.SelectedTargets().Count,
                items = CollectLeaves(root).Select(leaf => new
                {
                    name = leaf.Name,
                    path = leaf.Path,
                    sizeBytes = leaf.SizeBytes,
                    isSelected = leaf.IsSelected,
                    isSystemCache = leaf.IsSystemCache
                })
            });
            EmitJson(payload);
        }
        else
        {
            foreach (var root in results)
            {
                Console.WriteLine($"[{root.Category}] {root.Category.GetDisplayName()}: {ByteFormatter.Format(root.SizeBytes)} (seleccionado: {ByteFormatter.Format(root.SelectedBytes)})");
            }
        }
    }

    private static async Task<int> HandleCleanAsync(string[] args, bool json)
    {
        var config = ParseScanConfig(args);
        bool confirm = args.Contains("--confirm", StringComparer.OrdinalIgnoreCase);
        bool permanently = args.Contains("--permanent", StringComparer.OrdinalIgnoreCase);

        var results = await new ScannerService().ScanAsync(config);
        var cleaner = new CleanerService();
        var summary = cleaner.BuildDryRunSummary(results, permanently);

        if (!confirm)
        {
            if (json)
            {
                EmitJson(new
                {
                    dryRun = true,
                    permanently,
                    totalItems = summary.TotalItems,
                    totalBytes = summary.TotalBytes,
                    formattedBytes = ByteFormatter.Format(summary.TotalBytes),
                    targets = summary.Targets.Select(t => new { t.Name, t.Path, t.SizeBytes })
                });
            }
            else
            {
                Console.WriteLine($"[DRY RUN] {summary.TotalItems} elementos seleccionados ({ByteFormatter.Format(summary.TotalBytes)}).");
                Console.WriteLine("Agrega --confirm para ejecutar la limpieza.");
            }
            return 0;
        }

        var cleanResult = await cleaner.CleanAsync(summary.Targets, permanently, config);
        if (json)
        {
            EmitJson(new
            {
                dryRun = false,
                permanently,
                deletedCount = cleanResult.DeletedCount,
                freedBytes = cleanResult.FreedBytes,
                formattedFreed = ByteFormatter.Format(cleanResult.FreedBytes),
                hadPermissionFailure = cleanResult.HadPermissionFailure,
                failures = cleanResult.Failures.Select(f => new { f.Path, f.Reason })
            });
        }
        else
        {
            Console.WriteLine($"Limpieza completada: {cleanResult.DeletedCount} elementos ({ByteFormatter.Format(cleanResult.FreedBytes)} liberados).");
            if (cleanResult.Failures.Count > 0)
            {
                Console.WriteLine($"Errores ({cleanResult.Failures.Count}):");
                foreach (var f in cleanResult.Failures)
                    Console.WriteLine($"  - {f.Path}: {f.Reason}");
            }
        }

        return cleanResult.Failures.Count > 0 ? 1 : 0;
    }

    private static void HandleApps(bool json)
    {
        var apps = new UninstallerService().ListApplications();
        if (json)
        {
            EmitJson(apps.Select(a => new
            {
                a.Name,
                a.Publisher,
                a.Version,
                a.InstallLocation,
                a.RequiresAdminPrivileges
            }));
        }
        else
        {
            foreach (var app in apps)
                Console.WriteLine($"{app.Name} {(app.Version is not null ? $"({app.Version})" : "")}");
        }
    }

    private static int HandleInspect(string[] args, bool json)
    {
        string? query = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(query))
        {
            Console.Error.WriteLine("Uso: cleanwin inspect \"NombreApp\" [--json]");
            return 2;
        }

        var uninstaller = new UninstallerService();
        var match = uninstaller.ListApplications()
            .FirstOrDefault(a => a.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            if (json) EmitJson(new { error = $"No se encontró ninguna aplicación que coincida con '{query}'." });
            else Console.Error.WriteLine($"No se encontró '{query}'.");
            return 1;
        }

        var info = uninstaller.InspectApp(match);
        if (json)
        {
            EmitJson(new
            {
                info.Name,
                info.Publisher,
                info.Version,
                info.InstallLocation,
                info.AppSizeBytes,
                info.RequiresAdminPrivileges,
                totalReclaimableBytes = info.TotalReclaimableBytes,
                associatedItems = info.AssociatedItems.Select(i => new { i.Kind, i.Path, i.SizeBytes })
            });
        }
        else
        {
            Console.WriteLine($"{info.Name} — App: {ByteFormatter.Format(info.AppSizeBytes)}, Restos: {info.AssociatedItems.Count} ({ByteFormatter.Format(info.SelectedAssociatedBytes)})");
            foreach (var item in info.AssociatedItems)
                Console.WriteLine($"  [{item.Kind}] {item.Path} ({ByteFormatter.Format(item.SizeBytes)})");
        }
        return 0;
    }

    private static async Task<int> HandleUninstallAsync(string[] args, bool json)
    {
        string? query = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(query))
        {
            Console.Error.WriteLine("Uso: cleanwin uninstall \"NombreApp\" [--confirm] [--permanent] [--json]");
            return 2;
        }

        bool confirm = args.Contains("--confirm", StringComparer.OrdinalIgnoreCase);
        bool permanently = args.Contains("--permanent", StringComparer.OrdinalIgnoreCase);

        var uninstaller = new UninstallerService();
        var match = uninstaller.ListApplications()
            .FirstOrDefault(a => a.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            if (json) EmitJson(new { error = $"No se encontró '{query}'." });
            else Console.Error.WriteLine($"No se encontró '{query}'.");
            return 1;
        }

        var info = uninstaller.InspectApp(match);
        if (!confirm)
        {
            if (json)
            {
                EmitJson(new
                {
                    dryRun = true,
                    app = info.Name,
                    installLocation = info.InstallLocation,
                    totalReclaimableBytes = info.TotalReclaimableBytes,
                    associatedCount = info.AssociatedItems.Count
                });
            }
            else
            {
                Console.WriteLine($"[DRY RUN] Se desinstalaría '{info.Name}' y {info.AssociatedItems.Count} restos ({ByteFormatter.Format(info.TotalReclaimableBytes)}). Usa --confirm para ejecutar.");
            }
            return 0;
        }

        var result = await uninstaller.UninstallAsync(info, permanently);
        if (json)
        {
            EmitJson(new
            {
                dryRun = false,
                app = info.Name,
                deletedCount = result.DeletedCount,
                freedBytes = result.FreedBytes,
                failures = result.Failures.Select(f => new { f.Path, f.Reason })
            });
        }
        else
        {
            Console.WriteLine($"Desinstalado '{info.Name}': {result.DeletedCount} elementos ({ByteFormatter.Format(result.FreedBytes)} liberados).");
        }

        return result.Failures.Count > 0 ? 1 : 0;
    }

    private static void HandleHealth(bool json)
    {
        var items = new HealthService().ListStartupItems();
        if (json)
        {
            EmitJson(items.Select(i => new
            {
                i.Name,
                i.Command,
                i.Location,
                scope = i.Scope.ToString(),
                i.IsEnabled
            }));
        }
        else
        {
            foreach (var item in items)
                Console.WriteLine($"[{item.ScopeDisplayName}] {item.Name} -> {item.Command}");
        }
    }

    private static ScanConfig ParseScanConfig(string[] args)
    {
        var categories = new HashSet<ScanCategory>();
        int minAge = 0;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--category", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (Enum.TryParse<ScanCategory>(args[i + 1], ignoreCase: true, out var cat))
                    categories.Add(cat);
                i++;
            }
            else if (args[i].Equals("--min-age", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (int.TryParse(args[i + 1], out int days))
                    minAge = Math.Max(0, days);
                i++;
            }
        }

        return new ScanConfig
        {
            EnabledCategories = categories.Count > 0 ? categories : Enum.GetValues<ScanCategory>().ToHashSet(),
            MinimumAgeDays = minAge
        };
    }

    private static List<FileNode> CollectLeaves(FileNode node)
    {
        if (node.Children.Count == 0) return [node];
        return node.Children.SelectMany(CollectLeaves).ToList();
    }

    private static void EmitJson<T>(T value) =>
        Console.WriteLine(JsonSerializer.Serialize(value, JsonOptions));

    private static void PrintHelp()
    {
        Console.WriteLine("""
        CleanWin CLI — Diagnóstico, limpieza segura y desinstalación en Windows 11

        Uso:
          cleanwin status [--json]
          cleanwin scan [--category <nombre>] [--min-age <días>] [--json]
          cleanwin clean [--category <nombre>] [--min-age <días>] [--permanent] [--confirm] [--json]
          cleanwin apps [--json]
          cleanwin inspect "<NombreApp>" [--json]
          cleanwin uninstall "<NombreApp>" [--permanent] [--confirm] [--json]
          cleanwin health [--json]
        """);
    }
}
