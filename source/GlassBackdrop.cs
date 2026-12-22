using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OriginsPackInstaller
{
    // Exposes the native Acrylic frame around the opaque, readable wizard content.
    internal static class GlassBackdrop
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmIsCompositionEnabled([MarshalAs(UnmanagedType.Bool)] out bool enabled);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        public static bool Apply(System.Windows.Window window)
        {
            if (SystemInformation.HighContrast) return false;
            try
            {
                bool composition;
                if (DwmIsCompositionEnabled(out composition) < 0 || !composition) return false;
                int acrylic = 3;
                if (DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 38, ref acrylic, sizeof(int)) < 0) return false;
                var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                if (DwmExtendFrameIntoClientArea(new System.Windows.Interop.WindowInteropHelper(window).Handle, ref margins) < 0)
                {
                    int disabled = 1;
                    DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 38, ref disabled, sizeof(int));
                    return false;
                }
                int defaultCaption = unchecked((int)0xffffffff);
                DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 35, ref defaultCaption, sizeof(int));
                var source = System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(window).Handle); source.CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
                window.Background = System.Windows.Media.Brushes.Transparent;
                return true;
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }
}
