using Windows.Win32;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xmbar.Tray;

/// <summary>
/// Headphones whose band is the battery gauge, filling from left to right. Laid out in whole
/// pixels at each size, so that the straight edges stay sharp.
/// </summary>
/// <param name="Size">In pixels.</param>
/// <param name="IsOnLight">Whether it goes on a light taskbar.</param>
/// <param name="Level">The battery; null draws the whole icon dimmed.</param>
internal sealed record HeadphonesIcon(int Size, bool IsOnLight, int? Level)
{
    private const uint Dark = 0x1c1c1e;
    private const uint Light = 0xf5f5f7;
    private const double DimmedOpacity = 0.43;
    private const double EmptyBandOpacity = 0.32;
    private const int Samples = 8; // each way, per pixel

    public unsafe HICON Create()
    {
        var header = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = Size,
            biHeight = -Size, // top row first
            biPlanes = 1,
            biBitCount = 32,
        };
        void* bits;
        var color = PInvoke.CreateDIBSection(
            default,
            (BITMAPINFO*)&header,
            DIB_USAGE.DIB_RGB_COLORS,
            &bits,
            default,
            0
        );
        if (color.IsNull)
        {
            return default;
        }

        Render().CopyTo(new Span<uint>(bits, Size * Size));

        // The transparency is in the colors, but an icon must have a mask as well. Its rows take whole words.
        var nothingMasked = new byte[(Size + 15) / 16 * 2 * Size];
        fixed (byte* maskBits = nothingMasked)
        {
            var mask = PInvoke.CreateBitmap(Size, Size, 1, 1, maskBits);
            var info = new ICONINFO
            {
                fIcon = true,
                hbmMask = mask,
                hbmColor = color,
            };
            var icon = PInvoke.CreateIconIndirect(&info);
            PInvoke.DeleteObject(mask);
            PInvoke.DeleteObject(color);
            return icon;
        }
    }

    /// <summary>The pixels, row by row, as opacity and color: 0xAARRGGBB.</summary>
    internal uint[] Render()
    {
        var shape = new Shape(Size);
        var filled = (Level ?? 100) / 100.0;
        var opacity = Level is null ? DimmedOpacity : 1;
        var color = IsOnLight ? Dark : Light;

        var pixels = new uint[Size * Size];
        for (var i = 0; i < pixels.Length; i++)
        {
            var covered = Cover(shape, i % Size, i / Size, filled) * opacity;
            pixels[i] = (uint)Math.Round(covered * 255) << 24 | color;
        }

        return pixels;
    }

    /// <summary>How much of a pixel is drawn, from 0 to 1, by sampling points in it.</summary>
    private static double Cover(in Shape shape, int left, int top, double filled)
    {
        double sum = 0;
        for (var i = 0; i < Samples * Samples; i++)
        {
            var x = left + ((i % Samples + 0.5) / Samples);
            var y = top + ((i / Samples + 0.5) / Samples);
            if (shape.IsInCup(x, y) || (filled > 0 && shape.IsInBand(x, y, filled)))
            {
                sum += 1;
            }
            else if (shape.IsInBand(x, y, 1))
            {
                sum += EmptyBandOpacity;
            }
        }

        return sum / (Samples * Samples);
    }

    /// <summary>Where the band and the cups are, for a size.</summary>
    private readonly struct Shape
    {
        private readonly double _size;
        private readonly double _middle;
        private readonly double _bandRadius; // to the middle of its thickness
        private readonly double _bandHalf; // of its thickness
        private readonly double _bandCenter; // of its circle, from the top
        private readonly double _cupLeft; // the middle of the left cup
        private readonly double _cupRadius;
        private readonly double _cupTop;
        private readonly double _cupHeight;

        public Shape(int size)
        {
            var margin = Pixels(size * 0.08);
            var band = Pixels(size * 0.12);
            var cupWidth = Pixels(size * 0.21);
            cupWidth += (cupWidth - band) & 1; // so that the band sits centred on the cup
            var gap = Pixels(size / 16.0);

            _size = size;
            _middle = size / 2.0;
            _cupHeight = Pixels(size * 0.325);
            _cupRadius = cupWidth / 2.0;
            _cupLeft = margin + _cupRadius;
            _bandHalf = band / 2.0;
            _bandRadius = _middle - _cupLeft;
            var top = (int)((size - (_bandRadius + band + gap + _cupHeight)) / 2);
            _bandCenter = top + _bandHalf + _bandRadius;
            _cupTop = _bandCenter + _bandHalf + gap;
        }

        /// <summary>A cup is a pill: everything within its radius of a line down its middle.</summary>
        public bool IsInCup(double x, double y)
        {
            var dx = Math.Min(x, _size - x) - _cupLeft; // both are the same, mirrored
            var dy = y - Math.Clamp(y, _cupTop + _cupRadius, _cupTop + _cupHeight - _cupRadius);
            return (dx * dx) + (dy * dy) <= _cupRadius * _cupRadius;
        }

        /// <summary>The band is a half circle with round ends, here up to a share of its length.</summary>
        public bool IsInBand(double x, double y, double share)
        {
            var dx = x - _middle;
            var dy = _bandCenter - y;
            var angle = Math.Atan2(dy, -dx); // 0 at the left end, pi at the right one
            if (angle < -Math.PI / 2)
            {
                angle += 2 * Math.PI;
            }

            var (sin, cos) = Math.SinCos(Math.Clamp(angle, 0, Math.PI * share));
            dx += _bandRadius * cos;
            dy -= _bandRadius * sin;
            return (dx * dx) + (dy * dy) <= _bandHalf * _bandHalf;
        }

        private static int Pixels(double length) => (int)Math.Floor(length + 0.5);
    }
}
