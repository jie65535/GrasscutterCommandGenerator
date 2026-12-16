using System;
using System.Runtime.InteropServices;

namespace GrasscutterTools.Utils
{
    internal static class HighDPIUtil
    {
        public static void SetDpiAwareness()
        {
            // A manifest or a Windows compatibility override may already have set this.
            try
            {
                const int perMonitor = 2;
                const int alreadyConfigured = unchecked((int)0x80070005);
                int result = SetProcessDpiAwareness(perMonitor);
                if (result == 0 || result == alreadyConfigured) return;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                // Older versions of Windows have only the system-wide API.
            }
            SetProcessDPIAware();
        }

        [DllImport("shcore.dll")]
        private static extern int SetProcessDpiAwareness(int value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();
    }
}
