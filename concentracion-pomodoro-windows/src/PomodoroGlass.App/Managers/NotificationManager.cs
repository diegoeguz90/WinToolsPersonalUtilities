using System.Windows.Forms;

namespace PomodoroGlass.App.Managers;

public sealed class NotificationManager
{
    private NotifyIcon? _trayIcon;

    public void AttachTrayIcon(NotifyIcon trayIcon)
    {
        _trayIcon = trayIcon;
    }

    public void NotifyPhaseCompleted(string title, string message, bool enabled)
    {
        if (!enabled || _trayIcon is null)
        {
            return;
        }

        try
        {
            _trayIcon.ShowBalloonTip(4000, title, message, ToolTipIcon.Info);
        }
        catch
        {
            // Best-effort notification.
        }
    }
}
