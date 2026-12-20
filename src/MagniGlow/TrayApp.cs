using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MagniGlow.UI;
using Microsoft.Win32;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    internal sealed class LensPreset
    {
        public readonly string Key;
        public readonly LensShape Shape;
        public readonly int Width, Height;

        public LensPreset(string key, LensShape shape, int width, int height)
        {
            Key = key;
            Shape = shape;
            Width = width;
            Height = height;
        }
    }

    /// <summary>Runs the app from the notification area: tray icon, menu, hotkeys, the lens and its bubble.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private const int HK_TOGGLE = 1, HK_ZIN = 2, HK_ZIN2 = 3, HK_ZOUT = 4, HK_ZOUT2 = 5,
            HK_BIGGER = 6, HK_SMALLER = 7, HK_MODE = 8, HK_PIN = 9, HK_AREA = 10, HK_INVERT = 11,
            HK_RESIZE = 12, HK_WIDER = 13, HK_NARROWER = 14, HK_TALLER = 15, HK_SHORTER = 16, HK_ESC = 17;

        internal static readonly double[] ZoomSteps =
            { 1.25, 1.5, 1.75, 2, 2.5, 3, 3.5, 4, 5, 6, 7, 8, 10, 12, 14, 16 };

        internal static readonly LensPreset[] Presets =
        {
            new LensPreset("PresetText", LensShape.Strip, 640, 110),
            new LensPreset("PresetNumber", LensShape.Pill, 360, 110),
            new LensPreset("PresetParagraph", LensShape.Rounded, 720, 300),
            new LensPreset("PresetCircle", LensShape.Circle, 320, 320),
            new LensPreset("PresetSquare", LensShape.Square, 300, 300)
        };

        private static int _lastTab;

        private readonly Settings _s;
        private readonly bool _testMode;
        private readonly LensForm _lens;
        private readonly OsdForm _osd;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly HotkeyWindow _hk;
        private readonly Timer _saveTimer;
        private readonly Icon _smallIcon, _bigIcon;
        private SettingsForm _settingsForm;
        private bool _exiting;

        public TrayApp(Settings settings, bool testMode = false)
        {
            _s = settings;
            _testMode = testMode;
            L.Code = _s.Language;
            _smallIcon = AppIcon.Load(SystemInformation.SmallIconSize);
            _bigIcon = AppIcon.Load(new Size(32, 32));

            _menu = new ContextMenuStrip
            {
                Renderer = new NeonMenuRenderer(),
                Font = Neon.F(9.5f),
                ShowImageMargin = true,
                Padding = new Padding(2, 4, 2, 4)
            };
            _menu.Opening += (o, e) => BuildMenu();
            BuildMenu();

            _tray = new NotifyIcon { Icon = _smallIcon, ContextMenuStrip = _menu, Visible = true };
            _tray.MouseDoubleClick += (o, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            UpdateTrayText();

            _osd = new OsdForm();
            _lens = new LensForm(_s) { Icon = _bigIcon };
            _lens.MenuRequested += (o, e) => _menu.Show(Cursor.Position);
            _lens.PinToggleRequested += (o, e) => TogglePin();
            _lens.ResizeModeExitRequested += (o, e) => SetResizeMode(false);
            _lens.UserChangingBounds += (o, e) => OnLensBoundsChanging();
            _lens.BoundsCommitted += (o, e) => { ScheduleSave(); SyncSettingsForm(); };
            _lens.WheelZoom += d => { if (d > 0) ZoomIn(); else ZoomOut(); };

            _saveTimer = new Timer { Interval = 700 };
            _saveTimer.Tick += (o, e) => { _saveTimer.Stop(); _s.Save(); };

            _hk = new HotkeyWindow();
            _hk.Hotkey += OnHotkey;
            _hk.TaskbarCreated += () => { _tray.Visible = false; _tray.Visible = true; };
            if (!testMode)
            {
                RegisterHotkeys();
                Startup.RefreshPath();
            }

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            Application.ApplicationExit += (o, e) => { if (!_testMode) _s.Save(); };

            if (_s.LensVisible) ShowLens();

            if (_s.FirstRun && !testMode)
            {
                _s.FirstRun = false;
                _s.Save();
                _tray.ShowBalloonTip(7000, "MagniGlow", L.T("Running"), ToolTipIcon.Info);
            }
        }

        internal LensForm Lens => _lens;
        internal OsdForm OsdWindow => _osd;
        internal ContextMenuStrip Menu => _menu;
        internal SettingsForm SettingsWindow => _settingsForm;

        private void ShowLens()
        {
            _lens.ShowLens();
            _lens.ExcludeWindow(_osd.Handle);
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
            if (!_hk.Register(HK_RESIZE, M | MOD_NOREPEAT, Keys.R)) failed.Add("Ctrl+Alt+R");

            // Some graphics drivers use Ctrl+Alt+arrows to rotate the screen: fall back to Ctrl+Alt+Shift+arrows.
            bool arrows = _hk.Register(HK_WIDER, M, Keys.Right) & _hk.Register(HK_NARROWER, M, Keys.Left) &
                          _hk.Register(HK_TALLER, M, Keys.Up) & _hk.Register(HK_SHORTER, M, Keys.Down);
            if (!arrows)
            {
                const int MS = M | MOD_SHIFT;
                _hk.Register(HK_WIDER + 100, MS, Keys.Right);
                _hk.Register(HK_NARROWER + 100, MS, Keys.Left);
                _hk.Register(HK_TALLER + 100, MS, Keys.Up);
                _hk.Register(HK_SHORTER + 100, MS, Keys.Down);
                failed.Add("Ctrl+Alt+Arrows → Ctrl+Alt+Shift+Arrows");
            }

            if (failed.Count > 0)
                _tray.ShowBalloonTip(7000, "MagniGlow", L.T("HotkeyFail") + string.Join("  ", failed), ToolTipIcon.Warning);
        }

        private void OnHotkey(int id)
        {
            if (id > 100) id -= 100;
            switch (id)
            {
                case HK_TOGGLE: ToggleVisible(); break;
                case HK_ZIN: case HK_ZIN2: ZoomIn(); break;
                case HK_ZOUT: case HK_ZOUT2: ZoomOut(); break;
                case HK_BIGGER: ResizeLens(1.15); break;
                case HK_SMALLER: ResizeLens(1 / 1.15); break;
                case HK_MODE: ToggleMode(); break;
                case HK_PIN: TogglePin(); break;
                case HK_AREA: ToggleArea(); break;
                case HK_INVERT: ToggleInvert(); break;
                case HK_RESIZE: SetResizeMode(!_lens.InResizeMode); break;
                case HK_WIDER: AdjustWidth(1); break;
                case HK_NARROWER: AdjustWidth(-1); break;
                case HK_TALLER: AdjustHeight(1); break;
                case HK_SHORTER: AdjustHeight(-1); break;
                case HK_ESC: SetResizeMode(false); break;
            }
        }

        // ------------------------------------------------------------------ actions

        /// <summary>Applies settings changed from the settings window.</summary>
        public void Apply()
        {
            _s.Clamp();
            L.Code = _s.Language;
            _lens.ApplySettings(_s);
            UpdateTrayText();
            ScheduleSave();
        }

        /// <summary>Applies settings changed by a hotkey or the menu, and refreshes the settings window.</summary>
        private void ApplyAndSync()
        {
            Apply();
            SyncSettingsForm();
        }

        private void SyncSettingsForm()
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.SyncFromSettings();
        }

        private void ScheduleSave()
        {
            if (_testMode) return;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void Osd(string title, string sub = null, int ms = 1300)
        {
            Rectangle anchor = _lens.Visible ? _lens.Bounds : new Rectangle(Cursor.Position, new Size(1, 1));
            _osd.ShowAt(title, sub, anchor, ms);
            if (_lens.IsHandleCreated) _lens.ExcludeWindow(_osd.Handle);
        }

        private string SizeText() =>
            _s.Width + " × " + (Settings.IsSquare(_s.Shape) ? _s.Width : _s.Height);

        private void ToggleVisible()
        {
            _s.LensVisible = !_s.LensVisible;
            if (_s.LensVisible) ShowLens();
            else
            {
                SetResizeMode(false);
                _lens.HideLens();
                _osd.HideNow();
            }
            ScheduleSave();
            SyncSettingsForm();
        }

        private void SetMode(LensMode mode)
        {
            _s.Mode = mode;
            if (mode == LensMode.Follow) _s.Pinned = false;
            ApplyAndSync();
            Osd(L.T(mode == LensMode.Follow ? "FollowMouse" : "Fixed"));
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
            ApplyAndSync();
            Osd(L.T(_s.Pinned ? "OsdPinned" : "OsdUnpinned"));
        }

        private void ToggleArea()
        {
            bool locked = _lens.ToggleAreaLock();
            Osd(L.T(locked ? "OsdAreaLocked" : "OsdAreaFree"));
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
            AfterZoom();
        }

        private void ZoomOut()
        {
            _s.Zoom = NextZoom(_s.Zoom, false);
            AfterZoom();
        }

        private void AfterZoom()
        {
            UpdateTrayText();
            ScheduleSave();
            SyncSettingsForm();
            Osd(L.T("Zoom") + "  " + _s.Zoom.ToString("0.##") + "x");
        }

        private void ResizeLens(double factor)
        {
            _s.Width = (int)Math.Round(_s.Width * factor);
            _s.Height = (int)Math.Round(_s.Height * factor);
            ApplyAndSync();
            Osd(SizeText());
        }

        internal void AdjustWidth(int direction)
        {
            int step = Math.Max(10, (int)Math.Round(_s.Width * 0.08));
            _s.Width += direction * step;
            if (Settings.IsSquare(_s.Shape)) _s.Height = _s.Width;
            ApplyAndSync();
            Osd(SizeText(), L.T("HkWidth"));
        }

        internal void AdjustHeight(int direction)
        {
            if (Settings.IsSquare(_s.Shape))
            {
                AdjustWidth(direction);
                return;
            }
            int step = Math.Max(10, (int)Math.Round(_s.Height * 0.08));
            _s.Height += direction * step;
            ApplyAndSync();
            Osd(SizeText(), L.T("HkHeight"));
        }

        internal void ApplyPreset(int index)
        {
            if (index < 0 || index >= Presets.Length) return;
            var p = Presets[index];
            _s.SwitchShape(p.Shape);
            _s.Width = p.Width;
            _s.Height = p.Height;
            if (!_s.LensVisible)
            {
                _s.LensVisible = true;
                ShowLens();
            }
            ApplyAndSync();
            Osd(L.T(p.Key), SizeText());
        }

        internal void SetResizeMode(bool on)
        {
            if (on && !_s.LensVisible)
            {
                _s.LensVisible = true;
                ShowLens();
            }
            if (_lens.InResizeMode == on) return;
            _lens.SetResizeMode(on);
            if (on)
            {
                _hk.Register(HK_ESC, 0, Keys.Escape);
                Osd(SizeText(), L.T("OsdResize"), 0);
            }
            else
            {
                _hk.Unregister(HK_ESC);
                Osd(L.T("OsdDone"), SizeText());
                ScheduleSave();
            }
            SyncSettingsForm();
        }

        private void OnLensBoundsChanging()
        {
            if (_lens.InResizeMode) Osd(SizeText(), L.T("OsdResize"), 0);
            else Osd(SizeText());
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
            ApplyAndSync();
        }

        private void SetShape(LensShape shape)
        {
            _s.SwitchShape(shape);
            ApplyAndSync();
            Osd(L.T(shape.ToString()), SizeText());
        }

        private void ToggleStartup()
        {
            if (!Startup.Set(!Startup.IsEnabled())) Msg.Show(L.T("StartupFail"), MessageBoxIcon.Warning);
            SyncSettingsForm();
        }

        private void ResetDefaults()
        {
            var d = new Settings { Language = _s.Language, FirstRun = false, LensVisible = true };
            _s.CopyFrom(d);
            Apply();
            ReopenSettings();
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

        internal void OpenSettings(Point? location = null)
        {
            if (_settingsForm != null && !_settingsForm.IsDisposed)
            {
                if (_settingsForm.WindowState == FormWindowState.Minimized) _settingsForm.WindowState = FormWindowState.Normal;
                _settingsForm.Activate();
                return;
            }
            var cb = new SettingsCallbacks
            {
                Changed = Apply,
                Rebuild = ReopenSettings,
                StartResize = () => SetResizeMode(true),
                Preset = ApplyPreset,
                Reset = ResetDefaults
            };
            var form = new SettingsForm(_s, _bigIcon, cb, _lastTab);
            if (location.HasValue)
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = location.Value;
            }
            form.FormClosed += (o, e) =>
            {
                _lastTab = form.CurrentTab;
                if (_settingsForm == form) _settingsForm = null;
            };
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
            show.Font = Neon.Semi(9.5f);
            _menu.Items.Add(show);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(Item(L.T("FollowMouse"), () => SetMode(LensMode.Follow), !isFixed, "Ctrl+Alt+F"));
            _menu.Items.Add(Item(L.T("Fixed"), () => SetMode(LensMode.Fixed), isFixed));
            _menu.Items.Add(Item(L.T("Pin"), TogglePin, isFixed && _s.Pinned, "Ctrl+Alt+P"));
            _menu.Items.Add(Item(L.T("LockArea"), ToggleArea, _lens != null && _lens.AreaLocked, "Ctrl+Alt+A"));
            _menu.Items.Add(Item(L.T("ResizeMode"), () => SetResizeMode(_lens == null || !_lens.InResizeMode),
                _lens != null && _lens.InResizeMode, "Ctrl+Alt+R"));
            _menu.Items.Add(new ToolStripSeparator());

            var shapes = new ToolStripMenuItem(L.T("Shape"));
            foreach (LensShape sh in Enum.GetValues(typeof(LensShape)))
            {
                var shape = sh;
                shapes.DropDownItems.Add(Item(L.T(shape.ToString()), () => SetShape(shape), _s.Shape == shape));
            }
            StyleDropDown(shapes);
            _menu.Items.Add(shapes);

            var presets = new ToolStripMenuItem(L.T("Presets"));
            for (int i = 0; i < Presets.Length; i++)
            {
                int idx = i;
                presets.DropDownItems.Add(Item(L.T(Presets[i].Key), () => ApplyPreset(idx), false,
                    Presets[i].Width + "×" + Presets[i].Height));
            }
            StyleDropDown(presets);
            _menu.Items.Add(presets);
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

        private void StyleDropDown(ToolStripMenuItem parent)
        {
            parent.DropDown.Renderer = _menu.Renderer;
            parent.DropDown.Font = _menu.Font;
            parent.DropDown.RightToLeft = _menu.RightToLeft;
        }

        private static ToolStripMenuItem Item(string text, Action action, bool isChecked = false, string keys = null)
        {
            var item = new ToolStripMenuItem(text) { Checked = isChecked, Padding = new Padding(4, 3, 4, 3) };
            if (keys != null) item.ShortcutKeyDisplayString = keys;
            item.Click += (o, e) => action();
            return item;
        }

        // ------------------------------------------------------------------ exit

        /// <summary>Releases everything without ending the message loop (used by ExitApp and the self-test).</summary>
        internal void Shutdown()
        {
            if (_exiting) return;
            _exiting = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _saveTimer.Stop();
            if (!_testMode) _s.Save();
            _hk.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            if (_settingsForm != null && !_settingsForm.IsDisposed) _settingsForm.Close();
            _osd.HideNow();
            _osd.Dispose();
            _lens.HideLens();
            _lens.Close();
            _lens.Dispose();
            _menu.Dispose();
        }

        private void ExitApp()
        {
            Shutdown();
            ExitThread();
        }
    }
}
