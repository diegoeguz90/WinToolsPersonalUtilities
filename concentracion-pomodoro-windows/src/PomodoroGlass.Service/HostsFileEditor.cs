using System.Runtime.InteropServices;
using System.Text;
using PomodoroGlass.Core.IPC;
using PomodoroGlass.Core.Validation;

namespace PomodoroGlass.Service;

public sealed partial class HostsFileEditor
{
    private readonly string _hostsPath;

    public HostsFileEditor(string? hostsPath = null)
    {
        _hostsPath = hostsPath ?? BlockerConstants.DefaultHostsFilePath;
    }

    [LibraryImport("dnsapi.dll", EntryPoint = "DnsFlushResolverCache")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DnsFlushResolverCache();

    public void ApplyBlock(IReadOnlyList<string> domains)
    {
        foreach (string domain in domains)
        {
            if (!DomainValidator.IsValidDomain(domain))
            {
                throw new ArgumentException($"Dominio inválido: {domain}", nameof(domains));
            }
        }

        IReadOnlyList<string> expanded = DomainExpander.ExpandedHosts(domains);
        UpdateHostsFile(expanded);
        FlushDnsCache();
    }

    public void ClearBlock()
    {
        UpdateHostsFile([]);
        FlushDnsCache();
    }

    public static string BuildUpdatedHostsContent(string existingContent, IReadOnlyList<string> expandedDomains)
    {
        string lineEnding = existingContent.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string[] rawLines = existingContent.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

        List<string> keptLines = [];
        bool insideBlock = false;

        foreach (string line in rawLines)
        {
            string trimmed = line.Trim();
            if (trimmed == BlockerConstants.BeginMarker)
            {
                insideBlock = true;
                continue;
            }
            if (trimmed == BlockerConstants.EndMarker)
            {
                insideBlock = false;
                continue;
            }
            if (!insideBlock)
            {
                keptLines.Add(line);
            }
        }

        // Trim trailing empty lines so we don't accumulate blank lines over repeated toggles.
        while (keptLines.Count > 0 && string.IsNullOrWhiteSpace(keptLines[^1]))
        {
            keptLines.RemoveAt(keptLines.Count - 1);
        }

        if (expandedDomains.Count > 0)
        {
            if (keptLines.Count > 0)
            {
                keptLines.Add(string.Empty);
            }

            keptLines.Add(BlockerConstants.BeginMarker);
            foreach (string host in expandedDomains)
            {
                if (!DomainValidator.IsValidDomain(host))
                {
                    continue;
                }

                keptLines.Add($"127.0.0.1 {host}");
                keptLines.Add($"::1 {host}");
            }
            keptLines.Add(BlockerConstants.EndMarker);
        }

        return keptLines.Count == 0
            ? string.Empty
            : string.Join(lineEnding, keptLines) + lineEnding;
    }

    private void UpdateHostsFile(IReadOnlyList<string> expandedDomains)
    {
        string directory = Path.GetDirectoryName(_hostsPath)
            ?? throw new InvalidOperationException("No se pudo resolver el directorio del archivo hosts.");

        string existingContent = File.Exists(_hostsPath)
            ? File.ReadAllText(_hostsPath, Encoding.UTF8)
            : string.Empty;

        string updatedContent = BuildUpdatedHostsContent(existingContent, expandedDomains);

        string tempFile = Path.Combine(directory, $"hosts.pomodoroglass.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempFile, updatedContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempFile, _hostsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { /* ignore cleanup failure */ }
            }
        }
    }

    private static void FlushDnsCache()
    {
        try
        {
            _ = DnsFlushResolverCache();
        }
        catch
        {
            // Best-effort DNS cache flush.
        }
    }
}
