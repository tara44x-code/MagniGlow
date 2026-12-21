using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    /// <summary>Hidden window that receives global hotkeys and the Explorer "TaskbarCreated" broadcast.</summary>
    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private readonly int _taskbarCreatedMsg;
        private readonly List<int> _ids = new List<int>();

        public event Action<int> Hotkey;
        public event Action TaskbarCreated;

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams { Caption = "MagniGlowHotkeys" });
            _taskbarCreatedMsg = RegisterWindowMessage("TaskbarCreated");
        }

        public bool Register(int id, int modifiers, Keys key)
        {
            if (_ids.Contains(id)) return true;
            bool ok = RegisterHotKey(Handle, id, modifiers, (int)key);
            if (ok) _ids.Add(id);
            return ok;
        }

        public void Unregister(int id)
        {
            if (!_ids.Remove(id)) return;
            UnregisterHotKey(Handle, id);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY)
            {
                Hotkey?.Invoke(m.WParam.ToInt32());
                return;
            }
            if (_taskbarCreatedMsg != 0 && m.Msg == _taskbarCreatedMsg)
                TaskbarCreated?.Invoke();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (Handle == IntPtr.Zero) return;
            foreach (int id in _ids) UnregisterHotKey(Handle, id);
            _ids.Clear();
            DestroyHandle();
        }
    }

    /// <summary>"Start with Windows" via HKCU\...\Run (no admin rights needed).</summary>
    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MagniGlow";

        public static string Command => "\"" + Application.ExecutablePath + "\" --startup";

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k?.GetValue(ValueName) != null;
            }
            catch
            {
                return false;
            }
        }

        public static bool Set(bool enabled)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return false;
                    if (enabled) k.SetValue(ValueName, Command);
                    else k.DeleteValue(ValueName, false);
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("Startup.Set failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>If the exe was moved, point the startup entry at the new location.</summary>
        public static void RefreshPath()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    var current = k?.GetValue(ValueName) as string;
                    if (current == null || string.Equals(current, Command, StringComparison.OrdinalIgnoreCase)) return;
                }
                Set(true);
            }
            catch
            {
                // not important
            }
        }
    }

    internal static class AppIcon
    {
        public static Icon Load(Size size)
        {
            try
            {
                using (var st = typeof(AppIcon).Assembly.GetManifestResourceStream("MagniGlow.ico"))
                    if (st != null) return new Icon(st, size);
            }
            catch (Exception ex)
            {
                Log.Write("Icon load failed: " + ex.Message);
            }
            try
            {
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }
    }

    internal static class Msg
    {
        public static void Show(string text, MessageBoxIcon icon = MessageBoxIcon.Information)
        {
            var opts = L.Rtl ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0;
            MessageBox.Show(text, "MagniGlow", MessageBoxButtons.OK, icon, MessageBoxDefaultButton.Button1, opts);
        }
    }
}
