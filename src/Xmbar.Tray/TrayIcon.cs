using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>Notification-area icon (Shell_NotifyIcon v4). Touches the shell only when something changed.</summary>
sealed unsafe class TrayIcon(nint hwnd)
{
    public const uint CallbackMessage = WM_APP + 1;

    /// <summary>Icon level that draws the whole icon dimmed.</summary>
    public const int Disconnected = -1;

    nint _hicon;
    (int Size, bool Light, int Level) _drawn;
    string _tip = "";
    int _level = Disconnected;

    /// <param name="level">Battery percentage, or <see cref="Disconnected"/>.</param>
    public void Update(string tip, int level)
    {
        if (tip == _tip && level == _level && !IconStale()) return;
        (_tip, _level) = (tip, level);
        Send(NIM_MODIFY, NIF_ICON | NIF_TIP | NIF_SHOWTIP);
    }

    public void Add()
    {
        Send(NIM_ADD, NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Send(NIM_SETVERSION, 0);
    }

    public void Remove() => Send(NIM_DELETE, 0);

    /// <summary>Redraws after a theme or DPI change.</summary>
    public void Redraw() => Update(_tip, _level);

    public bool Contains(POINT p)
    {
        var id = new NOTIFYICONIDENTIFIER { cbSize = sizeof(NOTIFYICONIDENTIFIER), hWnd = hwnd, uID = 1 };
        return Shell_NotifyIconGetRect(id, out var r) == 0 && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    }

    void Send(uint message, uint flags)
    {
        if ((flags & NIF_ICON) != 0 && IconStale()) Render();
        var data = new NOTIFYICONDATA
        {
            cbSize = sizeof(NOTIFYICONDATA), hWnd = hwnd, uID = 1, uFlags = flags,
            uCallbackMessage = CallbackMessage, hIcon = _hicon, uVersionOrTimeout = 4,
        };
        _tip.AsSpan(0, Math.Min(_tip.Length, 127)).CopyTo(new Span<char>(data.szTip, 128));
        Shell_NotifyIcon(message, ref data);
    }

    (int, bool, int) Wanted()
    {
        var dpi = GetDpiForWindow(hwnd);
        var light = 0;
        var size = 4;
        RegGetValue(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0x10, 0, &light, ref size);
        return (GetSystemMetricsForDpi(SM_CXSMICON, dpi == 0 ? 96 : dpi), light == 1, _level);
    }

    bool IconStale() => _hicon == 0 || Wanted() != _drawn;

    void Render()
    {
        _drawn = Wanted();
        var old = _hicon;
        _hicon = Draw(_drawn.Size, _drawn.Light, _drawn.Level);
        if (old != 0) DestroyIcon(old);
    }

    /// <summary>
    /// Headphones whose band is the battery gauge, filling left to right. Laid out in whole
    /// pixels at each size so the straight edges stay sharp.
    /// </summary>
    internal static nint Draw(int size, bool light, int level)
    {
        const double track = 0.32, dimmed = 0.43;
        static int Px(double v) => (int)Math.Floor(v + 0.5);

        var margin = Px(size * 0.08);
        var band = Px(size * 0.12);
        var cupWidth = Px(size * 0.21);
        if (((cupWidth - band) & 1) != 0) cupWidth++; // the band sits centred on the cup
        var cupHeight = Px(size * 0.325);
        var gap = Px(size / 16.0);

        double middle = size / 2.0, half = band / 2.0, cupRadius = cupWidth / 2.0;
        var radius = middle - margin - cupRadius;
        var top = (int)((size - (radius + band + gap + cupHeight)) / 2);
        var centre = top + half + radius;
        var cupTop = centre + half + gap;

        // Inside a pill: within its radius of the segment down the middle.
        bool Cup(double x, double y)
        {
            if (x > middle) x = size - x;
            var dx = x - (margin + cupRadius);
            var dy = y - Math.Clamp(y, cupTop + cupRadius, cupTop + cupHeight - cupRadius);
            return dx * dx + dy * dy <= cupRadius * cupRadius;
        }

        // Inside the band up to a share of its length, with round ends.
        bool Band(double x, double y, double share)
        {
            double dx = x - middle, dy = centre - y;
            var angle = Math.Atan2(dy, -dx); // 0 at the left end, pi at the right
            if (angle < -Math.PI / 2) angle += 2 * Math.PI;
            angle = Math.Clamp(angle, 0, Math.PI * share);
            dx += radius * Math.Cos(angle);
            dy -= radius * Math.Sin(angle);
            return dx * dx + dy * dy <= half * half;
        }

        var info = new BITMAPINFO { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        var bmp = CreateDIBSection(0, info, 0, out var bits, 0, 0);
        if (bmp == 0) return 0;
        var rgb = light ? 0x1C1C1Eu : 0xF5F5F7u;
        var share = level == Disconnected ? 1 : level / 100.0;
        const int samples = 8;
        for (var py = 0; py < size; py++)
            for (var px = 0; px < size; px++)
            {
                double sum = 0;
                for (var sy = 0; sy < samples; sy++)
                    for (var sx = 0; sx < samples; sx++)
                    {
                        double x = px + (sx + 0.5) / samples, y = py + (sy + 0.5) / samples;
                        if (Cup(x, y) || (share > 0 && Band(x, y, share))) sum += 1;
                        else if (Band(x, y, 1)) sum += track;
                    }
                var alpha = sum / (samples * samples) * (level == Disconnected ? dimmed : 1);
                bits[py * size + px] = (uint)Math.Round(alpha * 255) << 24 | rgb;
            }

        var zeros = stackalloc byte[(size + 15) / 16 * 2 * size];
        var mask = CreateBitmap(size, size, 1, 1, (nint)zeros);
        var icon = CreateIconIndirect(new ICONINFO { fIcon = 1, hbmMask = mask, hbmColor = bmp });
        DeleteObject(mask);
        DeleteObject(bmp);
        return icon;
    }
}
