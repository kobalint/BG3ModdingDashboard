using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;

namespace BG3ModdingDashboard.Services;

public static class ClipboardHelper
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;
    private const uint GmemZeroInit = 0x0040;
    private const int ErrorAccessDenied = 5;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GlobalFree(IntPtr hMem);

    internal static byte[] EncodeUtf16ClipboardBytes(string? text)
    {
        var content = text ?? string.Empty;
        return Encoding.Unicode.GetBytes(content + "\0");
    }

    public static bool TrySetText(string? text, IntPtr ownerHwnd = default) =>
        TrySetText(text, ownerHwnd, out _);

    public static bool TrySetText(string? text, IntPtr ownerHwnd, out int lastWin32Error)
    {
        var content = text ?? string.Empty;
        var bytes = EncodeUtf16ClipboardBytes(content);
        lastWin32Error = 0;

        for (var attempt = 0; attempt < 15; attempt++)
        {
            if (OpenClipboard(ownerHwnd))
            {
                var hGlobal = IntPtr.Zero;
                var transferredToOs = false;
                try
                {
                    if (!EmptyClipboard())
                    {
                        lastWin32Error = Marshal.GetLastWin32Error();
                        continue;
                    }

                    hGlobal = GlobalAlloc(GmemMoveable | GmemZeroInit, (UIntPtr)bytes.Length);
                    if (hGlobal == IntPtr.Zero)
                    {
                        lastWin32Error = Marshal.GetLastWin32Error();
                        continue;
                    }

                    var targetPtr = GlobalLock(hGlobal);
                    if (targetPtr == IntPtr.Zero)
                    {
                        lastWin32Error = Marshal.GetLastWin32Error();
                        continue;
                    }

                    try
                    {
                        Marshal.Copy(bytes, 0, targetPtr, bytes.Length);
                    }
                    finally
                    {
                        GlobalUnlock(hGlobal);
                    }

                    if (SetClipboardData(CfUnicodeText, hGlobal) != IntPtr.Zero)
                    {
                        transferredToOs = true;
                        lastWin32Error = 0;
                        return true;
                    }

                    lastWin32Error = Marshal.GetLastWin32Error();
                    if (lastWin32Error == ErrorAccessDenied)
                    {
                        break;
                    }
                }
                finally
                {
                    if (!transferredToOs && hGlobal != IntPtr.Zero)
                    {
                        GlobalFree(hGlobal);
                    }
                    CloseClipboard();
                }
            }
            else
            {
                lastWin32Error = Marshal.GetLastWin32Error();
            }

            Thread.Sleep(20);
        }

        try
        {
            Clipboard.SetText(content);
            return true;
        }
        catch
        {
            try
            {
                Clipboard.SetDataObject(content, false);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public static string? TryGetText(IntPtr ownerHwnd = default)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (OpenClipboard(ownerHwnd))
            {
                try
                {
                    var handle = GetClipboardData(CfUnicodeText);
                    if (handle == IntPtr.Zero)
                    {
                        return null;
                    }

                    var ptr = GlobalLock(handle);
                    if (ptr == IntPtr.Zero)
                    {
                        return null;
                    }

                    try
                    {
                        return Marshal.PtrToStringUni(ptr);
                    }
                    finally
                    {
                        GlobalUnlock(handle);
                    }
                }
                finally
                {
                    CloseClipboard();
                }
            }

            Thread.Sleep(15);
        }

        return null;
    }
}
