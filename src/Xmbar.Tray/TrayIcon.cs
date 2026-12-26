using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>Notification-area icon (Shell_NotifyIcon v4). Touches the shell only when something changed.</summary>
sealed unsafe class TrayIcon(nint hwnd)
{
    public const uint CallbackMessage = WM_APP + 1;

    nint _hicon;
    (int Size, bool Light, bool Dim) _drawn;
    string _tip = "";
    bool _dim = true;

    public void Update(string tip, bool dim)
    {
        var sameIcon = dim == _dim && !IconStale(dim);
        if (sameIcon && tip == _tip) return;
        (_tip, _dim) = (tip, dim);
        Send(NIM_MODIFY, NIF_ICON | NIF_TIP | NIF_SHOWTIP);
    }

    public void Add()
    {
        Send(NIM_ADD, NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Send(NIM_SETVERSION, 0);
    }

    public void Remove() => Send(NIM_DELETE, 0);

    /// <summary>Redraws after a theme or DPI change.</summary>
    public void Redraw() => Update(_tip, _dim);

    public bool Contains(POINT p)
    {
        var id = new NOTIFYICONIDENTIFIER { cbSize = sizeof(NOTIFYICONIDENTIFIER), hWnd = hwnd, uID = 1 };
        return Shell_NotifyIconGetRect(id, out var r) == 0 && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
    }

    void Send(uint message, uint flags)
    {
        if ((flags & NIF_ICON) != 0 && IconStale(_dim)) Render();
        var data = new NOTIFYICONDATA
        {
            cbSize = sizeof(NOTIFYICONDATA), hWnd = hwnd, uID = 1, uFlags = flags,
            uCallbackMessage = CallbackMessage, hIcon = _hicon, uVersionOrTimeout = 4,
        };
        _tip.AsSpan(0, Math.Min(_tip.Length, 127)).CopyTo(new Span<char>(data.szTip, 128));
        Shell_NotifyIcon(message, ref data);
    }

    (int, bool, bool) Wanted(bool dim)
    {
        var dpi = GetDpiForWindow(hwnd);
        var light = 0;
        var size = 4;
        RegGetValue(HKCU, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0x10, 0, &light, ref size);
        return (GetSystemMetricsForDpi(SM_CXSMICON, dpi == 0 ? 96 : dpi), light == 1, dim);
    }

    bool IconStale(bool dim) => _hicon == 0 || Wanted(dim) != _drawn;

    /// <summary>Headphone glyph from Segoe Fluent Icons, in the taskbar's foreground colour.</summary>
    void Render()
    {
        _drawn = Wanted(_dim);
        var (size, light, dim) = _drawn;
        var dc = CreateCompatibleDC(0);
        var info = new BITMAPINFO { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        var bmp = CreateDIBSection(dc, info, 0, out var bits, 0, 0);
        var oldBmp = SelectObject(dc, bmp);
        var font = CreateFont(-(int)Math.Round(size * 0.78), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4 /* ANTIALIASED */, 0, "Segoe Fluent Icons");
        var oldFont = SelectObject(dc, font);
        SetTextColor(dc, 0xFFFFFF);
        SetBkMode(dc, 1);
        var glyph = '\uE7F6';
        var rect = new RECT { Right = size, Bottom = size };
        DrawText(dc, &glyph, 1, ref rect, 0x1 | 0x4 | 0x20 | 0x100 /* CENTER VCENTER SINGLELINE NOCLIP */);
        GdiFlush();

        // White-on-black coverage becomes (straight) alpha.
        var rgb = light ? 0x1C1C1Eu : 0xF5F5F7u;
        var alpha = dim ? 110u : 255u;
        for (var i = 0; i < size * size; i++) bits[i] = ((bits[i] & 0xFF) * alpha / 255) << 24 | rgb;

        SelectObject(dc, oldFont);
        SelectObject(dc, oldBmp);
        var zeros = stackalloc byte[(size + 15) / 16 * 2 * size];
        var mask = CreateBitmap(size, size, 1, 1, (nint)zeros);
        var old = _hicon;
        _hicon = CreateIconIndirect(new ICONINFO { fIcon = 1, hbmMask = mask, hbmColor = bmp });
        DeleteObject(mask);
        DeleteObject(bmp);
        DeleteObject(font);
        DeleteDC(dc);
        if (old != 0) DestroyIcon(old);
    }
}
