using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace MagniGlow
{
    /// <summary>Settings window. Every change is applied to the lens immediately.</summary>
    internal sealed class SettingsForm : Form
    {
        public const string ProjectUrl = "https://github.com/tara44x-code/MagniGlow";

        private static readonly Color Accent = Color.FromArgb(124, 58, 237);

        private readonly Settings _s;
        private readonly Action _changed;
        private readonly Action _rebuild;
        private readonly TableLayoutPanel _t;
        private int _row;
        private bool _loading = true;
        private NumericUpDown _height;
        private CheckBox _pin;

        public SettingsForm(Settings settings, Icon icon, Action changed, Action rebuild)
        {
            _s = settings;
            _changed = changed;
            _rebuild = rebuild;

            Text = "MagniGlow — " + L.T("SettingsTitle");
            if (icon != null) Icon = icon;
            Font = new Font("Segoe UI", 9.75f);
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(500, 640);
            BackColor = Color.White;
            if (L.Rtl)
            {
                RightToLeft = RightToLeft.Yes;
                RightToLeftLayout = true;
            }

            // Bottom buttons
            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 52,
                Padding = new Padding(10, 10, 10, 10),
                BackColor = Color.FromArgb(245, 243, 255)
            };
            var close = new Button { Text = L.T("Close"), AutoSize = true, MinimumSize = new Size(100, 30) };
            close.Click += (o, e) => Close();
            var reset = new Button { Text = L.T("Reset"), AutoSize = true, MinimumSize = new Size(120, 30) };
            reset.Click += (o, e) => ResetDefaults();
            buttons.Controls.Add(close);
            buttons.Controls.Add(reset);
            CancelButton = close;

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            _t = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Padding = new Padding(16, 6, 16, 12)
            };
            _t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            _t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(_t);

            Controls.Add(scroll);
            Controls.Add(buttons);

            BuildRows();
            _loading = false;
            UpdateEnabled();
        }

        private void BuildRows()
        {
            _t.SuspendLayout();

            // ---- General
            Header(L.T("GroupGeneral"));
            Row(L.T("Language"), Combo(new[] { "العربية", "English" }, _s.Language == "ar" ? 0 : 1, i =>
            {
                _s.Language = i == 0 ? "ar" : "en";
                L.Code = _s.Language;
                _changed();
                _rebuild();
            }));
            Row(L.T("Mode"), Combo(new[] { L.T("FollowMouse"), L.T("Fixed") }, (int)_s.Mode, i =>
            {
                _s.Mode = (LensMode)i;
                if (_s.Mode == LensMode.Follow) _s.Pinned = false;
                if (_pin != null) _pin.Checked = _s.Pinned;
                Changed();
            }));
            _pin = Check(L.T("Pin"), _s.Pinned, v => { _s.Pinned = v; Changed(); });
            Check(L.T("Startup"), Startup.IsEnabled(), v =>
            {
                if (!Startup.Set(v)) Msg.Show(L.T("StartupFail"), MessageBoxIcon.Warning);
            });
            Note(L.T("FixedHelp"));

            // ---- Lens
            Header(L.T("GroupLens"));
            Row(L.T("Shape"), Combo(new[] { L.T("Circle"), L.T("Rounded"), L.T("Rectangle") }, (int)_s.Shape, i =>
            {
                _s.Shape = (LensShape)i;
                Changed();
            }));
            Row(L.T("Width"), Num(Settings.MinSize, Settings.MaxSize, _s.Width, 10, 0, v => { _s.Width = (int)v; Changed(); }));
            _height = Num(Settings.MinSize, Settings.MaxSize, _s.Height, 10, 0, v => { _s.Height = (int)v; Changed(); });
            Row(L.T("Height"), _height);
            Row(L.T("Zoom"), Num((decimal)Settings.MinZoom, (decimal)Settings.MaxZoom, (decimal)_s.Zoom, 0.25m, 2,
                v => { _s.Zoom = (double)v; Changed(); }));

            // ---- Frame
            Header(L.T("GroupFrame"));
            Row(L.T("Frame"), Combo(new[] { L.T("FrameStatic"), L.T("FrameAnimated"), L.T("FramePulse"), L.T("FrameRainbow") },
                (int)_s.Frame, i => { _s.Frame = (FrameStyle)i; Changed(); }));
            Row(L.T("Color1"), ColorButton(_s.FrameColor1, c => { _s.FrameColor1 = c; Changed(); }));
            Row(L.T("Color2"), ColorButton(_s.FrameColor2, c => { _s.FrameColor2 = c; Changed(); }));
            Row(L.T("Thickness"), Num(0, Settings.MaxThickness, _s.FrameThickness, 1, 0, v => { _s.FrameThickness = (int)v; Changed(); }));
            var speed = new TrackBar
            {
                Minimum = 1, Maximum = 10, Value = Util.Clamp(_s.AnimationSpeed, 1, 10),
                TickStyle = TickStyle.None, Width = 200, AutoSize = false, Height = 30
            };
            speed.ValueChanged += (o, e) => { if (!_loading) { _s.AnimationSpeed = speed.Value; Changed(); } };
            Row(L.T("Speed"), speed);

            // ---- Image
            Header(L.T("GroupImage"));
            Row(L.T("Colors"), Combo(new[] { L.T("ColorNormal"), L.T("ColorInverted"), L.T("ColorGray"), L.T("ColorInvertedGray") },
                (int)_s.Colors, i => { _s.Colors = (ColorMode)i; Changed(); }));
            Check(L.T("Smoothing"), _s.Smoothing, v => { _s.Smoothing = v; Changed(); });
            Check(L.T("ShowCursor"), _s.ShowCursor, v => { _s.ShowCursor = v; Changed(); });

            // ---- Hotkeys
            Header(L.T("Hotkeys"));
            var help = new Label
            {
                Text = L.T("HotkeyHelp"),
                AutoSize = true,
                ForeColor = Color.FromArgb(70, 70, 80),
                Font = new Font("Consolas", 9.5f),
                RightToLeft = RightToLeft.No,
                Margin = new Padding(0, 2, 0, 6)
            };
            AddSpanned(help);

            var link = new LinkLabel { Text = L.T("Project"), AutoSize = true, Margin = new Padding(0, 8, 0, 4), LinkColor = Accent };
            link.LinkClicked += (o, e) =>
            {
                try { Process.Start(new ProcessStartInfo(ProjectUrl) { UseShellExecute = true }); }
                catch { /* no browser */ }
            };
            AddSpanned(link);

            _t.ResumeLayout();
        }

        private void Changed()
        {
            if (_loading) return;
            UpdateEnabled();
            _changed();
        }

        private void UpdateEnabled()
        {
            if (_height != null) _height.Enabled = _s.Shape != LensShape.Circle;
            if (_pin != null) _pin.Enabled = _s.Mode == LensMode.Fixed;
        }

        private void ResetDefaults()
        {
            var d = new Settings { Language = _s.Language, FirstRun = false, LensVisible = true };
            _s.CopyFrom(d);
            _changed();
            _rebuild();
        }

        // ------------------------------------------------------------------ builders

        private void Header(string text)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font(Font.FontFamily, 11f, FontStyle.Bold),
                ForeColor = Accent,
                Margin = new Padding(0, 14, 0, 4)
            };
            AddSpanned(l);
        }

        private void Note(string text)
        {
            var l = new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                ForeColor = Color.FromArgb(100, 100, 110),
                Margin = new Padding(0, 4, 0, 2)
            };
            AddSpanned(l);
        }

        private void AddSpanned(Control c)
        {
            _t.RowCount = _row + 1;
            _t.Controls.Add(c, 0, _row);
            _t.SetColumnSpan(c, 2);
            _row++;
        }

        private void Row(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 8, 6) };
            c.Margin = new Padding(0, 3, 0, 3);
            c.Anchor = AnchorStyles.Left;
            _t.RowCount = _row + 1;
            _t.Controls.Add(l, 0, _row);
            _t.Controls.Add(c, 1, _row);
            _row++;
        }

        private ComboBox Combo(string[] items, int selected, Action<int> onSelect)
        {
            var cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
            cb.Items.AddRange(items);
            cb.SelectedIndex = Util.Clamp(selected, 0, items.Length - 1);
            cb.SelectedIndexChanged += (o, e) => { if (!_loading && cb.SelectedIndex >= 0) onSelect(cb.SelectedIndex); };
            return cb;
        }

        private NumericUpDown Num(decimal min, decimal max, decimal value, decimal step, int decimals, Action<decimal> onChange)
        {
            var n = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                Increment = step,
                Width = 110,
                Value = Math.Max(min, Math.Min(max, Math.Round(value, decimals)))
            };
            n.ValueChanged += (o, e) => { if (!_loading) onChange(n.Value); };
            return n;
        }

        private CheckBox Check(string text, bool value, Action<bool> onChange)
        {
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
            c.CheckedChanged += (o, e) => { if (!_loading) onChange(c.Checked); };
            AddSpanned(c);
            return c;
        }

        private Button ColorButton(Color initial, Action<Color> onPick)
        {
            var b = new Button
            {
                Width = 110,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = initial,
                Text = ""
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(180, 180, 190);
            b.Click += (o, e) =>
            {
                using (var dlg = new ColorDialog { Color = b.BackColor, FullOpen = true, AnyColor = true })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    b.BackColor = dlg.Color;
                    onPick(dlg.Color);
                }
            };
            return b;
        }
    }
}
