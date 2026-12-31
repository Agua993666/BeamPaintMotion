using System;
using System.IO;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Baps;

/// <summary>Windows 原生应用通知（Windows App SDK AppNotifications）。</summary>
public static class NotificationService
{
    private static readonly object Gate = new();
    private static bool _initialized;
    private static bool _registered;

    /// <summary>在应用启动时注册；未打包应用使用 displayName + 图标的重载。</summary>
    public static void Initialize()
    {
        if (_initialized) return;
        lock (Gate)
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                if (!AppNotificationManager.IsSupported()) return;
                var manager = AppNotificationManager.Default;
                manager.NotificationInvoked += (_, __) => { };
                bool ok = false;
                try
                {
                    string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.png");
                    if (File.Exists(iconPath))
                    {
                        manager.Register("Beam Paint Motion", new Uri(iconPath));
                        ok = true;
                    }
                }
                catch { }
                if (!ok)
                {
                    try
                    {
                        manager.Register();
                        ok = true;
                    }
                    catch { }
                }
                _registered = ok;
            }
            catch { }
        }
    }

    /// <summary>发送一条结果通知；通知失败不应影响导出流程。</summary>
    public static void Notify(string title, string body)
    {
        try
        {
            Initialize();
            if (!_registered) return;
            string text = body ?? "";
            if (text.Length > 2000) text = text.Substring(0, 2000);
            var notification = new AppNotificationBuilder()
                .AddText(title ?? "")
                .AddText(text)
                .BuildNotification();
            AppNotificationManager.Default.Show(notification);
        }
        catch { }
    }
}
