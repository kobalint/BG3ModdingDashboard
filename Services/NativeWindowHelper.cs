using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BG3ModdingDashboard.Services;

public static class NativeWindowHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int attr,
        ref int attrValue,
        int attrSize);

    public static void EnableDarkTitleBar(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        void Apply(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                var useDark = 1;
                if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref useDark, sizeof(int));
                }
            }
            catch
            {
                // Non-critical visual enhancement on older Windows builds.
            }
        }

        var helper = new WindowInteropHelper(window);
        if (helper.Handle != IntPtr.Zero)
        {
            Apply(helper.Handle);
        }
        else
        {
            window.SourceInitialized += (_, _) => Apply(new WindowInteropHelper(window).Handle);
        }
    }
}
