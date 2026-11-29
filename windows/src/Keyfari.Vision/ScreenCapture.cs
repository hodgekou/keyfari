// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Vision;

/// <summary>
/// Pixels of one part of the screen, in 32-bit BGRA rows from the top down, with every alpha byte opaque.
/// <see cref="Source"/> is the whole-pixel screen rectangle they show; the image is smaller than it
/// when it had to be scaled down.
/// </summary>
internal sealed record CapturedImage(byte[] Pixels, int Width, int Height, Rect Source);

/// <summary>Copies part of the screen with GDI, into memory only.</summary>
internal static unsafe class ScreenCapture
{
    /// <summary>
    /// The part of <paramref name="region"/> that lies on the virtual screen, at most
    /// <paramref name="maxDimension"/> pixels on its longer side. Null when nothing could be captured.
    /// </summary>
    public static CapturedImage? Capture(Rect region, int maxDimension)
    {
        if (!double.IsFinite(region.X) || !double.IsFinite(region.Y) || !double.IsFinite(region.Width) || !double.IsFinite(region.Height))
        {
            return null;
        }
        if (maxDimension <= 0) return null;

        // Screen coordinates and the screen DC share the same origin, the top-left of the primary display,
        // and in a per-monitor DPI aware process both count physical pixels.
        var virtualLeft = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_XVIRTUALSCREEN);
        var virtualTop = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_YVIRTUALSCREEN);
        var virtualWidth = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXVIRTUALSCREEN);
        var virtualHeight = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYVIRTUALSCREEN);
        if (virtualWidth <= 0 || virtualHeight <= 0) return null;

        // Whole pixels that cover the region, clipped to the screen so nothing outside it is read.
        var left = (int)Math.Max(Math.Floor(region.MinX), virtualLeft);
        var top = (int)Math.Max(Math.Floor(region.MinY), virtualTop);
        var right = (int)Math.Min(Math.Ceiling(region.MaxX), (double)virtualLeft + virtualWidth);
        var bottom = (int)Math.Min(Math.Ceiling(region.MaxY), (double)virtualTop + virtualHeight);
        var width = right - left;
        var height = bottom - top;
        if (width <= 0 || height <= 0) return null;

        // The recognizer refuses images above its limit, so a larger region is scaled down to fit.
        var factor = Math.Min(1.0, (double)maxDimension / Math.Max(width, height));
        var targetWidth = Math.Max(1, (int)Math.Floor(width * factor));
        var targetHeight = Math.Max(1, (int)Math.Floor(height * factor));

        var screen = PInvoke.GetDC(HWND.Null);
        if (screen.IsNull) return null;
        try
        {
            using var full = DibSurface.Create(screen, width, height);
            if (full is null) return null;
            // CAPTUREBLT includes layered windows, which many modern applications draw into.
            if (!PInvoke.BitBlt(full.Dc, 0, 0, width, height, screen, left, top, ROP_CODE.SRCCOPY | ROP_CODE.CAPTUREBLT))
            {
                return null;
            }

            if (targetWidth == width && targetHeight == height)
            {
                return new CapturedImage(full.CopyOpaque(), width, height, new Rect(left, top, width, height));
            }

            using var small = DibSurface.Create(screen, targetWidth, targetHeight);
            if (small is null) return null;
            // HALFTONE averages the pixels it drops, which keeps thin strokes of text legible.
            _ = PInvoke.SetStretchBltMode(small.Dc, STRETCH_BLT_MODE.HALFTONE);
            _ = PInvoke.SetBrushOrgEx(small.Dc, 0, 0);
            if (!PInvoke.StretchBlt(small.Dc, 0, 0, targetWidth, targetHeight, full.Dc, 0, 0, width, height, ROP_CODE.SRCCOPY))
            {
                return null;
            }
            return new CapturedImage(small.CopyOpaque(), targetWidth, targetHeight, new Rect(left, top, width, height));
        }
        finally
        {
            _ = PInvoke.ReleaseDC(HWND.Null, screen);
        }
    }

    /// <summary>A top-down 32-bit DIB section selected into a memory DC.</summary>
    private sealed class DibSurface : IDisposable
    {
        private readonly HBITMAP bitmap;
        private readonly HGDIOBJ previous;
        private readonly byte* bits;
        private readonly int width;
        private readonly int height;

        private DibSurface(HDC dc, HBITMAP bitmap, HGDIOBJ previous, byte* bits, int width, int height)
        {
            Dc = dc;
            this.bitmap = bitmap;
            this.previous = previous;
            this.bits = bits;
            this.width = width;
            this.height = height;
        }

        public HDC Dc { get; }

        public static DibSurface? Create(HDC screen, int width, int height)
        {
            // Rows of 32-bit pixels are always DWORD aligned, so the stride is exactly width * 4.
            if ((long)width * height * 4 > int.MaxValue) return null;
            var dc = PInvoke.CreateCompatibleDC(screen);
            if (dc.IsNull) return null;
            var info = new BITMAPINFO();
            info.bmiHeader.biSize = (uint)sizeof(BITMAPINFOHEADER);
            info.bmiHeader.biWidth = width;
            // A negative height makes the rows run from the top down, as SoftwareBitmap expects them.
            info.bmiHeader.biHeight = -height;
            info.bmiHeader.biPlanes = 1;
            info.bmiHeader.biBitCount = 32;
            info.bmiHeader.biCompression = 0; // BI_RGB
            void* bits = null;
            var bitmap = PInvoke.CreateDIBSection(dc, &info, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
            if (bitmap.IsNull || bits is null)
            {
                if (!bitmap.IsNull) PInvoke.DeleteObject(new HGDIOBJ(bitmap.Value));
                PInvoke.DeleteDC(dc);
                return null;
            }
            var previous = PInvoke.SelectObject(dc, new HGDIOBJ(bitmap.Value));
            return new DibSurface(dc, bitmap, previous, (byte*)bits, width, height);
        }

        /// <summary>
        /// The pixels as a managed array. GDI leaves the alpha byte undefined, usually zero, and a
        /// premultiplied bitmap with zero alpha would read as transparent black, so every pixel is made opaque.
        /// </summary>
        public byte[] CopyOpaque()
        {
            // GDI may batch drawing calls; the bits are only complete once they are flushed.
            PInvoke.GdiFlush();
            var length = width * height * 4;
            var pixels = new byte[length];
            new ReadOnlySpan<byte>(bits, length).CopyTo(pixels);
            for (var index = 3; index < length; index += 4) pixels[index] = 0xFF;
            return pixels;
        }

        public void Dispose()
        {
            PInvoke.SelectObject(Dc, previous);
            PInvoke.DeleteObject(new HGDIOBJ(bitmap.Value));
            PInvoke.DeleteDC(Dc);
        }
    }
}
