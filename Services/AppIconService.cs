using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BG3ModdingDashboard.Models;

namespace BG3ModdingDashboard.Services;

public static class AppIconService
{
    private const uint ShgfiIcon = 0x000000100;
    private const uint ShgfiLargeIcon = 0x000000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfoW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int PrivateExtractIconsW(
        string lpszFile,
        int nIconIndex,
        int cxIcon,
        int cyIcon,
        IntPtr[] phicon,
        uint[] piconid,
        uint nIcons,
        uint flags);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfoW(
        string pszPath,
        uint dwFileAttributes,
        out ShFileInfoW psfi,
        uint cbFileInfo,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly ConcurrentDictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static string ResolveEffectiveIconMode(CardConfig card, string globalIconStyle)
    {
        ArgumentNullException.ThrowIfNull(card);

        var normalizedGlobal = GlobalIconStyles.Normalize(globalIconStyle);
        var hasCustomIcon = !string.IsNullOrWhiteSpace(card.CustomIconPath);

        if (normalizedGlobal == GlobalIconStyles.Original &&
            (card.Type is CardTypes.App or CardTypes.SplitApp || hasCustomIcon))
        {
            return IconModes.AppOriginal;
        }

        if (normalizedGlobal == GlobalIconStyles.Themed &&
            (card.Type is CardTypes.App or CardTypes.SplitApp || hasCustomIcon))
        {
            return IconModes.AppThemed;
        }

        return IconModes.Normalize(card.IconMode);
    }

    public static string? GetPrimaryIconSourcePath(CardConfig card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (!string.IsNullOrWhiteSpace(card.CustomIconPath))
        {
            return card.CustomIconPath;
        }

        return card.Type switch
        {
            CardTypes.App or CardTypes.Folder => card.Path,
            CardTypes.SplitApp => !string.IsNullOrWhiteSpace(card.Left?.Path) ? card.Left.Path : card.Right?.Path,
            _ => null,
        };
    }

    public static BitmapSource? ResolveCardIconBitmap(CardConfig card, string globalIconStyle, out string effectiveMode)
    {
        effectiveMode = ResolveEffectiveIconMode(card, globalIconStyle);
        if (effectiveMode == IconModes.Vector)
        {
            return null;
        }

        var sourcePath = GetPrimaryIconSourcePath(card);
        return ResolveIconForPreview(sourcePath, effectiveMode, card.AccentColor);
    }

    public static BitmapSource? ResolveIconForPreview(string? rawSourcePath, string iconMode, string? accentHex)
    {
        var normalizedMode = IconModes.Normalize(iconMode);
        if (normalizedMode == IconModes.Vector || string.IsNullOrWhiteSpace(rawSourcePath))
        {
            return null;
        }

        var resolved = LauncherService.ResolveLocalPath(rawSourcePath);
        if (string.IsNullOrEmpty(resolved) || resolved.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            return null;
        }

        long writeTicks = 0;
        try
        {
            writeTicks = File.Exists(resolved)
                ? File.GetLastWriteTimeUtc(resolved).Ticks
                : Directory.GetLastWriteTimeUtc(resolved).Ticks;
        }
        catch
        {
            // Ignore metadata errors.
        }

        var accent = ParseColorSafe(accentHex);
        var cacheKey = $"{resolved}|{writeTicks}|{normalizedMode}|{accent.R:X2}{accent.G:X2}{accent.B:X2}";

        return Cache.GetOrAdd(cacheKey, _ =>
        {
            var rawBitmap = ExtractBitmapFromPath(resolved);
            if (rawBitmap is null)
            {
                return null;
            }

            if (normalizedMode == IconModes.AppThemed)
            {
                return ApplyThemeTint(rawBitmap, accent);
            }

            return rawBitmap;
        });
    }

    public static BitmapSource? ExtractBitmapFromPath(string resolvedPath)
    {
        if (string.IsNullOrWhiteSpace(resolvedPath))
        {
            return null;
        }

        var ext = Path.GetExtension(resolvedPath);
        if (File.Exists(resolvedPath) &&
            (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
             ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
             ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
             ext.Equals(".bmp", StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(Path.GetFullPath(resolvedPath), UriKind.Absolute);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.DecodePixelWidth = 64;
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch
            {
                // Fall back to Win32 shell icon extraction.
            }
        }

        if (File.Exists(resolvedPath))
        {
            foreach (var size in new[] { 64, 48, 32 })
            {
                var hIcons = new IntPtr[1];
                var iconIds = new uint[1];
                try
                {
                    var count = PrivateExtractIconsW(resolvedPath, 0, size, size, hIcons, iconIds, 1, 0);
                    if (count > 0 && hIcons[0] != IntPtr.Zero)
                    {
                        return ConvertHIconToFrozenBitmap(hIcons[0]);
                    }
                }
                catch
                {
                    // Try next size / fallback.
                }
                finally
                {
                    if (hIcons[0] != IntPtr.Zero)
                    {
                        DestroyIcon(hIcons[0]);
                    }
                }
            }
        }

        if (File.Exists(resolvedPath) || Directory.Exists(resolvedPath))
        {
            var shfi = new ShFileInfoW();
            try
            {
                var res = SHGetFileInfoW(
                    resolvedPath,
                    0,
                    out shfi,
                    (uint)Marshal.SizeOf<ShFileInfoW>(),
                    ShgfiIcon | ShgfiLargeIcon);
                if (res != IntPtr.Zero && shfi.hIcon != IntPtr.Zero)
                {
                    return ConvertHIconToFrozenBitmap(shfi.hIcon);
                }
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shfi.hIcon != IntPtr.Zero)
                {
                    DestroyIcon(shfi.hIcon);
                }
            }
        }

        return null;
    }

    private static BitmapSource? ConvertHIconToFrozenBitmap(IntPtr hIcon)
    {
        if (hIcon == IntPtr.Zero)
        {
            return null;
        }

        var bmp = Imaging.CreateBitmapSourceFromHIcon(
            hIcon,
            Int32Rect.Empty,
            BitmapSizeOptions.FromEmptyOptions());
        bmp.Freeze();
        return bmp;
    }

    public static BitmapSource ApplyThemeTint(BitmapSource source, Color accentColor)
    {
        ArgumentNullException.ThrowIfNull(source);

        var bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        var width = bgra.PixelWidth;
        var height = bgra.PixelHeight;
        if (width <= 0 || height <= 0)
        {
            return source;
        }

        var stride = width * 4;
        var pixels = new byte[height * stride];
        bgra.CopyPixels(pixels, stride, 0);

        var minLum = 1.0;
        var maxLum = 0.0;
        var hasVisible = false;

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha <= 20) continue;

            var lum = (0.299 * pixels[i + 2] + 0.587 * pixels[i + 1] + 0.114 * pixels[i]) / 255.0;
            if (lum < minLum) minLum = lum;
            if (lum > maxLum) maxLum = lum;
            hasVisible = true;
        }

        var range = hasVisible ? maxLum - minLum : 0.0;

        var shadowR = accentColor.R * 0.24;
        var shadowG = accentColor.G * 0.24;
        var shadowB = accentColor.B * 0.24;

        var hiR = Math.Min(255.0, accentColor.R + 82.0);
        var hiG = Math.Min(255.0, accentColor.G + 82.0);
        var hiB = Math.Min(255.0, accentColor.B + 82.0);

        for (var i = 0; i < pixels.Length; i += 4)
        {
            var alpha = pixels[i + 3];
            if (alpha == 0) continue;

            var rawLum = (0.299 * pixels[i + 2] + 0.587 * pixels[i + 1] + 0.114 * pixels[i]) / 255.0;
            var stretched = range > 0.08
                ? Math.Clamp((rawLum - minLum) / range, 0.0, 1.0)
                : rawLum;
            var t = 0.65 * stretched + 0.35 * rawLum;

            double r, g, b;
            if (t <= 0.55)
            {
                var k = t / 0.55;
                r = shadowR + (accentColor.R - shadowR) * k;
                g = shadowG + (accentColor.G - shadowG) * k;
                b = shadowB + (accentColor.B - shadowB) * k;
            }
            else
            {
                var k = (t - 0.55) / 0.45;
                r = accentColor.R + (hiR - accentColor.R) * k;
                g = accentColor.G + (hiG - accentColor.G) * k;
                b = accentColor.B + (hiB - accentColor.B) * k;
            }

            pixels[i] = (byte)Math.Clamp(Math.Round(b), 0, 255);
            pixels[i + 1] = (byte)Math.Clamp(Math.Round(g), 0, 255);
            pixels[i + 2] = (byte)Math.Clamp(Math.Round(r), 0, 255);
        }

        var result = BitmapSource.Create(
            width,
            height,
            bgra.DpiX > 0 ? bgra.DpiX : 96,
            bgra.DpiY > 0 ? bgra.DpiY : 96,
            PixelFormats.Bgra32,
            null,
            pixels,
            stride);
        result.Freeze();
        return result;
    }

    private static Color ParseColorSafe(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                return (Color)ColorConverter.ConvertFromString(hex);
            }
        }
        catch
        {
            // Default to RPG gold.
        }
        return Color.FromRgb(0xD4, 0xA8, 0x53);
    }
}
