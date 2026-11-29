using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Basalt.Common;

/// <summary>
/// 所有窗口共用的显示策略：按窗口当前所在监视器的工作区裁剪尺寸与位置（含 DPI 缩放），
/// 并在 Show 之后置前激活，避免窗口超出屏幕或被资源管理器遮挡。
/// </summary>
public static class WindowPlacement
{
    public static void FitAndActivate(Window window)
    {
        try { Fit(window); } catch { /* 无监视器 / 无窗口句柄时保持原样 */ }

        // Show() 之后 Loaded 先触发，但前台焦点常晚一拍；排到空闲再激活。
        window.Dispatcher.BeginInvoke(new Action(() =>
        {
            try { if (window.IsLoaded) { window.Activate(); window.Focus(); } }
            catch { /* 激活失败不影响使用 */ }
        }), DispatcherPriority.ApplicationIdle);
    }

    private static void Fit(Window window)
    {
        Rect area = WorkArea(window);
        if (area.Width <= 0 || area.Height <= 0) return;

        double maxW = Math.Max(window.MinWidth, area.Width - 16);
        double maxH = Math.Max(window.MinHeight, area.Height - 16);
        if (window.MaxWidth > maxW || double.IsPositiveInfinity(window.MaxWidth))
            window.MaxWidth = maxW;
        if (window.MaxHeight > maxH || double.IsPositiveInfinity(window.MaxHeight))
            window.MaxHeight = maxH;
        window.UpdateLayout();

        double w = double.IsNaN(window.Width) ? window.ActualWidth : Math.Min(window.Width, maxW);
        double h = double.IsNaN(window.Height) ? window.ActualHeight : Math.Min(window.Height, maxH);
        if (w <= 0 || h <= 0 || double.IsNaN(window.Left) || double.IsNaN(window.Top)) return;

        const double margin = 8;
        double left = Math.Min(Math.Max(window.Left, area.Left + margin), area.Right - w - margin);
        double top = Math.Min(Math.Max(window.Top, area.Top + margin), area.Bottom - h - margin);
        if (left >= area.Left && top >= area.Top)
        {
            window.Left = left;
            window.Top = top;
        }
    }

    /// <summary>取窗口所在监视器的工作区，换算为 WPF 设备无关像素。</summary>
    private static Rect WorkArea(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            return SystemParameters.WorkArea;

        double d = VisualTreeHelper.GetDpi(window).PixelsPerDip;
        if (d <= 0) d = 1;
        return new Rect(info.Work.Left / d, info.Work.Top / d,
            (info.Work.Right - info.Work.Left) / d,
            (info.Work.Bottom - info.Work.Top) / d);
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT Monitor;
        public RECT Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
