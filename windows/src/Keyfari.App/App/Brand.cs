// SPDX-License-Identifier: GPL-3.0-only

using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Keyfari.App;

/// <summary>The application icon, made from <c>site/icon.png</c> and embedded in the program.</summary>
internal static class Brand
{
    private const string ResourceName = "Keyfari.ico";

    /// <summary>The icon at the size of the notification area. Falls back to the generic application icon.</summary>
    public static Drawing.Icon TrayIcon()
    {
        using var stream = typeof(Brand).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
        try
        {
            return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }
        catch (ArgumentException exception)
        {
            Log.Error("The embedded icon could not be read", exception);
            return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
        }
    }

    /// <summary>The largest picture in the icon, for the settings and the welcome guide.</summary>
    public static ImageSource? Image()
    {
        using var stream = typeof(Brand).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return null;
        try
        {
            var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.MaxBy(candidate => candidate.PixelWidth);
            frame?.Freeze();
            return frame;
        }
        catch (Exception exception) when (exception is FileFormatException or NotSupportedException or ArgumentException)
        {
            Log.Error("The embedded icon could not be decoded", exception);
            return null;
        }
    }
}
