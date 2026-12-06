// Deck - every Windows API call the app makes, in one place.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace Deck
{
    static class Native
    {
        // ---------- windows ----------
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        public const int SW_RESTORE = 9;
        public const uint WM_CLOSE = 0x0010;
        public const uint EM_SETCUEBANNER = 0x1501;

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PostMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr wParam, string lParam);
        // Registers a font held in memory with GDI, for this process only.
        [DllImport("gdi32.dll")] public static extern IntPtr AddFontMemResourceEx(IntPtr font, uint size, IntPtr reserved, ref uint count);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool DeleteFileW(string path);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontIndirectW([In, MarshalAs(UnmanagedType.LPStruct)] LOGFONT font);
        [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
        const uint WM_SETFONT = 0x0030;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class LOGFONT
        {
            public int lfHeight, lfWidth, lfEscapement, lfOrientation, lfWeight;
            public byte lfItalic, lfUnderline, lfStrikeOut, lfCharSet, lfOutPrecision, lfClipPrecision, lfQuality, lfPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string lfFaceName;
        }

        // Makes a native text box draw its text in greyscale like the rest of Deck (see Canvas).
        // The font handle lives as long as the app; there are only a handful of text boxes.
        public static void UseGreyscaleFont(System.Windows.Forms.TextBox box)
        {
            try
            {
                LOGFONT lf = new LOGFONT();
                box.Font.ToLogFont(lf);
                lf.lfQuality = 4;   // ANTIALIASED_QUALITY: smooth edges without ClearType's colours
                IntPtr font = CreateFontIndirectW(lf);
                if (font != IntPtr.Zero) SendMessageW(box.Handle, WM_SETFONT, font, (IntPtr)1);
            }
            catch { }
        }

        // Rounded corners and a border in the theme's colour for a borderless popup (Windows 11).
        // False on Windows 10, where the popup stays square and draws its own border.
        public static bool RoundPopup(IntPtr hwnd, Color border)
        {
            try
            {
                int round = 2, colour = ColorTranslator.ToWin32(border);
                if (DwmSetWindowAttribute(hwnd, 33, ref round, 4) != 0) return false;
                DwmSetWindowAttribute(hwnd, 34, ref colour, 4);
                return true;
            }
            catch { return false; }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        // Title bar in the theme's colours (Windows 11), or at least dark/light (Windows 10).
        public static void StyleTitleBar(IntPtr hwnd, bool dark, Color background, Color text)
        {
            try
            {
                int on = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
                int caption = ColorTranslator.ToWin32(background), fore = ColorTranslator.ToWin32(text);
                DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
                DwmSetWindowAttribute(hwnd, 36, ref fore, 4);
            }
            catch { }
        }

        public static void StyleScrollBars(IntPtr hwnd, bool dark)
        {
            try { SetWindowTheme(hwnd, dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }

        // ---------- processes ----------
        public const uint PROCESS_TERMINATE = 0x0001;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint SYNCHRONIZE = 0x00100000;
        public const uint WAIT_OBJECT_0 = 0;

        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool TerminateProcess(IntPtr process, uint exitCode);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);

        // ---------- Windows Credential Manager ----------
        public const uint CRED_TYPE_GENERIC = 1;
        public const uint CRED_PERSIST_LOCAL_MACHINE = 2;
        public const int ERROR_NOT_FOUND = 1168;

        [StructLayout(LayoutKind.Sequential)]
        public struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public IntPtr TargetName;
            public IntPtr Comment;
            public long LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public IntPtr TargetAlias;
            public IntPtr UserName;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CredReadW(string target, uint type, uint flags, out IntPtr credential);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CredWriteW(ref CREDENTIAL credential, uint flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CredDeleteW(string target, uint type, uint flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool CredEnumerateW(string filter, uint flags, out uint count, out IntPtr credentials);
        [DllImport("advapi32.dll")] public static extern void CredFree(IntPtr buffer);
    }
}
