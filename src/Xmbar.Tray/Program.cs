using Windows.Win32;
using Xmbar.Tray;

using var onlyOne = new Mutex(initiallyOwned: true, @"Local\xmbar", out var isFirst);
if (!isFirst)
{
    return;
}

using var app = new TrayApp();
while (PInvoke.GetMessage(out var message, default, 0, 0) > 0)
{
    PInvoke.DispatchMessage(message);
}
