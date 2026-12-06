// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// The few things asked of Windows directly: flashing the window's taskbar
// button when a message arrives and the window is not in front (it flashes
// until the window is brought forward); a dark title bar, to go with the
// dark band under it; and the grey words in an empty box that say what to
// type there. Each is a nicety: where Windows cannot do it, nothing happens.

using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenGD77Companion
{
    internal static class NativeMethods
    {
        private const uint FLASHW_ALL = 3;         // the caption and the taskbar button
        private const uint FLASHW_TIMERNOFG = 12;  // until the window comes to the front

        [StructLayout(LayoutKind.Sequential)]
        private struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FlashWindowEx(ref FLASHWINFO info);

        public static void Flash(Form form)
        {
            if (form == null || !form.IsHandleCreated)
            {
                return;
            }
            var info = new FLASHWINFO
            {
                cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO)),
                hwnd = form.Handle,
                dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG,
                uCount = uint.MaxValue,
                dwTimeout = 0,
            };
            try
            {
                FlashWindowEx(ref info);
            }
            catch (Exception)
            {
                // No such call on this system: the sound has said it.
            }
        }

        // ------------------------------------------------------------------
        // The title bar

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;  // Windows 10 before version 2004
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_CAPTION_COLOR = 35;                // Windows 11
        private const int DWMWA_TEXT_COLOR = 36;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // Windows 10 (from version 1809) draws the title bar dark when asked;
        // Windows 11 can give it the very colour of the band. Older ones
        // keep their own title bar.
        public static void DarkTitleBar(Form form)
        {
            if (form == null || !form.IsHandleCreated || Environment.OSVersion.Platform != PlatformID.Win32NT ||
                Environment.OSVersion.Version.Major < 10)
            {
                return;
            }
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref on, sizeof(int));
                }
                // A colour here is red in the low byte, then green, then blue.
                System.Drawing.Color ink = Theme.Ink;
                int caption = ink.R | (ink.G << 8) | (ink.B << 16);
                int text = 0x00FFFFFF;
                DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
                DwmSetWindowAttribute(form.Handle, DWMWA_TEXT_COLOR, ref text, sizeof(int));
            }
            catch (Exception)
            {
                // Not there on this Windows: the title bar stays as it is.
            }
        }

        // ------------------------------------------------------------------
        // The words in an empty box

        private const int EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, string lParam);

        public static void SetCue(TextBox box, string text)
        {
            if (box == null || !box.IsHandleCreated || Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return;
            }
            try
            {
                SendMessage(box.Handle, EM_SETCUEBANNER, IntPtr.Zero, text ?? "");
            }
            catch (Exception)
            {
                // The box works without it.
            }
        }
    }
}
