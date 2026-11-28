using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using BG3ModdingDashboard.Models;

namespace BG3ModdingDashboard.Services;

public sealed record EdgeSnapResult(string Edge, double Left, double Top);

public static class ScreenBoundsHelper
{
    private const uint MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfoNative
    {
        public int cbSize;
        public RectNative rcMonitor;
        public RectNative rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out PointNative lpPoint);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PointNative pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoNative lpmi);

    public static Point GetCursorPositionDip(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        try
        {
            if (GetCursorPos(out var pt))
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                var sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                var sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                return new Point(pt.X / sx, pt.Y / sy);
            }
        }
        catch
        {
            // Fall back to center of window.
        }

        return new Point(window.Left + window.ActualWidth / 2.0, window.Top + window.ActualHeight / 2.0);
    }

    public static Rect GetMonitorWorkAreaForPointDip(Point cursorDip, Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        try
        {
            var dpi = VisualTreeHelper.GetDpi(window);
            var sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            var sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

            var pt = new PointNative
            {
                X = (int)Math.Round(cursorDip.X * sx),
                Y = (int)Math.Round(cursorDip.Y * sy),
            };
            var hMon = MonitorFromPoint(pt, MonitorDefaultToNearest);
            if (hMon != IntPtr.Zero)
            {
                var info = new MonitorInfoNative { cbSize = Marshal.SizeOf<MonitorInfoNative>() };
                if (GetMonitorInfo(hMon, ref info))
                {
                    return new Rect(
                        info.rcWork.Left / sx,
                        info.rcWork.Top / sy,
                        (info.rcWork.Right - info.rcWork.Left) / sx,
                        (info.rcWork.Bottom - info.rcWork.Top) / sy);
                }
            }
        }
        catch
        {
            // Fall back to window's monitor work area.
        }

        return GetMonitorWorkAreaDip(window);
    }

    public static Rect GetMonitorWorkAreaDip(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                var hMon = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                if (hMon != IntPtr.Zero)
                {
                    var info = new MonitorInfoNative { cbSize = Marshal.SizeOf<MonitorInfoNative>() };
                    if (GetMonitorInfo(hMon, ref info))
                    {
                        var dpi = VisualTreeHelper.GetDpi(window);
                        var sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
                        var sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

                        return new Rect(
                            info.rcWork.Left / sx,
                            info.rcWork.Top / sy,
                            (info.rcWork.Right - info.rcWork.Left) / sx,
                            (info.rcWork.Bottom - info.rcWork.Top) / sy);
                    }
                }
            }
        }
        catch
        {
            // Fall back to primary work area.
        }

        return SystemParameters.WorkArea;
    }

    public static Rect GetVirtualScreenDip()
    {
        return new Rect(
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);
    }

    public static Point ClampPositionToVisibleArea(
        double left,
        double top,
        double width,
        double height,
        Rect virtualScreen,
        Rect fallbackWorkArea)
    {
        if (double.IsNaN(left) || double.IsInfinity(left) || double.IsNaN(top) || double.IsInfinity(top))
        {
            var centeredX = fallbackWorkArea.Left + Math.Max(0, (fallbackWorkArea.Width - width) / 2.0);
            var centeredY = fallbackWorkArea.Top + Math.Max(0, (fallbackWorkArea.Height - height) / 2.0);
            return new Point(centeredX, centeredY);
        }

        var visibleW = Math.Min(width, virtualScreen.Width);
        var visibleH = Math.Min(height, virtualScreen.Height);
        var minLeft = virtualScreen.Left - Math.Max(0, width - visibleW);
        var maxLeft = Math.Max(minLeft, virtualScreen.Right - Math.Min(80, visibleW));
        var minTop = virtualScreen.Top;
        var maxTop = Math.Max(minTop, virtualScreen.Bottom - Math.Min(50, visibleH));

        return new Point(
            Math.Clamp(left, minLeft, maxLeft),
            Math.Clamp(top, minTop, maxTop));
    }

    public static EdgeSnapResult DetectEdgeSnap(
        Rect windowRect,
        Rect workArea,
        double threshold = 28.0,
        Point? cursorPos = null)
    {
        const double edgePadding = 6.0;
        const double cursorThreshold = 42.0;

        // 1. Cursor proximity check: dragging a wide dock to Left/Right edge always snaps cleanly.
        if (cursorPos.HasValue)
        {
            var c = cursorPos.Value;
            var cLeft = Math.Max(0, c.X - workArea.Left);
            var cRight = Math.Max(0, workArea.Right - c.X);
            var cTop = Math.Max(0, c.Y - workArea.Top);
            var cBottom = Math.Max(0, workArea.Bottom - c.Y);

            var cursorCandidates = new (string Edge, double Distance)[]
            {
                (DockEdges.Left, cLeft),
                (DockEdges.Right, cRight),
                (DockEdges.Top, cTop),
                (DockEdges.Bottom, cBottom),
            };

            var bestCursorEdge = DockEdges.None;
            var bestCursorDist = double.MaxValue;
            foreach (var (edge, dist) in cursorCandidates)
            {
                if (dist <= cursorThreshold && dist < bestCursorDist)
                {
                    bestCursorDist = dist;
                    bestCursorEdge = edge;
                }
            }

            if (bestCursorEdge != DockEdges.None)
            {
                return ComputeEdgeCoordinates(
                    bestCursorEdge,
                    windowRect.Width,
                    windowRect.Height,
                    workArea,
                    windowRect.Left,
                    windowRect.Top,
                    edgePadding);
            }
        }

        // 2. Signed overhang edge proximity check.
        var bestEdge = DockEdges.None;
        var bestDist = double.MaxValue;

        void ConsiderEdge(string edge, double signedGap)
        {
            if (signedGap <= threshold)
            {
                var effective = Math.Max(0, signedGap);
                if (effective < bestDist)
                {
                    bestDist = effective;
                    bestEdge = edge;
                }
            }
        }

        ConsiderEdge(DockEdges.Left, windowRect.Left - workArea.Left);
        ConsiderEdge(DockEdges.Right, workArea.Right - windowRect.Right);
        ConsiderEdge(DockEdges.Top, windowRect.Top - workArea.Top);
        ConsiderEdge(DockEdges.Bottom, workArea.Bottom - windowRect.Bottom);

        if (bestEdge == DockEdges.None)
        {
            return new EdgeSnapResult(DockEdges.None, windowRect.Left, windowRect.Top);
        }

        return ComputeEdgeCoordinates(
            bestEdge,
            windowRect.Width,
            windowRect.Height,
            workArea,
            windowRect.Left,
            windowRect.Top,
            edgePadding);
    }

    public static Point ComputeDockedPosition(
        string edge,
        double width,
        double height,
        Rect workArea,
        double? preferredLeft,
        double? preferredTop)
    {
        var normalized = DockEdges.Normalize(edge);
        if (normalized == DockEdges.None)
        {
            var fallbackLeft = preferredLeft ?? workArea.Left + Math.Max(0, (workArea.Width - width) / 2.0);
            var fallbackTop = preferredTop ?? workArea.Top + 12.0;
            return ClampPositionToVisibleArea(fallbackLeft, fallbackTop, width, height, workArea, workArea);
        }

        var result = ComputeEdgeCoordinates(
            normalized,
            width,
            height,
            workArea,
            preferredLeft ?? workArea.Left + Math.Max(0, (workArea.Width - width) / 2.0),
            preferredTop ?? workArea.Top + Math.Max(0, (workArea.Height - height) / 2.0),
            edgePadding: 6.0);
        return new Point(result.Left, result.Top);
    }

    private static EdgeSnapResult ComputeEdgeCoordinates(
        string edge,
        double width,
        double height,
        Rect workArea,
        double preferredLeft,
        double preferredTop,
        double edgePadding)
    {
        var maxLeft = Math.Max(workArea.Left + edgePadding, workArea.Right - width - edgePadding);
        var maxTop = Math.Max(workArea.Top + edgePadding, workArea.Bottom - height - edgePadding);
        var clampedLeft = Math.Clamp(preferredLeft, workArea.Left + edgePadding, maxLeft);
        var clampedTop = Math.Clamp(preferredTop, workArea.Top + edgePadding, maxTop);

        return edge switch
        {
            DockEdges.Left => new EdgeSnapResult(DockEdges.Left, workArea.Left + edgePadding, clampedTop),
            DockEdges.Right => new EdgeSnapResult(DockEdges.Right, Math.Max(workArea.Left + edgePadding, workArea.Right - width - edgePadding), clampedTop),
            DockEdges.Top => new EdgeSnapResult(DockEdges.Top, clampedLeft, workArea.Top + edgePadding),
            DockEdges.Bottom => new EdgeSnapResult(DockEdges.Bottom, clampedLeft, Math.Max(workArea.Top + edgePadding, workArea.Bottom - height - edgePadding)),
            _ => new EdgeSnapResult(DockEdges.None, clampedLeft, clampedTop),
        };
    }
}
