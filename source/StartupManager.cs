using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace PinClock
{
    /// <summary>
    /// Manages the per-user Windows startup entry under HKCU\...\Run.
    /// Uses the native registry API so it also works from restricted/zone-marked
    /// launcher locations where .NET's RegistryKey permission checks can fail.
    /// </summary>
    internal static class StartupManager
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "PinClock";
        private const uint KEY_QUERY_VALUE = 0x0001;
        private const uint KEY_SET_VALUE = 0x0002;
        private const uint KEY_WOW64_64KEY = 0x0100;
        private const uint REG_SZ = 1;
        private static readonly IntPtr HKEY_CURRENT_USER = new IntPtr(unchecked((int)0x80000001));

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegOpenKeyEx(IntPtr hKey, string subKey, uint options, uint samDesired, out IntPtr result);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegSetValueEx(IntPtr hKey, string valueName, uint reserved, uint type, byte[] data, uint dataSize);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegDeleteValue(IntPtr hKey, string valueName);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegQueryValueEx(IntPtr hKey, string valueName, IntPtr reserved, out uint type, IntPtr data, ref uint dataSize);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr hKey);

        private static uint ViewFlag
        {
            get { return IntPtr.Size == 8 ? KEY_WOW64_64KEY : 0; }
        }

        public static bool IsEnabled()
        {
            IntPtr key;
            int rc = RegOpenKeyEx(HKEY_CURRENT_USER, RunKeyPath, 0, KEY_QUERY_VALUE | ViewFlag, out key);
            if (rc != 0) return false;
            try
            {
                uint type;
                uint size = 0;
                rc = RegQueryValueEx(key, ValueName, IntPtr.Zero, out type, IntPtr.Zero, ref size);
                return rc == 0;
            }
            finally
            {
                RegCloseKey(key);
            }
        }

        public static void SetEnabled(bool enabled)
        {
            IntPtr key;
            int rc = RegOpenKeyEx(HKEY_CURRENT_USER, RunKeyPath, 0, KEY_SET_VALUE | ViewFlag, out key);
            if (rc != 0) return;
            try
            {
                if (enabled)
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    string value = "\"" + exe + "\" --startup";
                    byte[] data = Encoding.Unicode.GetBytes(value + "\0");
                    RegSetValueEx(key, ValueName, 0, REG_SZ, data, (uint)data.Length);
                }
                else
                {
                    RegDeleteValue(key, ValueName);
                }
            }
            finally
            {
                RegCloseKey(key);
            }
        }
    }
}
