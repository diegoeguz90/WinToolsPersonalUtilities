using System.Security.Principal;

namespace CleanWin.Core.Services;

/// <summary>
/// Checks Windows administrator elevation status and detects permission-related exceptions.
/// </summary>
public sealed class PermissionService
{
    public bool IsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsPermissionError(Exception ex) =>
        ex is UnauthorizedAccessException ||
        (ex is IOException ioEx && (ioEx.HResult == unchecked((int)0x80070005) || ioEx.HResult == unchecked((int)0x80070020)));
}
