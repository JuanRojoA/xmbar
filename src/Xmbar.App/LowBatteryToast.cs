using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Xmbar.App;

/// <summary>
/// A real app notification rather than a tray balloon: with Do Not Disturb on, Windows keeps it
/// in the notification centre, where a balloon is simply lost.
/// </summary>
static class LowBatteryToast
{
    const string AppId = "xmbar";
    static ToastNotification? _toast; // kept alive for the click

    public static void Show(string device, int level, Action clicked)
    {
        try
        {
            // Without a package, this is where Windows finds the name and icon.
            using (var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}"))
            {
                key.SetValue("DisplayName", "xmbar");
                key.SetValue("IconUri", Path.Combine(AppContext.BaseDirectory, "Assets", "xmbar.png"));
            }
            var xml = new XmlDocument();
            xml.LoadXml("<toast><visual><binding template=\"ToastGeneric\"><text/><text/></binding></visual></toast>");
            var lines = xml.GetElementsByTagName("text");
            lines[0].InnerText = $"{device} battery low";
            lines[1].InnerText = $"{level}% left";
            _toast = new ToastNotification(xml) { Tag = "battery", ExpirationTime = DateTimeOffset.Now.AddHours(12) };
            _toast.Activated += (_, _) => clicked();
            ToastNotificationManager.CreateToastNotifier(AppId).Show(_toast);
        }
        catch (Exception ex) { App.Log($"notification: {ex.Message}"); }
    }
}