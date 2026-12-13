using SmartNotch.Core;

namespace SmartNotch.Managers;

/// <summary>
/// Gestor de notificaciones nativas de Windows 11 con respaldo en el System Tray
/// para ejecución portable sin instalador MSIX.
/// </summary>
public sealed class NotificationManager : ObservableObject
{
    public static NotificationManager Shared { get; } = new();

    private bool _isSystemNotificationsEnabled = true;

    public bool IsSystemNotificationsEnabled
    {
        get => _isSystemNotificationsEnabled;
        set => SetProperty(ref _isSystemNotificationsEnabled, value);
    }

    public Action<string, string>? FallbackBalloonNotifier { get; set; }

    private NotificationManager()
    {
    }

    public void Notify(string title, string message)
    {
        if (!IsSystemNotificationsEnabled)
        {
            return;
        }

        try
        {
            FallbackBalloonNotifier?.Invoke(title, message);
        }
        catch
        {
            // Ignorar si el NotifyIcon aún no está inicializado.
        }
    }
}
