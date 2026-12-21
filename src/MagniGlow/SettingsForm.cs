using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using MagniGlow.UI;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    internal sealed class SettingsCallbacks
    {
        public Action Changed = () => { };
        public Action Rebuild = () => { };
        public Action StartResize = () => { };
        public Action<int> Preset = i => { };
        public Action Reset = () => { };
    }

    /// <summary>Neon, mobile-style settings window. Every change is applied to the lens immediately.</summary>
    internal sealed class SettingsForm : Form
    {
        public const string ProjectUrl = "https://github.com/tara44x-code/MagniGlow";

        private static readonly LensShape[] ShapeOrder =
        {
            LensShape.Circle, LensShape.Square, LensShape.Rounded, LensShape.Rectangle,
            LensShape.Ellipse, LensShape.Pill, LensShape.Strip
        };

        private static readonly Color[][] Palette =
        {
            new[] { Color.FromArgb(0, 229, 255), Color.FromArgb(176, 0, 255) },
            new[] { Color.FromArgb(255, 43, 214), Color.FromArgb(255, 154, 0) },
            new[] { Color.FromArgb(34, 245, 160), Color.FromArgb(0, 163, 255) },
            new[] { Color.FromArgb(255, 208, 0), Color.FromArgb(255, 61, 61) },
            new[] { Color.FromArgb(255, 255, 255), Color.FromArgb(139, 92, 246) },
            new[] { Color.FromArgb(57, 255, 20), Color.FromArgb(0, 229, 255) }
        };

        private readonly Settings _s;
        private readonly SettingsCallbacks _cb;
        private readonly Icon _icon;
        private readonly List<Action> _sync = new List<Action>();
        private readonly HeroPanel _hero;
        private readonly NeonNav _nav;
        private readonly NeonPage[] _pages;
        private readonly int _w, _h, _titleH, _heroH, _navH;
        private Rectangle _closeRect, _minRect;
        private int _hoverButton;
        private bool _loading = true;
        private int _tab;

        public SettingsForm(Settings settings, Icon icon, SettingsCallbacks callbacks, int tab)
        {
            _s = settings;
            _cb = callbacks;
            _icon = icon;

            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            _w = Neon.Px(400);
            _h = Math.Min(Neon.Px(700), wa.Height - Neon.Px(16));
            _titleH = Neon.Px(46);
            _heroH = Neon.Px(126);
            _navH = Neon.Px(70);

            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            MaximizeBox = false;
            MinimizeBox = true;
            KeyPreview = true;
            Text = "MagniGlow — " + L.T("SettingsTitle");
            if (icon != null) Icon = icon;
            BackColor = Neon.Bg;
            ForeColor = Neon.Text;
            Font = Neon.F(9.5f);
            ClientSize = new Size(_w, _h);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            _hero = new HeroPanel(_s) { Bounds = new Rectangle(Neon.Px(14), _titleH, _w - Neon.Px(28), _heroH) };
            Controls.Add(_hero);

            _pages = new[] { BuildLensPage(), BuildSizePage(), BuildFramePage(), BuildGeneralPage(), BuildAboutPage() };
            foreach (var p in _pages)
            {
                p.Visible = false;
                Controls.Add(p);
            }

            _nav = new NeonNav(
                new[] { L.T("TabLens"), L.T("TabSize"), L.T("TabFrame"), L.T("TabGeneral"), L.T("TabAbout") },
                new Action<Graphics, RectangleF, Color>[] { Icons.Lens, Icons.SizeTab, Icons.FrameTab, Icons.Gear, Icons.Info },
                tab) { Bounds = new Rectangle(0, _h - _navH, _w, _navH) };
            _nav.SelectedIndexChanged += (o, e) => SelectTab(_nav.SelectedIndex);
            Controls.Add(_nav);

            LayoutButtons();
            SelectTab(tab);
            SyncFromSettings();
            _loading = false;
        }

        public int CurrentTab => _tab;
        public int PageCount => _pages.Length;

        /// <summary>For the self-test: which pages need scrolling.</summary>
        internal string LayoutReport(int index)
        {
            var p = _pages[index];
            int avail = (index == _pages.Length - 1 ? _h - _navH - _titleH - Neon.Px(2) : _h - _navH - _titleH - _heroH - Neon.Px(8));
            return "page " + index + ": content " + p.ContentHeight + " px, space " + avail + " px" +
                   (p.ContentHeight > avail ? "  (SCROLLS)" : "");
        }

        public void SelectTab(int index)
        {
            _tab = Util.Clamp(index, 0, _pages.Length - 1);
            bool about = _tab == _pages.Length - 1;
            _hero.Visible = !about;
            int top = about ? _titleH + Neon.Px(2) : _titleH + _heroH + Neon.Px(8);
            for (int i = 0; i < _pages.Length; i++)
            {
                if (i == _tab)
                {
                    _pages[i].Bounds = new Rectangle(0, top, _w, _h - _navH - top);
                    _pages[i].Visible = true;
                }
                else
                {
                    _pages[i].Visible = false;
                }
            }
            if (_nav.SelectedIndex != _tab) _nav.SelectedIndex = _tab;
        }

        /// <summary>Refreshes every control from the settings (after hotkeys or presets changed them).</summary>
        public void SyncFromSettings()
        {
            bool was = _loading;
            _loading = true;
            foreach (var a in _sync) a();
            _loading = was;
            _hero.Invalidate();
        }

        private void Changed()
        {
            if (_loading) return;
            _cb.Changed();
            SyncFromSettings();
        }

        // ------------------------------------------------------------------ pages

        private NeonPage BuildLensPage()
        {
            var p = new NeonPage(_w);
            p.BeginCard(L.T("CardMode"));
            var seg = p.Add(new NeonSegmented(new[] { L.T("FollowMouse"), L.T("Fixed") }, (int)_s.Mode));
            seg.SelectedIndexChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Mode = (LensMode)seg.SelectedIndex;
                if (_s.Mode == LensMode.Follow) _s.Pinned = false;
                Changed();
            };
            var pin = p.Add(new NeonToggle(L.T("PinShort"), _s.Pinned));
            pin.CheckedChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Pinned = pin.Checked;
                Changed();
            };
            var resize = p.Add(new NeonButton(L.T("ResizeMode") + "    Ctrl+Alt+R", true));
            resize.Click += (o, e) => _cb.StartResize();
            p.EndCard();

            p.BeginCard(L.T("Shape"));
            var items = ShapeOrder.Select(sh => new ChipItem
            {
                Text = L.T(sh == LensShape.Rounded ? "RoundedShort" : sh.ToString()),
                Icon = (g, r, c) => Icons.Shape(g, r, c, sh)
            }).ToList();
            var chips = p.Add(new NeonChips(items, 4, 66, Array.IndexOf(ShapeOrder, _s.Shape)));
            chips.SelectedIndexChanged += (o, e) =>
            {
                if (_loading || chips.SelectedIndex < 0) return;
                _s.SwitchShape(ShapeOrder[chips.SelectedIndex]);
                Changed();
            };
            p.EndCard();

            _sync.Add(() =>
            {
                seg.SetSilently((int)_s.Mode);
                pin.SetSilently(_s.Pinned);
                pin.Enabled = _s.Mode == LensMode.Fixed;
                chips.SetSilently(Array.IndexOf(ShapeOrder, _s.Shape));
            });
            return p;
        }

        private NeonPage BuildSizePage()
        {
            var p = new NeonPage(_w);
            p.BeginCard(L.T("CardSize"));
            var w = p.Add(new NeonSlider(L.T("Width"), Settings.MinSize, Settings.MaxSize, 10, _s.Width, v => v.ToString("0") + " px")
                { Hint = "Ctrl+Alt+← →" });
            w.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Width = (int)w.Value;
                if (Settings.IsSquare(_s.Shape)) _s.Height = _s.Width;
                Changed();
            };
            var h = p.Add(new NeonSlider(L.T("Height"), Settings.MinSize, Settings.MaxSize, 10, _s.Height, v => v.ToString("0") + " px")
                { Hint = "Ctrl+Alt+↑ ↓" });
            h.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Height = (int)h.Value;
                Changed();
            };
            var z = p.Add(new NeonSlider(L.T("Zoom"), Settings.MinZoom, Settings.MaxZoom, 0.25, _s.Zoom, v => v.ToString("0.##") + "x")
                { Hint = "Ctrl+Alt + / -" });
            z.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Zoom = z.Value;
                Changed();
            };
            p.EndCard();

            p.BeginCard(L.T("Presets"));
            var presets = TrayApp.Presets.Select(pr => new ChipItem
            {
                Text = L.T(pr.Key),
                Sub = pr.Width + " × " + pr.Height
            }).ToList();
            var chips = p.Add(new NeonChips(presets, 3, 48, -1) { ActionMode = true });
            chips.ItemClicked += i => _cb.Preset(i);
            p.EndCard();

            _sync.Add(() =>
            {
                w.SetSilently(_s.Width);
                h.SetSilently(Settings.IsSquare(_s.Shape) ? _s.Width : _s.Height);
                h.Enabled = !Settings.IsSquare(_s.Shape);
                z.SetSilently(_s.Zoom);
            });
            return p;
        }

        private NeonPage BuildFramePage()
        {
            var p = new NeonPage(_w);
            p.BeginCard(L.T("Frame"));
            var styles = new[] { FrameStyle.Static, FrameStyle.Animated, FrameStyle.Pulse, FrameStyle.Rainbow };
            var names = new[] { L.T("FrameStaticShort"), L.T("FrameAnimatedShort"), L.T("FramePulse"), L.T("FrameRainbowShort") };
            var items = styles.Select((st, i) => new ChipItem
            {
                Text = names[i],
                Icon = (g, r, c) => Icons.Frame(g, r, c, st)
            }).ToList();
            var chips = p.Add(new NeonChips(items, 4, 58, (int)_s.Frame));
            chips.SelectedIndexChanged += (o, e) =>
            {
                if (_loading || chips.SelectedIndex < 0) return;
                _s.Frame = styles[chips.SelectedIndex];
                Changed();
            };
            p.EndCard();

            p.BeginCard(L.T("CardColors"));
            var c1 = new NeonColorButton(L.T("Color1"), _s.FrameColor1);
            var c2 = new NeonColorButton(L.T("Color2"), _s.FrameColor2);
            p.AddPair(c1, c2);
            c1.ColorChanged += (o, e) =>
            {
                _s.FrameColor1 = c1.Color;
                Changed();
            };
            c2.ColorChanged += (o, e) =>
            {
                _s.FrameColor2 = c2.Color;
                Changed();
            };
            var pal = Palette.Select(pair => new ChipItem { Icon = (g, r, c) => Icons.TwoColors(g, r, pair[0], pair[1]) }).ToList();
            var palette = p.Add(new NeonChips(pal, 6, 30, -1) { ActionMode = true });
            palette.ItemClicked += i =>
            {
                _s.FrameColor1 = Palette[i][0];
                _s.FrameColor2 = Palette[i][1];
                Changed();
            };
            p.EndCard();

            p.BeginCard(L.T("CardMotion"));
            var thick = p.Add(new NeonSlider(L.T("ThicknessShort"), 0, Settings.MaxThickness, 1, _s.FrameThickness, v => v.ToString("0") + " px"));
            thick.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                _s.FrameThickness = (int)thick.Value;
                Changed();
            };
            var speed = p.Add(new NeonSlider(L.T("Speed"), 1, 10, 1, _s.AnimationSpeed, v => v.ToString("0")));
            speed.ValueChanged += (o, e) =>
            {
                if (_loading) return;
                _s.AnimationSpeed = (int)speed.Value;
                Changed();
            };
            p.EndCard();

            _sync.Add(() =>
            {
                chips.SetSilently(Array.IndexOf(styles, _s.Frame));
                c1.Color = _s.FrameColor1;
                c2.Color = _s.FrameColor2;
                thick.SetSilently(_s.FrameThickness);
                speed.SetSilently(_s.AnimationSpeed);
                speed.Enabled = _s.Frame != FrameStyle.Static;
            });
            return p;
        }

        private NeonPage BuildGeneralPage()
        {
            var p = new NeonPage(_w);
            p.BeginCard(L.T("GroupImage"));
            var modes = new[] { ColorMode.Normal, ColorMode.Inverted, ColorMode.Grayscale, ColorMode.InvertedGray };
            var names = new[] { L.T("ColorNormal"), L.T("ColorInverted"), L.T("ColorGray"), L.T("ColorInvertedGray") };
            var chips = p.Add(new NeonChips(names.Select(n => new ChipItem { Text = n }).ToList(), 2, 38, (int)_s.Colors));
            chips.SelectedIndexChanged += (o, e) =>
            {
                if (_loading || chips.SelectedIndex < 0) return;
                _s.Colors = modes[chips.SelectedIndex];
                Changed();
            };
            var smooth = p.Add(new NeonToggle(L.T("Smoothing"), _s.Smoothing));
            smooth.CheckedChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Smoothing = smooth.Checked;
                Changed();
            };
            var cursor = p.Add(new NeonToggle(L.T("ShowCursor"), _s.ShowCursor));
            cursor.CheckedChanged += (o, e) =>
            {
                if (_loading) return;
                _s.ShowCursor = cursor.Checked;
                Changed();
            };
            p.EndCard();

            p.BeginCard(L.T("GroupGeneral"));
            var lang = p.Add(new NeonSegmented(new[] { "العربية", "English" }, _s.Language == "ar" ? 0 : 1));
            lang.SelectedIndexChanged += (o, e) =>
            {
                if (_loading) return;
                _s.Language = lang.SelectedIndex == 0 ? "ar" : "en";
                L.Code = _s.Language;
                _cb.Changed();
                _cb.Rebuild();
            };
            var startup = p.Add(new NeonToggle(L.T("Startup"), Startup.IsEnabled()));
            startup.CheckedChanged += (o, e) =>
            {
                if (_loading) return;
                if (!Startup.Set(startup.Checked)) Msg.Show(L.T("StartupFail"), MessageBoxIcon.Warning);
            };
            p.EndCard();

            _sync.Add(() =>
            {
                chips.SetSilently(Array.IndexOf(modes, _s.Colors));
                smooth.SetSilently(_s.Smoothing);
                cursor.SetSilently(_s.ShowCursor);
                lang.SetSilently(_s.Language == "ar" ? 0 : 1);
                startup.SetSilently(Startup.IsEnabled());
            });
            return p;
        }

        private NeonPage BuildAboutPage()
        {
            var p = new NeonPage(_w);
            p.AddFree(new AboutPanel(), Neon.Px(204));
            var github = new NeonButton("GitHub", true);
            github.Click += (o, e) =>
            {
                try { Process.Start(new ProcessStartInfo(ProjectUrl) { UseShellExecute = true }); }
                catch { /* no browser */ }
            };
            var reset = new NeonButton(L.T("Reset"), false);
            reset.Click += (o, e) => _cb.Reset();
            p.AddPair(github, reset, false);

            p.BeginCard(L.T("Hotkeys"));
            var rows = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(L.T("ShowHide"), "Ctrl+Alt+M"),
                new KeyValuePair<string, string>(L.T("HkZoom"), "Ctrl+Alt + / -"),
                new KeyValuePair<string, string>(L.T("ResizeMode"), "Ctrl+Alt+R"),
                new KeyValuePair<string, string>(L.T("HkWidth"), "Ctrl+Alt+← →"),
                new KeyValuePair<string, string>(L.T("HkHeight"), "Ctrl+Alt+↑ ↓"),
                new KeyValuePair<string, string>(L.T("HkSize"), "Ctrl+Alt+PgUp/PgDn"),
                new KeyValuePair<string, string>(L.T("HkMode"), "Ctrl+Alt+F"),
                new KeyValuePair<string, string>(L.T("PinShort"), "Ctrl+Alt+P"),
                new KeyValuePair<string, string>(L.T("LockArea"), "Ctrl+Alt+A"),
                new KeyValuePair<string, string>(L.T("Invert"), "Ctrl+Alt+I")
            };
            p.Add(new NeonKeyList(rows));
            p.EndCard();
            return p;
        }

        // ------------------------------------------------------------------ window chrome

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            bool rounded = false;
            try
            {
                int pref = 2; // DWMWCP_ROUND (Windows 11)
                rounded = DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int)) == 0;
                int border = 0x00F65C8B; // purple, COLORREF (BGR)
                DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
            }
            catch
            {
                // dwmapi missing: ignore
            }
            if (!rounded)
            {
                using (var path = Neon.Round(new RectangleF(0, 0, _w, _h), Neon.Px(18)))
                    Region = new Region(path);
            }
        }

        private void LayoutButtons()
        {
            int b = Neon.Px(32), top = Neon.Px(8);
            var close = new Rectangle(_w - b - Neon.Px(10), top, b, b);
            var min = new Rectangle(close.Left - b - Neon.Px(4), top, b, b);
            if (L.Rtl)
            {
                close = new Rectangle(_w - close.Right, top, b, b);
                min = new Rectangle(_w - min.Right, top, b, b);
            }
            _closeRect = close;
            _minRect = min;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Neon.HQ(g);
            var all = new RectangleF(0, 0, _w, _h);
            using (var b = Neon.Grad(all, Neon.Bg, Neon.Bg2, 90)) g.FillRectangle(b, all);

            // soft neon blob behind the title bar
            using (var path = new GraphicsPath())
            {
                var blob = new RectangleF(L.Rtl ? _w - Neon.Px(220) : -Neon.Px(60), -Neon.Px(120), Neon.Px(280), Neon.Px(220));
                path.AddEllipse(blob);
                using (var pb = new PathGradientBrush(path) { CenterColor = Neon.A(Neon.Purple, 70), SurroundColors = new[] { Neon.A(Neon.Purple, 0) } })
                    g.FillPath(pb, path);
            }

            // title: icon + name
            int iconSize = Neon.Px(22);
            var iconRect = new Rectangle(Neon.Px(16), (_titleH - iconSize) / 2 + Neon.Px(2), iconSize, iconSize);
            if (L.Rtl) iconRect.X = _w - iconRect.Right;
            if (_icon != null) g.DrawIcon(_icon, iconRect);
            var nameRect = new Rectangle(Neon.Px(46), Neon.Px(4), Neon.Px(200), _titleH - Neon.Px(4));
            if (L.Rtl) nameRect.X = _w - nameRect.Right;
            var start = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | (L.Rtl ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(g, "MagniGlow  ·  " + L.T("SettingsTitle"), Neon.Semi(10f), nameRect, Neon.Text,
                start | (L.Rtl ? TextFormatFlags.RightToLeft : 0));

            DrawButton(g, _minRect, 1);
            DrawButton(g, _closeRect, 2);

            using (var p = Neon.Round(new RectangleF(0.5f, 0.5f, _w - 1, _h - 1), Neon.Px(18)))
            using (var b = Neon.Grad(all, Neon.A(Neon.Cyan, 150), Neon.A(Neon.Magenta, 150), 60))
            using (var pen = new Pen(b, 1.2f))
                g.DrawPath(pen, p);
        }

        private void DrawButton(Graphics g, Rectangle r, int which)
        {
            bool hover = _hoverButton == which;
            if (hover)
            {
                using (var b = new SolidBrush(which == 2 ? Neon.A(Neon.Magenta, 200) : Neon.A(Color.White, 30)))
                    g.FillEllipse(b, r);
            }
            using (var pen = new Pen(hover ? Color.White : Neon.Muted, Neon.Px(1.6f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f, k = Neon.Px(5.5f);
                if (which == 2)
                {
                    g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k);
                    g.DrawLine(pen, cx - k, cy + k, cx + k, cy - k);
                }
                else
                {
                    g.DrawLine(pen, cx - k, cy, cx + k, cy);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = _closeRect.Contains(e.Location) ? 2 : _minRect.Contains(e.Location) ? 1 : 0;
            if (h != _hoverButton)
            {
                _hoverButton = h;
                Invalidate(Rectangle.Union(_closeRect, _minRect));
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverButton != 0)
            {
                _hoverButton = 0;
                Invalidate(Rectangle.Union(_closeRect, _minRect));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (_closeRect.Contains(e.Location)) Close();
            else if (_minRect.Contains(e.Location)) WindowState = FormWindowState.Minimized;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && m.Result.ToInt64() == HTCLIENT)
            {
                long lp = m.LParam.ToInt64();
                var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (pt.Y < _titleH && !_closeRect.Contains(pt) && !_minRect.Contains(pt))
                    m.Result = (IntPtr)HTCAPTION;
            }
        }

        /// <summary>Lets a child control drag the whole window.</summary>
        internal static void DragWindow(Control c)
        {
            var f = c.FindForm();
            if (f == null) return;
            ReleaseCapture();
            SendMessage(f.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
    }

    /// <summary>Scrollable page made of rounded cards.</summary>
    internal sealed class NeonPage : Panel
    {
        private readonly int _w;
        private int _y;
        private int _cardTop;
        private string _title;
        private readonly List<RectangleF> _cards = new List<RectangleF>();
        private readonly List<string> _titles = new List<string>();

        public NeonPage(int width)
        {
            _w = width;
            _y = Neon.Px(2);
            BackColor = Neon.Bg;
            AutoScroll = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        private int CardX => Neon.Px(14);
        private int CardW => _w - Neon.Px(28);
        private int Pad => Neon.Px(14);
        public int InnerWidth => CardW - 2 * Pad;
        public int ContentHeight => _y;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { SetWindowTheme(Handle, "DarkMode_Explorer", null); } catch { /* older Windows */ }
            // Only ever scroll vertically.
            AutoScroll = false;
            HorizontalScroll.Maximum = 0;
            HorizontalScroll.Enabled = false;
            HorizontalScroll.Visible = false;
            AutoScroll = true;
        }

        public void BeginCard(string title)
        {
            _cardTop = _y;
            _title = title;
            _y += title != null ? Neon.Px(40) : Pad;
        }

        public T Add<T>(T c) where T : Control
        {
            c.Location = new Point(CardX + Pad, _y + AutoScrollPosition.Y);
            c.Width = InnerWidth;
            if (c is NeonControl) c.BackColor = Neon.Card;
            Controls.Add(c);
            _y += c.Height + Neon.Px(8);
            return c;
        }

        /// <summary>Two controls side by side (first one on the start side).</summary>
        public void AddPair(Control a, Control b, bool inCard = true)
        {
            int x0 = inCard ? CardX + Pad : CardX;
            int width = inCard ? InnerWidth : CardW;
            int gap = Neon.Px(10);
            int w = (width - gap) / 2;
            int xa = L.Rtl ? x0 + w + gap : x0, xb = L.Rtl ? x0 : x0 + w + gap;
            a.Bounds = new Rectangle(xa, _y + AutoScrollPosition.Y, w, a.Height);
            b.Bounds = new Rectangle(xb, _y + AutoScrollPosition.Y, w, b.Height);
            Color back = inCard ? Neon.Card : Neon.Bg;
            a.BackColor = back;
            b.BackColor = back;
            Controls.Add(a);
            Controls.Add(b);
            _y += Math.Max(a.Height, b.Height) + Neon.Px(inCard ? 8 : 12);
        }

        /// <summary>A control outside any card, full card width.</summary>
        public void AddFree(Control c, int height)
        {
            c.Bounds = new Rectangle(CardX, _y + AutoScrollPosition.Y, CardW, height);
            c.BackColor = Neon.Bg;
            Controls.Add(c);
            _y += height + Neon.Px(10);
            AutoScrollMinSize = new Size(0, _y);
        }

        public void EndCard()
        {
            _y += Neon.Px(6);
            _cards.Add(new RectangleF(CardX, _cardTop, CardW, _y - _cardTop));
            _titles.Add(_title);
            _y += Neon.Px(12);
            AutoScrollMinSize = new Size(0, _y);
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Neon.HQ(g);
            int dy = AutoScrollPosition.Y;
            for (int i = 0; i < _cards.Count; i++)
            {
                var r = _cards[i];
                r.Offset(0, dy);
                using (var p = Neon.Round(r, Neon.Px(18)))
                {
                    using (var b = new SolidBrush(Neon.Card)) g.FillPath(b, p);
                    using (var pen = new Pen(Neon.Border, 1f)) g.DrawPath(pen, p);
                }
                if (_titles[i] == null) continue;
                float barX = L.Rtl ? r.Right - Pad - Neon.Px(4) : r.X + Pad;
                var bar = new RectangleF(barX, r.Y + Neon.Px(14), Neon.Px(4), Neon.Px(16));
                using (var bp = Neon.Round(bar, Neon.Px(2)))
                using (var b = Neon.Grad(bar, Neon.Cyan, Neon.Magenta, 90))
                    g.FillPath(b, bp);
                var tr = new Rectangle((int)r.X + Pad + Neon.Px(12), (int)r.Y + Neon.Px(8), (int)r.Width - 2 * Pad - Neon.Px(12), Neon.Px(28));
                if (L.Rtl) tr.X = (int)r.X + Pad;
                Neon.Draw(g, _titles[i], Neon.Semi(10.5f), tr, Neon.Text, Neon.Start);
            }
        }
    }

    /// <summary>Top card: animated character, app name, live status and developer.</summary>
    internal sealed class HeroPanel : NeonControl
    {
        private readonly Settings _s;
        private readonly Timer _timer = new Timer { Interval = BoySprite.FrameMs };

        public HeroPanel(Settings s)
        {
            _s = s;
            BackColor = Neon.Bg;
            Cursor = Cursors.Default;
            _timer.Tick += (o, e) => Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _timer.Start();
            else _timer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) SettingsForm.DragWindow(this);
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var card = Neon.Round(r, Neon.Px(22)))
            {
                using (var b = Neon.Grad(r, Color.FromArgb(0x24, 0x10, 0x48), Color.FromArgb(0x0E, 0x1E, 0x42), 20))
                    g.FillPath(b, card);

                var oldClip = g.Clip;
                g.SetClip(card);
                Blob(g, new RectangleF(L.Rtl ? Width - Neon.Px(150) : -Neon.Px(40), -Neon.Px(70), Neon.Px(190), Neon.Px(170)), Neon.Magenta, 70);
                Blob(g, new RectangleF(L.Rtl ? -Neon.Px(20) : Width - Neon.Px(170), Height - Neon.Px(90), Neon.Px(200), Neon.Px(160)), Neon.Cyan, 60);

                int bw = Neon.Px(124);
                var boy = new RectangleF(L.Rtl ? Neon.Px(6) : Width - bw - Neon.Px(6), Neon.Px(2), bw, Height - Neon.Px(2));
                BoySprite.Draw(g, boy);
                g.Clip = oldClip;

                using (var b = Neon.Grad(r, Neon.A(Neon.Cyan, 160), Neon.A(Neon.Magenta, 160), 20))
                using (var pen = new Pen(b, 1.2f))
                    g.DrawPath(pen, card);
            }

            int textW = Width - Neon.Px(124) - Neon.Px(30);
            float x0 = L.Rtl ? Width - Neon.Px(18) - textW : Neon.Px(18);
            Neon.GradientText(g, "MagniGlow", Neon.Px(26), FontStyle.Bold, new RectangleF(x0, Neon.Px(10), textW, Neon.Px(36)));
            Neon.Draw(g, L.T("Tagline"), Neon.F(9f), new Rectangle((int)x0, Neon.Px(46), textW, Neon.Px(18)), Neon.Muted, Neon.Start);

            // live status pills
            var pills = new List<Tuple<Color?, string>>
            {
                Tuple.Create<Color?, string>(_s.LensVisible ? Neon.Green : Neon.Muted, L.T(_s.LensVisible ? "LensOn" : "LensOff")),
                Tuple.Create<Color?, string>(null, _s.Zoom.ToString("0.##") + "x"),
                Tuple.Create<Color?, string>(null, L.T(_s.Mode == LensMode.Follow ? "FollowMouse" : "Fixed"))
            };
            float px = L.Rtl ? x0 + textW : x0;
            int py = Neon.Px(70), ph = Neon.Px(22);
            var pf = Neon.F(8f);
            foreach (var pill in pills)
            {
                int tw = TextRenderer.MeasureText(g, pill.Item2, pf, Size.Empty, TextFormatFlags.NoPadding).Width;
                int pw = tw + Neon.Px(pill.Item1.HasValue ? 26 : 16);
                if (Math.Abs(px - (L.Rtl ? x0 + textW : x0)) > 1 && (L.Rtl ? px - pw < x0 - Neon.Px(2) : px + pw > x0 + textW + Neon.Px(2))) break;
                var pr = new RectangleF(L.Rtl ? px - pw : px, py, pw, ph);
                using (var p = Neon.Round(pr, ph / 2f))
                {
                    using (var b = new SolidBrush(Neon.A(Color.White, 16))) g.FillPath(b, p);
                    using (var pen = new Pen(Neon.A(Neon.Cyan, 90), 1f)) g.DrawPath(pen, p);
                }
                var textRect = Rectangle.Round(pr);
                if (pill.Item1.HasValue)
                {
                    float d = Neon.Px(7);
                    var dot = new RectangleF(L.Rtl ? pr.Right - Neon.Px(9) - d : pr.X + Neon.Px(9), pr.Y + (ph - d) / 2, d, d);
                    using (var b = new SolidBrush(pill.Item1.Value)) g.FillEllipse(b, dot);
                    textRect = Rectangle.Round(L.Rtl ? new RectangleF(pr.X, pr.Y, pr.Width - Neon.Px(14), ph) : new RectangleF(pr.X + Neon.Px(14), pr.Y, pr.Width - Neon.Px(14), ph));
                }
                Neon.Draw(g, pill.Item2, pf, textRect, Neon.Text, Neon.Center);
                px += (L.Rtl ? -1 : 1) * (pw + Neon.Px(6));
            }

            // developer
            string label = L.T("Developer") + ": ";
            var lf = Neon.F(8.25f);
            var nf = Neon.Semi(9f);
            int lw = TextRenderer.MeasureText(g, label, lf, Size.Empty, TextFormatFlags.NoPadding).Width;
            int dy = Neon.Px(100), dh = Neon.Px(18);
            if (L.Rtl)
            {
                var lr = new Rectangle((int)(x0 + textW - lw), dy, lw, dh);
                Neon.Draw(g, label, lf, lr, Neon.Muted, Neon.Start);
                Neon.Draw(g, L.T("DeveloperName"), nf, new Rectangle((int)x0, dy, textW - lw, dh), Neon.Cyan, Neon.Start);
            }
            else
            {
                Neon.Draw(g, label, lf, new Rectangle((int)x0, dy, lw, dh), Neon.Muted, Neon.Start);
                Neon.Draw(g, L.T("DeveloperName"), nf, new Rectangle((int)x0 + lw, dy, textW - lw, dh), Neon.Cyan, Neon.Start);
            }
        }

        internal static void Blob(Graphics g, RectangleF r, Color c, int alpha)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(r);
                using (var b = new PathGradientBrush(path) { CenterColor = Neon.A(c, alpha), SurroundColors = new[] { Neon.A(c, 0) } })
                    g.FillPath(b, path);
            }
        }
    }

    /// <summary>About page header: big animated character, name, version and developer.</summary>
    internal sealed class AboutPanel : NeonControl
    {
        private readonly Timer _timer = new Timer { Interval = BoySprite.FrameMs };

        public AboutPanel()
        {
            Cursor = Cursors.Default;
            _timer.Tick += (o, e) => Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) _timer.Start();
            else _timer.Stop();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) SettingsForm.DragWindow(this);
        }

        protected override void Draw(Graphics g)
        {
            int bw = Neon.Px(150);
            var boy = new RectangleF(L.Rtl ? Width - bw : 0, 0, bw, Height);
            BoySprite.Draw(g, boy, 1.05f);

            float tx = L.Rtl ? 0 : bw + Neon.Px(6);
            float tw = Width - bw - Neon.Px(6);
            var version = typeof(AboutPanel).Assembly.GetName().Version;
            Neon.GradientText(g, "MagniGlow", Neon.Px(30), FontStyle.Bold, new RectangleF(tx, Neon.Px(22), tw, Neon.Px(40)));
            Neon.Draw(g, L.T("Version") + " " + Neon.Ltr(version.Major + "." + version.Minor + "." + version.Build), Neon.F(9f),
                new Rectangle((int)tx, Neon.Px(64), (int)tw, Neon.Px(20)), Neon.Muted, Neon.Start);

            var card = new RectangleF(tx, Neon.Px(100), tw, Neon.Px(78));
            using (var p = Neon.Round(card, Neon.Px(16)))
            {
                using (var b = Neon.Grad(card, Color.FromArgb(0x24, 0x10, 0x48), Color.FromArgb(0x0E, 0x1E, 0x42), 20)) g.FillPath(b, p);
                using (var b = Neon.Grad(card, Neon.A(Neon.Cyan, 170), Neon.A(Neon.Magenta, 170), 20))
                using (var pen = new Pen(b, 1.2f))
                    g.DrawPath(pen, p);
            }
            var inner = RectangleF.Inflate(card, -Neon.Px(14), 0);
            Neon.Draw(g, L.T("Developer"), Neon.F(8.5f), new Rectangle((int)inner.X, (int)card.Y + Neon.Px(10), (int)inner.Width, Neon.Px(18)), Neon.Muted, Neon.Start);
            Neon.GradientText(g, L.T("DeveloperName"), Neon.Px(L.Rtl ? 22 : 18), FontStyle.Bold,
                new RectangleF(inner.X, card.Y + Neon.Px(30), inner.Width, Neon.Px(38)));
        }
    }
}
