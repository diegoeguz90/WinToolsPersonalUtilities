using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using PomodoroGlass.Core.Validation;

namespace PomodoroGlass.Service;

public sealed class FirewallBlocker
{
    private const string RuleV4 = "PomodoroGlass_Block_v4";
    private const string RuleV6 = "PomodoroGlass_Block_v6";

    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const uint MibTcpStateDeleteTcb = 12;

    public async Task ApplyBlockAsync(IReadOnlyList<string> domains, CancellationToken ct)
    {
        ClearBlock();

        if (domains.Count == 0)
        {
            return;
        }

        IReadOnlyList<string> expandedHosts = DomainExpander.ExpandedHosts(domains);
        IReadOnlyList<string> knownCidrs = DomainExpander.KnownCidrs(domains);

        HashSet<string> ipv4Targets = new(StringComparer.Ordinal);
        HashSet<string> ipv6Targets = new(StringComparer.Ordinal);
        HashSet<uint> ipv4NetworkOrderSet = [];

        foreach (string cidr in knownCidrs)
        {
            if (cidr.Contains(':'))
            {
                ipv6Targets.Add(cidr);
            }
            else
            {
                ipv4Targets.Add(cidr);
            }
        }

        // Resolve DNS BEFORE hosts file is modified.
        IEnumerable<Task<IPAddress[]>> resolutionTasks = expandedHosts.Select(async host =>
        {
            try
            {
                return await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
            }
            catch
            {
                return [];
            }
        });

        IPAddress[][] resolvedArrays = await Task.WhenAll(resolutionTasks).ConfigureAwait(false);
        foreach (IPAddress[] addresses in resolvedArrays)
        {
            foreach (IPAddress ip in addresses)
            {
                if (IPAddress.IsLoopback(ip))
                {
                    continue;
                }

                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    ipv4Targets.Add(ip.ToString());
                    byte[] bytes = ip.GetAddressBytes();
                    uint addr = BitConverter.ToUInt32(bytes, 0);
                    ipv4NetworkOrderSet.Add(addr);
                }
                else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    ipv6Targets.Add(ip.ToString());
                }
            }
        }

        if (ipv4Targets.Count > 0)
        {
            AddFirewallRule(RuleV4, string.Join(",", ipv4Targets));
        }

        if (ipv6Targets.Count > 0)
        {
            AddFirewallRule(RuleV6, string.Join(",", ipv6Targets));
        }

        if (ipv4NetworkOrderSet.Count > 0)
        {
            TerminateActiveTcpConnections(ipv4NetworkOrderSet);
        }
    }

    public void ClearBlock()
    {
        DeleteFirewallRule(RuleV4);
        DeleteFirewallRule(RuleV6);
    }

    private static void AddFirewallRule(string ruleName, string remoteIps)
    {
        RunNetsh($"advfirewall firewall add rule name=\"{ruleName}\" dir=out action=block remoteip=\"{remoteIps}\" enable=yes profile=any");
    }

    private static void DeleteFirewallRule(string ruleName)
    {
        RunNetsh($"advfirewall firewall delete rule name=\"{ruleName}\"");
    }

    private static void RunNetsh(string arguments)
    {
        using Process process = new();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "netsh.exe"),
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        process.Start();
        process.WaitForExit(5000);
    }

    private static void TerminateActiveTcpConnections(HashSet<uint> targetRemoteIps)
    {
        int bufferSize = 0;
        _ = GetExtendedTcpTable(nint.Zero, ref bufferSize, false, AfInet, TcpTableOwnerPidAll, 0);
        if (bufferSize <= 0)
        {
            return;
        }

        nint tcpTablePtr = Marshal.AllocHGlobal(bufferSize);
        try
        {
            if (GetExtendedTcpTable(tcpTablePtr, ref bufferSize, false, AfInet, TcpTableOwnerPidAll, 0) != 0)
            {
                return;
            }

            int numEntries = Marshal.ReadInt32(tcpTablePtr);
            nint rowPtr = tcpTablePtr + sizeof(int);
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();

            for (int i = 0; i < numEntries; i++)
            {
                MibTcpRowOwnerPid row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowPtr);
                if (targetRemoteIps.Contains(row.RemoteAddr))
                {
                    MibTcpRow killRow = new()
                    {
                        State = MibTcpStateDeleteTcb,
                        LocalAddr = row.LocalAddr,
                        LocalPort = row.LocalPort,
                        RemoteAddr = row.RemoteAddr,
                        RemotePort = row.RemotePort
                    };
                    _ = SetTcpEntry(ref killRow);
                }

                rowPtr += rowSize;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(tcpTablePtr);
        }
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        nint pTcpTable,
        ref int dwOutBufLen,
        [MarshalAs(UnmanagedType.Bool)] bool sort,
        int ipVersion,
        int tblClass,
        uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint SetTcpEntry(ref MibTcpRow pTcpRow);

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRow
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
    }
}
