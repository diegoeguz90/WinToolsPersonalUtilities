using System.Runtime.InteropServices;

namespace CleanWin.Core.Services;

/// <summary>
/// Subtle native Windows system sound feedback via user32 MessageBeep (can be disabled by the user).
/// </summary>
public sealed class SoundService
{
    private const uint MbIconAsterisk = 0x00000040;
    private const uint MbIconExclamation = 0x00000030;

    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint uType);

    public bool IsEnabled { get; set; } = true;

    public void PlayScanComplete()
    {
        if (!IsEnabled) return;
        try { MessageBeep(MbIconAsterisk); } catch { }
    }

    public void PlayCleanComplete()
    {
        if (!IsEnabled) return;
        try { MessageBeep(MbIconExclamation); } catch { }
    }
}
