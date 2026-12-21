using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    /// <summary>Runs the app from the notification area: tray icon, menu, hotkeys and the lens.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private const int HK_TOGGLE = 1, HK_ZIN = 2, HK_ZIN2 = 3, HK_ZOUT = 4, HK_ZOUT2 = 5,
            HK_BIGGER = 6, HK_SMALLER = 7, HK_MODE = 8, HK_PIN = 9, HK_AREA = 10, HK_INVERT = 11;

        internal static readonly double[] ZoomSteps =
            { 1.25, 1.5, 1.75, 2, 2.5, 3, 3.5, 4, 5, 6, 7, 8, 10, 12, 14, 16 };

        private readonly Settings _s;
        private readonly LensForm _lens;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly HotkeyWindow _hk;
        private readonly Timer _saveTimer;
        private readonly Icon _smallIcon, _bigIcon;
        private SettingsForm _settingsForm;
        private bool _exiting;

        public TrayApp(Settings settings)
        {
            _s = settings;
            L.Code = _s.Language;
            _smallIcon = AppIcon.Load(SystemInformation.SmallIconSize);
            _bigIcon = AppIcon.Load(new Size(32, 32));

            _menu = new ContextMenuStrip();
            _menu.Opening += (o, e) => BuildMenu();
            BuildMenu();

            _tray = new NotifyIcon { Icon = _smallIcon, ContextMenuStrip = _menu, Visible = true };
            _tray.MouseDoubleClick += (o, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            UpdateTrayText();

            _lens = new LensForm(_s) { Icon = _bigIcon };
            _lens.MenuRequested += (o, e) => _menu.Show(Cursor.Position);
            _lens.PinToggleRequested += (o, e) => TogglePin();
            _lens.BoundsCommitted += (o, e) => ScheduleSave();
            _lens.WheelZoom += d => { if (d > 0) ZoomIn(); else ZoomOut(); };

            _saveTimer = new Timer { Interval = 700 };
            _saveTimer.Tick += (o, e) => { _saveTimer.Stop(); _s.Save(); };

            _hk = new HotkeyWindow();
            _hk.Hotkey += OnHotkey;
            _hk.TaskbarCreated += () => { _tray.Visible = false; _tray.Visible = true; };
            RegisterHotkeys();

            Startup.RefreshPath();
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Application.ApplicationExit += (o, e) => _s.Save();

            if (_s.LensVisible) _lens.ShowLens();

            if (_s.FirstRun)
            {
                _s.FirstRun = false;
                _s.Save();
                _tray.ShowBalloonTip(7000, "MagniGlow", L.T("Running"), ToolTipIcon.Info);
            }
        }

        // ------------------------------------------------------------------ hotkeys

        private void RegisterHotkeys()
        {
            const int M = MOD_CONTROL | MOD_ALT;
            var failed = new List<string>();

            if (!_hk.Register(HK_TOGGLE, M | MOD_NOREPEAT, Keys.M)) failed.Add("Ctrl+Alt+M");
            // "|" (not "||") so both key variants are always tried.
            if (!(_hk.Register(HK_ZIN, M, Keys.Oemplus) | _hk.Register(HK_ZIN2, M, Keys.Add))) failed.Add("Ctrl+Alt++");
            if (!(_hk.Register(HK_ZOUT, M, Keys.OemMinus) | _hk.Register(HK_ZOUT2, M, Keys.Subtract))) failed.Add("Ctrl+Alt+-");
            if (!_hk.Register(HK_BIGGER, M, Keys.PageUp)) failed.Add("Ctrl+Alt+PageUp");
            if (!_hk.Register(HK_SMALLER, M, Keys.PageDown)) failed.Add("Ctrl+Alt+PageDown");
            if (!_hk.Register(HK_MODE, M | MOD_NOREPEAT, Keys.F)) failed.Add("Ctrl+Alt+F");
            if (!_hk.Register(HK_PIN, M | MOD_NOREPEAT, Keys.P)) failed.Add("Ctrl+Alt+P");
            if (!_hk.Register(HK_AREA, M | MOD_NOREPEAT, Keys.A)) failed.Add("Ctrl+Alt+A");
            if (!_hk.Register(HK_INVERT, M | MOD_NOREPEAT, Keys.I)) failed.Add("Ctrl+Alt+I");

            if (failed.Count > 0)
                _tray.ShowBalloonTip(7000, "MagniGlow", L.T("HotkeyFail") + string.Join("  ", failed), ToolTipIcon.Warning);
        }

        private void OnHotkey(int id)
        {
            switch (id)
            {
                case HK_TOGGLE: ToggleVisible(); break;
                case HK_ZIN: case HK_ZIN2: ZoomIn(); break;
                case HK_ZOUT: case HK_ZOUT2: ZoomOut(); break;
                case HK_BIGGER: ResizeLens(1.15); break;
                case HK_SMALLER: ResizeLens(1 / 1.15); break;
                case HK_MODE: ToggleMode(); break;
                case HK_PIN: TogglePin(); break;
                case HK_AREA: _lens.ToggleAreaLock(); break;
                case HK_INVERT: ToggleInvert(); break;
            }
        }

        // ------------------------------------------------------------------ actions

        public void Apply()
        {
            _s.Clamp();
            L.Code = _s.Language;
            _lens.ApplySettings(_s);
            UpdateTrayText();
            ScheduleSave();
        }

        private void ScheduleSave()
        {
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void ToggleVisible()
        {
            _s.LensVisible = !_s.LensVisible;
            if (_s.LensVisible) _lens.ShowLens();
            else _lens.HideLens();
            ScheduleSave();
        }

        private void SetMode(LensMode mode)
        {
            _s.Mode = mode;
            if (mode == LensMode.Follow) _s.Pinned = false;
            Apply();
        }

        private void ToggleMode() => SetMode(_s.Mode == LensMode.Follow ? LensMode.Fixed : LensMode.Follow);

        private void TogglePin()
        {
            if (_s.Mode != LensMode.Fixed)
            {
                _s.Mode = LensMode.Fixed;
                _s.Pinned = true;
            }
            else
            {
                _s.Pinned = !_s.Pinned;
            }
            Apply();
        }

        internal static double NextZoom(double current, bool up)
        {
            if (up)
            {
                foreach (double z in ZoomSteps) if (z > current + 1e-6) return z;
                return Settings.MaxZoom;
            }
            for (int i = ZoomSteps.Length - 1; i >= 0; i--) if (ZoomSteps[i] < current - 1e-6) return ZoomSteps[i];
            return Settings.MinZoom;
        }

        private void ZoomIn()
        {
            _s.Zoom = NextZoom(_s.Zoom, true);
            UpdateTrayText();
            ScheduleSave();
        }

        private void ZoomOut()
        {
            _s.Zoom = NextZoom(_s.Zoom, false);
            UpdateTrayText();
            ScheduleSave();
        }

        private void ResizeLens(double factor)
        {
            _s.Width = (int)Math.Round(_s.Width * factor);
            _s.Height = (int)Math.Round(_s.Height * factor);
            Apply();
        }

        private void ToggleInvert()
        {
            switch (_s.Colors)
            {
                case ColorMode.Normal: _s.Colors = ColorMode.Inverted; break;
                case ColorMode.Inverted: _s.Colors = ColorMode.Normal; break;
                case ColorMode.Grayscale: _s.Colors = ColorMode.InvertedGray; break;
                default: _s.Colors = ColorMode.Grayscale; break;
            }
            Apply();
        }

        private void ToggleStartup()
        {
            if (!Startup.Set(!Startup.IsEnabled())) Msg.Show(L.T("StartupFail"), MessageBoxIcon.Warning);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            if (_exiting || !_lens.IsHandleCreated) return;
            _lens.BeginInvoke((Action)(() => { if (!_exiting) _lens.ApplySettings(_s); }));
        }

        private void UpdateTrayText()
        {
            string text = "MagniGlow  " + _s.Zoom.ToString("0.##") + "x";
            _tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        // ------------------------------------------------------------------ settings window

        private void OpenSettings(Point? location = null)
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                if (_settingsForm.WindowState == FormWindowState.Minimized) _settingsForm.WindowState = FormWindowState.Normal;
                _settingsForm.Activate();
                return;
            }
            var form = new SettingsForm(_s, _bigIcon, Apply, ReopenSettings);
            if (location.HasValue)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = location.Value;
            }
            form.FormClosed += (o, e) => { if (_settingsForm == form) _settingsForm = null; };
            _settingsForm = form;
            form.Show();
            form.Activate();
        }

        /// <summary>Rebuilds the settings window (after a language change or reset).</summary>
        private void ReopenSettings()
        {
            var f = _settingsForm;
            if (f == null || f.IsDisposed) return;
            f.BeginInvoke((Action)(() =>
            {
                var loc = f.Location;
                f.Close();
                BuildMenu();
                OpenSettings(loc);
            }));
        }

        // ------------------------------------------------------------------ menu

        private void BuildMenu()
        {
            var old = _menu.Items.Cast<ToolStripItem>().ToList();
            _menu.SuspendLayout();
            _menu.Items.Clear();
            foreach (var it in old) it.Dispose();

            _menu.RightToLeft = L.Rtl ? RightToLeft.Yes : RightToLeft.No;
            bool isFixed = _s.Mode == LensMode.Fixed;

            var show = Item(L.T("ShowHide"), ToggleVisible, _s.LensVisible, "Ctrl+Alt+M");
            show.Font = new Font(show.Font, FontStyle.Bold);
            _menu.Items.Add(show);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(L.T("FollowMouse"), () => SetMode(LensMode.Follow), !isFixed, "Ctrl+Alt+F"));
            _menu.Items.Add(Item(L.T("Fixed"), () => SetMode(LensMode.Fixed), isFixed));
            _menu.Items.Add(Item(L.T("Pin"), TogglePin, isFixed && _s.Pinned, "Ctrl+Alt+P"));
            _menu.Items.Add(Item(L.T("LockArea"), () => _lens.ToggleAreaLock(), _lens != null && _lens.AreaLocked, "Ctrl+Alt+A"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(new ToolStripMenuItem(L.T("Zoom") + ": " + _s.Zoom.ToString("0.##") + "x") { Enabled = false });
            _menu.Items.Add(Item(L.T("ZoomIn"), ZoomIn, false, "Ctrl+Alt++"));
            _menu.Items.Add(Item(L.T("ZoomOut"), ZoomOut, false, "Ctrl+Alt+-"));
            _menu.Items.Add(Item(L.T("Invert"), ToggleInvert,
                _s.Colors == ColorMode.Inverted || _s.Colors == ColorMode.InvertedGray, "Ctrl+Alt+I"));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(L.T("Settings"), () => OpenSettings()));
            _menu.Items.Add(Item(L.T("Startup"), ToggleStartup, Startup.IsEnabled()));
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(L.T("Exit"), ExitApp));
            _menu.ResumeLayout();
        }

        private static ToolStripMenuItem Item(string text, Action action, bool isChecked = false, string keys = null)
        {
            var item = new ToolStripMenuItem(text) { Checked = isChecked };
            if (keys != null) item.ShortcutKeyDisplayString = keys;
            item.Click += (o, e) => action();
            return item;
        }

        // ------------------------------------------------------------------ exit

        private void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _saveTimer.Stop();
            _s.Save();
            _hk.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.Close();
            _lens.HideLens();
            _lens.Close();
            _lens.Dispose();
            ExitThread();
        }
    }
}
