// Deck - "Start with Windows".
//
// Windows keeps two records per startup app, both under the current user's registry:
//   ...\CurrentVersion\Run                           the command to run at logon
//   ...\CurrentVersion\Explorer\StartupApproved\Run  the on/off choice (what Task Manager > Startup apps edits)
//
// Lag Monitor wrote only the first one. On this PC Explorer launched every app that had an
// "enabled" approval record and never launched Lag Monitor, which had none. So Deck writes both,
// and repairs them at every launch (moved exe, missing approval record).
using System;
using Microsoft.Win32;

namespace Deck
{
    enum StartupState { Off, On, DisabledInWindows }

    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string Name = "Deck";

        // Passed by the Run command, so the app knows Windows started it and stays in the tray.
        public const string Argument = "--startup";

        static string Command(string exe) { return "\"" + exe + "\" " + Argument; }

        public static StartupState State()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (run == null || run.GetValue(Name) == null) return StartupState.Off;
                }
                return IsDisabledInWindows() ? StartupState.DisabledInWindows : StartupState.On;
            }
            catch { return StartupState.Off; }
        }

        // The approval record's first byte is even when enabled (02) and odd when disabled (03).
        static bool IsDisabledInWindows()
        {
            using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                byte[] record = approved == null ? null : approved.GetValue(Name) as byte[];
                return record != null && record.Length > 0 && (record[0] & 1) == 1;
            }
        }

        static bool HasApproval()
        {
            using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                return approved != null && approved.GetValue(Name) is byte[];
            }
        }

        static void WriteApproval()
        {
            using (RegistryKey approved = Registry.CurrentUser.CreateSubKey(ApprovedKey))
            {
                approved.SetValue(Name, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
            }
        }

        // The user switched it on in Deck: write the command and mark it enabled, even if it was
        // switched off in Windows' own startup settings before.
        public static void Enable(string exe)
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKey)) run.SetValue(Name, Command(exe));
                WriteApproval();
            }
            catch (Exception ex) { Log.Error("startup enable", ex); }
        }

        public static void Disable()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (run != null) run.DeleteValue(Name, false);
                }
                using (RegistryKey approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                {
                    if (approved != null) approved.DeleteValue(Name, false);
                }
            }
            catch (Exception ex) { Log.Error("startup disable", ex); }
        }

        // Removes the startup entry only if it starts exe (used when uninstalling, so another
        // copy's entry is left alone).
        public static void Disable(string exe)
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    if (run == null || !string.Equals(run.GetValue(Name) as string, Command(exe), StringComparison.OrdinalIgnoreCase)) return;
                }
                Disable();
            }
            catch (Exception ex) { Log.Error("startup disable", ex); }
        }

        // At every launch: when startup is on, make sure the command points at this exe and has an
        // approval record. A choice made in Windows' startup settings (disabled) is left alone.
        public static void Repair(string exe)
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (run == null || run.GetValue(Name) == null) return;
                    if (!string.Equals(run.GetValue(Name) as string, Command(exe), StringComparison.OrdinalIgnoreCase)) run.SetValue(Name, Command(exe));
                }
                if (!HasApproval()) WriteApproval();
            }
            catch (Exception ex) { Log.Error("startup repair", ex); }
        }
    }
}
