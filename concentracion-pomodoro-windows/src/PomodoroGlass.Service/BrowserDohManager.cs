using Microsoft.Win32;

namespace PomodoroGlass.Service;

public sealed class BrowserDohManager
{
    private static readonly (string Name, string PolicySubKey)[] ChromiumBrowsers =
    [
        ("Google Chrome", @"SOFTWARE\Policies\Google\Chrome"),
        ("Microsoft Edge", @"SOFTWARE\Policies\Microsoft\Edge"),
        ("Brave", @"SOFTWARE\Policies\BraveSoftware\Brave")
    ];

    public (bool AllDisabled, List<string> AffectedBrowsers) DisableDohPolicies()
    {
        List<string> affected = [];

        foreach ((string name, string subKey) in ChromiumBrowsers)
        {
            using RegistryKey? key = Registry.LocalMachine.CreateSubKey(subKey, writable: true);
            if (key is null)
            {
                continue;
            }

            key.SetValue("DnsOverHttpsMode", "off", RegistryValueKind.String);
            key.SetValue("BuiltInDnsClientEnabled", 0, RegistryValueKind.DWord);
            affected.Add(name);
        }

        return (affected.Count == ChromiumBrowsers.Length, affected);
    }

    public bool IsDohDisabledInPolicies()
    {
        foreach ((_, string subKey) in ChromiumBrowsers)
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
            if (key is null)
            {
                return false;
            }

            string? mode = key.GetValue("DnsOverHttpsMode") as string;
            object? builtIn = key.GetValue("BuiltInDnsClientEnabled");
            if (!string.Equals(mode, "off", StringComparison.OrdinalIgnoreCase) ||
                builtIn is not int builtInInt || builtInInt != 0)
            {
                return false;
            }
        }

        return true;
    }
}
