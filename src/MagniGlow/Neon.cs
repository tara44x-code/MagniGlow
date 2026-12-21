using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MagniGlow.UI
{
    /// <summary>Neon theme: colors, fonts, DPI scale and drawing helpers.</summary>
    internal static class Neon
    {
        public static readonly Color Bg = Color.FromArgb(0x0C, 0x0A, 0x1D);
        public static readonly Color Bg2 = Color.FromArgb(0x16, 0x0E, 0x30);
        public static readonly Color Card = Color.FromArgb(0x17, 0x14, 0x30);
        public static readonly Color Card2 = Color.FromArgb(0x21, 0x1C, 0x42);
        public static readonly Color Border = Color.FromArgb(0x30, 0x2A, 0x5C);
        public static readonly Color Text = Color.FromArgb(0xF2, 0xF0, 0xFF);
        public static readonly Color Muted = Color.FromArgb(0x9D, 0x98, 0xCC);
        public static readonly Color Cyan = Color.FromArgb(0x00, 0xE5, 0xFF);
        public static readonly Color Magenta = Color.FromArgb(0xFF, 0x2B, 0xD6);
        public static readonly Color Purple = Color.FromArgb(0x8B, 0x5C, 0xF6);
        public static readonly Color Green = Color.FromArgb(0x22, 0xF5, 0xA0);
        public static readonly Color Track = Color.FromArgb(0x2B, 0x26, 0x4E);

        public static float S = 1f;

        public static void InitScale()
        {
            try
            {
                using (var g = Graphics.FromHwnd(IntPtr.Zero)) S = Math.Max(1f, g.DpiX / 96f);
            }
            catch
            {
                S = 1f;
            }
        }

        public static int Px(float v) => (int)Math.Round(v * S);
        public static bool Rtl => L.Rtl;

        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        public static Font F(float pt, FontStyle style = FontStyle.Regular, string family = "Segoe UI")
        {
            string key = family + "|" + pt + "|" + style;
            if (!Fonts.TryGetValue(key, out var f))
            {
                f = new Font(family, pt, style);
                Fonts[key] = f;
            }
            return f;
        }

        public static Font Semi(float pt) => F(pt, FontStyle.Regular, "Segoe UI Semibold");
        public static Font Bold(float pt) => F(pt, FontStyle.Bold);

        public static Color A(Color c, int alpha) => Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c);

        public static Color Mix(Color a, Color b, double k)
        {
            k = Math.Max(0, Math.Min(1, k));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * k), (int)(a.R + (b.R - a.R) * k),
                (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        public static void HQ(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static LinearGradientBrush Grad(RectangleF r, Color a, Color b, float angle = 0)
        {
            if (r.Width < 1) r.Width = 1;
            if (r.Height < 1) r.Height = 1;
            return new LinearGradientBrush(r, a, b, angle);
        }

        /// <summary>Soft neon glow around a path.</summary>
        public static void Glow(Graphics g, GraphicsPath path, Color c, float strength = 1f)
        {
            for (int i = 4; i >= 1; i--)
            {
                using (var pen = new Pen(A(c, (int)(26 * strength * (5 - i) / 2)), Px(2.2f * i)) { LineJoin = LineJoin.Round })
                    g.DrawPath(pen, path);
            }
        }

        /// <summary>Keeps numbers and Latin text (e.g. "640 × 110", "Ctrl+Alt+R") in left-to-right order inside Arabic text.</summary>
        public static string Ltr(string s) => "\u202A" + s + "\u202C";

        public static TextFormatFlags Start =>
            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
            (Rtl ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left);

        public static TextFormatFlags End =>
            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            (Rtl ? TextFormatFlags.Left | TextFormatFlags.RightToLeft : TextFormatFlags.Right);

        public static TextFormatFlags Center =>
            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | (Rtl ? TextFormatFlags.RightToLeft : 0);

        public static void Draw(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags) =>
            TextRenderer.DrawText(g, s, f, r, c, flags);

        /// <summary>Draws text filled with a cyan → magenta gradient (used for titles).</summary>
        public static void GradientText(Graphics g, string s, float sizePx, FontStyle style, RectangleF box, bool center = false)
        {
            using (var path = new GraphicsPath())
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            using (var family = new FontFamily("Segoe UI"))
            {
                path.AddString(s, family, (int)style, sizePx, PointF.Empty, sf);
                var b = path.GetBounds();
                float x = center ? box.Left + (box.Width - b.Width) / 2 - b.Left
                    : Rtl ? box.Right - b.Right : box.Left - b.Left;
                float y = box.Top + (box.Height - b.Height) / 2 - b.Top;
                using (var m = new Matrix())
                {
                    m.Translate(x, y);
                    path.Transform(m);
                }
                var nb = path.GetBounds();
                using (var br = Grad(nb, Cyan, Magenta, 0))
                {
                    var blend = new ColorBlend(3)
                    {
                        Colors = new[] { Cyan, Purple, Magenta },
                        Positions = new[] { 0f, 0.5f, 1f }
                    };
                    br.InterpolationColors = blend;
                    g.FillPath(br, path);
                }
            }
        }

        public static void DisposeFonts()
        {
            foreach (var f in Fonts.Values) f.Dispose();
            Fonts.Clear();
        }
    }

    /// <summary>Base class for the owner-drawn neon controls.</summary>
    internal abstract class NeonControl : Control
    {
        protected bool Hover;

        protected NeonControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Neon.Card;
            ForeColor = Neon.Text;
            Font = Neon.F(9.5f);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Hover = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            Hover = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            Neon.HQ(e.Graphics);
            Draw(e.Graphics);
            if (!Enabled)
                using (var veil = new SolidBrush(Neon.A(BackColor, 150)))
                    e.Graphics.FillRectangle(veil, ClientRectangle);
        }

        protected abstract void Draw(Graphics g);

        /// <summary>Mirrors a rectangle horizontally in right-to-left layout.</summary>
        protected Rectangle M(Rectangle r) => Neon.Rtl ? new Rectangle(Width - r.Right, r.Y, r.Width, r.Height) : r;
        protected RectangleF M(RectangleF r) => Neon.Rtl ? new RectangleF(Width - r.Right, r.Y, r.Width, r.Height) : r;
    }

    /// <summary>iOS-style switch with a label.</summary>
    internal sealed class NeonToggle : NeonControl
    {
        private bool _checked;
        private float _knob;
        private readonly Timer _anim = new Timer { Interval = 15 };

        public event EventHandler CheckedChanged;

        public NeonToggle(string text, bool value)
        {
            Text = text;
            _checked = value;
            _knob = value ? 1 : 0;
            Height = Neon.Px(40);
            _anim.Tick += (o, e) =>
            {
                float target = _checked ? 1 : 0;
                _knob += (target - _knob) * 0.35f;
                if (Math.Abs(target - _knob) < 0.02f)
                {
                    _knob = target;
                    _anim.Stop();
                }
                Invalidate();
            };
        }

        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked == value) return;
                _checked = value;
                _anim.Start();
                CheckedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetSilently(bool value)
        {
            _checked = value;
            _knob = value ? 1 : 0;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Enabled) Checked = !Checked;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }

        protected override void Draw(Graphics g)
        {
            int sw = Neon.Px(46), sh = Neon.Px(26);
            var sr = M(new Rectangle(Width - sw - Neon.Px(4), (Height - sh) / 2, sw, sh));
            using (var track = Neon.Round(sr, sh / 2f))
            {
                using (var b = new SolidBrush(Neon.Track)) g.FillPath(b, track);
                if (_knob > 0.01f)
                {
                    if (_knob > 0.5f) Neon.Glow(g, track, Neon.Magenta, (_knob - 0.5f) * 1.6f);
                    using (var b = Neon.Grad(sr, Neon.A(Neon.Cyan, (int)(255 * _knob)), Neon.A(Neon.Magenta, (int)(255 * _knob))))
                        g.FillPath(b, track);
                }
            }
            int d = sh - Neon.Px(6);
            float travel = sr.Width - d - Neon.Px(6);
            float pos = Neon.Rtl ? 1 - _knob : _knob;
            var kr = new RectangleF(sr.X + Neon.Px(3) + travel * pos, sr.Y + Neon.Px(3), d, d);
            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillEllipse(shadow, kr.X, kr.Y + Neon.Px(1), kr.Width, kr.Height);
            g.FillEllipse(Brushes.White, kr);

            var tr = M(new Rectangle(0, 0, Width - sw - Neon.Px(14), Height));
            Neon.Draw(g, Text, Font, tr, Neon.Text, Neon.Start);
        }
    }

    /// <summary>Segmented control (like a mobile tab switch).</summary>
    internal sealed class NeonSegmented : NeonControl
    {
        private readonly string[] _items;
        private int _selected;
        private int _hover = -1;

        public event EventHandler SelectedIndexChanged;

        public NeonSegmented(string[] items, int selected)
        {
            _items = items;
            _selected = selected;
            Height = Neon.Px(40);
        }

        public int SelectedIndex
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetSilently(int index)
        {
            _selected = index;
            Invalidate();
        }

        private RectangleF Slot(int i)
        {
            float pad = Neon.Px(4);
            float w = (Width - pad * 2) / _items.Length;
            int visual = Neon.Rtl ? _items.Length - 1 - i : i;
            return new RectangleF(pad + visual * w, pad, w, Height - pad * 2);
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < _items.Length; i++) if (Slot(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = IndexAt(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = IndexAt(e.Location);
            if (i >= 0 && Enabled) SelectedIndex = i;
        }

        protected override void Draw(Graphics g)
        {
            var outer = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var p = Neon.Round(outer, Height / 2f))
            using (var b = new SolidBrush(Neon.Track))
                g.FillPath(b, p);

            for (int i = 0; i < _items.Length; i++)
            {
                var r = Slot(i);
                bool sel = i == _selected;
                if (sel)
                {
                    using (var p = Neon.Round(r, r.Height / 2))
                    {
                        Neon.Glow(g, p, Neon.Purple, 0.8f);
                        using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta))
                            g.FillPath(b, p);
                    }
                }
                else if (i == _hover)
                {
                    using (var p = Neon.Round(r, r.Height / 2))
                    using (var b = new SolidBrush(Neon.A(Color.White, 18)))
                        g.FillPath(b, p);
                }
                Neon.Draw(g, _items[i], sel ? Neon.Semi(9.5f) : Font, Rectangle.Round(r), sel ? Color.White : Neon.Muted, Neon.Center);
            }
        }
    }

    internal sealed class ChipItem
    {
        public string Text;
        public string Sub;
        public Action<Graphics, RectangleF, Color> Icon;
    }

    /// <summary>Grid of selectable chips, optionally with icons.</summary>
    internal sealed class NeonChips : NeonControl
    {
        private readonly List<ChipItem> _items;
        private readonly int _columns;
        private readonly int _itemHeight;
        private int _selected;
        private int _hover = -1;

        /// <summary>In action mode chips act like buttons: no selection is kept.</summary>
        public bool ActionMode { get; set; }

        public event EventHandler SelectedIndexChanged;
        public event Action<int> ItemClicked;

        public NeonChips(List<ChipItem> items, int columns, float itemHeight, int selected)
        {
            _items = items;
            _columns = Math.Max(1, columns);
            _itemHeight = Neon.Px(itemHeight);
            _selected = selected;
            Height = PreferredHeightFor();
        }

        public int PreferredHeightFor()
        {
            int rows = (_items.Count + _columns - 1) / _columns;
            return rows * _itemHeight + Math.Max(0, rows - 1) * Neon.Px(8);
        }

        public int SelectedIndex
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetSilently(int index)
        {
            _selected = index;
            Invalidate();
        }

        private RectangleF Cell(int i)
        {
            float gap = Neon.Px(8);
            float w = (Width - gap * (_columns - 1)) / _columns;
            int row = i / _columns, col = i % _columns;
            if (Neon.Rtl) col = _columns - 1 - col;
            return new RectangleF(col * (w + gap), row * (_itemHeight + gap), w, _itemHeight);
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < _items.Count; i++) if (Cell(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = IndexAt(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = IndexAt(e.Location);
            if (i < 0 || !Enabled) return;
            if (ActionMode) ItemClicked?.Invoke(i);
            else SelectedIndex = i;
        }

        protected override void Draw(Graphics g)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                var r = Cell(i);
                r.Inflate(-1, -1);
                bool sel = !ActionMode && i == _selected;
                using (var p = Neon.Round(r, Neon.Px(12)))
                {
                    Color fill = i == _hover ? Neon.Mix(Neon.Card2, Neon.Purple, 0.22) : Neon.Card2;
                    using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                    if (sel)
                    {
                        Neon.Glow(g, p, Neon.Cyan, 0.7f);
                        using (var b = Neon.Grad(r, Neon.A(Neon.Cyan, 46), Neon.A(Neon.Magenta, 46), 35))
                            g.FillPath(b, p);
                        using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta, 35))
                        using (var pen = new Pen(b, Neon.Px(1.6f)))
                            g.DrawPath(pen, p);
                    }
                    else
                    {
                        using (var pen = new Pen(i == _hover ? Neon.Purple : Neon.Border, 1f)) g.DrawPath(pen, p);
                    }
                }

                Color tc = sel ? Color.White : Neon.Text;
                if (it.Icon != null)
                {
                    bool hasText = !string.IsNullOrEmpty(it.Text);
                    var ir = hasText
                        ? new RectangleF(r.X + Neon.Px(8), r.Y + Neon.Px(9), r.Width - Neon.Px(16), r.Height * 0.46f)
                        : new RectangleF(r.X + Neon.Px(6), r.Y + Neon.Px(6), r.Width - Neon.Px(12), r.Height - Neon.Px(12));
                    it.Icon(g, ir, sel ? Neon.Cyan : Neon.Muted);
                    if (hasText)
                    {
                        var tr = new Rectangle((int)r.X + Neon.Px(2), (int)(ir.Bottom + Neon.Px(2)), (int)r.Width - Neon.Px(4),
                            (int)(r.Bottom - ir.Bottom - Neon.Px(6)));
                        Neon.Draw(g, it.Text, Neon.F(8.5f), tr, tc, Neon.Center);
                    }
                }
                else if (!string.IsNullOrEmpty(it.Sub))
                {
                    var r1 = new Rectangle((int)r.X, (int)r.Y + Neon.Px(5), (int)r.Width, (int)(r.Height / 2));
                    var r2 = new Rectangle((int)r.X, (int)(r.Y + r.Height / 2), (int)r.Width, (int)(r.Height / 2) - Neon.Px(5));
                    Neon.Draw(g, it.Text, Neon.Semi(9f), r1, tc, Neon.Center);
                    Neon.Draw(g, Neon.Ltr(it.Sub), Neon.F(8f), r2, Neon.Muted, Neon.Center);
                }
                else
                {
                    Neon.Draw(g, it.Text, sel ? Neon.Semi(9f) : Neon.F(9f), Rectangle.Round(r), tc, Neon.Center);
                }
            }
        }
    }

    /// <summary>Slider with a label, value text and a glowing knob.</summary>
    internal sealed class NeonSlider : NeonControl
    {
        private readonly double _min, _max, _step;
        private readonly Func<double, string> _format;
        private double _value;
        private bool _drag;

        /// <summary>Optional hotkey shown next to the label.</summary>
        public string Hint { get; set; }

        public event EventHandler ValueChanged;

        public NeonSlider(string label, double min, double max, double step, double value, Func<double, string> format)
        {
            Text = label;
            _min = min;
            _max = max;
            _step = step;
            _format = format ?? (v => v.ToString("0"));
            _value = Snap(value);
            Height = Neon.Px(50);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
        }

        public double Value
        {
            get => _value;
            set
            {
                double v = Snap(value);
                if (Math.Abs(v - _value) < 1e-9) return;
                _value = v;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public void SetSilently(double v)
        {
            _value = Snap(v);
            Invalidate();
        }

        private double Snap(double v)
        {
            v = Math.Max(_min, Math.Min(_max, v));
            if (_step > 0) v = _min + Math.Round((v - _min) / _step) * _step;
            return Math.Max(_min, Math.Min(_max, v));
        }

        private RectangleF TrackRect => new RectangleF(Neon.Px(10), Neon.Px(34), Width - Neon.Px(20), Neon.Px(6));

        private void SetFromX(int x)
        {
            var t = TrackRect;
            double f = (x - t.Left) / t.Width;
            if (Neon.Rtl) f = 1 - f;
            Value = _min + Math.Max(0, Math.Min(1, f)) * (_max - _min);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !Enabled) return;
            Focus();
            _drag = true;
            Capture = true;
            SetFromX(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_drag) SetFromX(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _drag = false;
            Capture = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Enabled) Value = _value + (e.Delta > 0 ? _step : -_step);
        }

        protected override bool IsInputKey(Keys keyData) =>
            keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int dir = 0;
            if (e.KeyCode == Keys.Up) dir = 1;
            else if (e.KeyCode == Keys.Down) dir = -1;
            else if (e.KeyCode == Keys.Right) dir = Neon.Rtl ? -1 : 1;
            else if (e.KeyCode == Keys.Left) dir = Neon.Rtl ? 1 : -1;
            if (dir != 0) Value = _value + dir * _step;
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void Draw(Graphics g)
        {
            var head = new Rectangle(Neon.Px(4), 0, Width - Neon.Px(8), Neon.Px(24));
            Neon.Draw(g, Text, Font, head, Neon.Text, Neon.Start);
            Neon.Draw(g, Neon.Ltr(_format(_value)), Neon.Semi(9.5f), head, Neon.Cyan, Neon.End);
            if (!string.IsNullOrEmpty(Hint))
            {
                var hf = Neon.F(7.5f, FontStyle.Regular, "Consolas");
                int lw = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
                int hw = TextRenderer.MeasureText(g, Hint, hf, Size.Empty, TextFormatFlags.NoPadding).Width + Neon.Px(12);
                var hr = new RectangleF(head.X + lw + Neon.Px(8), Neon.Px(4), hw, Neon.Px(17));
                if (Neon.Rtl) hr.X = head.Right - lw - Neon.Px(8) - hw;
                using (var p = Neon.Round(hr, hr.Height / 2))
                {
                    using (var b = new SolidBrush(Neon.Card2)) g.FillPath(b, p);
                    using (var pen = new Pen(Neon.A(Neon.Cyan, 70), 1f)) g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, Hint, hf, Rectangle.Round(hr), Neon.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            var t = TrackRect;
            using (var p = Neon.Round(t, t.Height / 2))
            using (var b = new SolidBrush(Neon.Track))
                g.FillPath(b, p);

            double f = _max > _min ? (_value - _min) / (_max - _min) : 0;
            float kx = Neon.Rtl ? t.Right - (float)(f * t.Width) : t.Left + (float)(f * t.Width);
            var fill = Neon.Rtl ? new RectangleF(kx, t.Y, t.Right - kx, t.Height) : new RectangleF(t.X, t.Y, kx - t.X, t.Height);
            if (fill.Width > 1)
            {
                using (var p = Neon.Round(fill, t.Height / 2))
                {
                    Neon.Glow(g, p, Neon.Cyan, 0.55f);
                    using (var b = Neon.Grad(t, Neon.Rtl ? Neon.Magenta : Neon.Cyan, Neon.Rtl ? Neon.Cyan : Neon.Magenta))
                        g.FillPath(b, p);
                }
            }

            float kr = Neon.Px(Hover || _drag || Focused ? 10 : 9);
            var knob = new RectangleF(kx - kr, t.Y + t.Height / 2 - kr, kr * 2, kr * 2);
            using (var glow = new SolidBrush(Neon.A(Neon.Magenta, _drag ? 90 : 55)))
                g.FillEllipse(glow, RectangleF.Inflate(knob, Neon.Px(4), Neon.Px(4)));
            g.FillEllipse(Brushes.White, knob);
            using (var b = Neon.Grad(knob, Neon.Cyan, Neon.Magenta, 45))
            using (var pen = new Pen(b, Neon.Px(2.5f)))
                g.DrawEllipse(pen, RectangleF.Inflate(knob, -Neon.Px(1.5f), -Neon.Px(1.5f)));
        }
    }

    /// <summary>Rounded button: gradient (primary) or outlined (ghost).</summary>
    internal sealed class NeonButton : NeonControl
    {
        public bool Primary { get; set; }
        private bool _down;

        public NeonButton(string text, bool primary)
        {
            Text = text;
            Primary = primary;
            Height = Neon.Px(42);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _down = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _down = false;
            Invalidate();
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(Neon.Px(3), Neon.Px(3), Width - Neon.Px(6), Height - Neon.Px(6));
            if (_down) r.Inflate(-1, -1);
            using (var p = Neon.Round(r, r.Height / 2))
            {
                if (Primary)
                {
                    Neon.Glow(g, p, Neon.Magenta, Hover ? 1.2f : 0.7f);
                    using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta)) g.FillPath(b, p);
                    if (Hover)
                        using (var b = new SolidBrush(Neon.A(Color.White, 30))) g.FillPath(b, p);
                }
                else
                {
                    using (var b = new SolidBrush(Hover ? Neon.Mix(Neon.Card2, Neon.Purple, 0.25) : Neon.Card2)) g.FillPath(b, p);
                    using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta))
                    using (var pen = new Pen(b, Neon.Px(1.4f)))
                        g.DrawPath(pen, p);
                }
            }
            Neon.Draw(g, Text, Neon.Semi(9.75f), Rectangle.Round(r), Color.White, Neon.Center);
        }
    }

    /// <summary>Label + color swatch; opens the color picker.</summary>
    internal sealed class NeonColorButton : NeonControl
    {
        private Color _color;
        public event EventHandler ColorChanged;

        public NeonColorButton(string label, Color color)
        {
            Text = label;
            _color = color;
            Height = Neon.Px(42);
        }

        public Color Color
        {
            get => _color;
            set
            {
                _color = value;
                Invalidate();
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            using (var dlg = new ColorDialog { Color = _color, FullOpen = true, AnyColor = true })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                _color = dlg.Color;
                Invalidate();
                ColorChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(1, Neon.Px(2), Width - 2, Height - Neon.Px(4));
            using (var p = Neon.Round(r, r.Height / 2))
            {
                using (var b = new SolidBrush(Hover ? Neon.Mix(Neon.Card2, Neon.Purple, 0.2) : Neon.Card2)) g.FillPath(b, p);
                using (var pen = new Pen(Neon.Border, 1f)) g.DrawPath(pen, p);
            }
            float d = r.Height - Neon.Px(12);
            var sw = M(new RectangleF(r.Right - d - Neon.Px(7), r.Y + Neon.Px(6), d, d));
            using (var glow = new SolidBrush(Neon.A(_color, 90)))
                g.FillEllipse(glow, RectangleF.Inflate(sw, Neon.Px(3), Neon.Px(3)));
            using (var b = new SolidBrush(_color)) g.FillEllipse(b, sw);
            g.DrawEllipse(Pens.White, sw);
            var tr = M(new Rectangle(Neon.Px(14), 0, (int)(Width - d - Neon.Px(30)), Height));
            Neon.Draw(g, Text, Font, tr, Neon.Text, Neon.Start);
        }
    }

    /// <summary>Wrapped secondary text.</summary>
    internal sealed class NeonNote : NeonControl
    {
        public NeonNote(string text, int width)
        {
            Text = text;
            Cursor = Cursors.Default;
            Font = Neon.F(8.5f);
            Width = width;
            var flags = TextFormatFlags.WordBreak | (Neon.Rtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : 0);
            var size = TextRenderer.MeasureText(text, Font, new Size(width - Neon.Px(8), 0), flags);
            Height = size.Height + Neon.Px(6);
        }

        protected override void Draw(Graphics g)
        {
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding |
                        (Neon.Rtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left);
            Neon.Draw(g, Text, Font, new Rectangle(Neon.Px(4), Neon.Px(3), Width - Neon.Px(8), Height - Neon.Px(3)), Neon.Muted, flags);
        }
    }

    /// <summary>List of hotkeys: description at the start, key badge at the end.</summary>
    internal sealed class NeonKeyList : NeonControl
    {
        private readonly List<KeyValuePair<string, string>> _rows;

        public NeonKeyList(List<KeyValuePair<string, string>> rows)
        {
            _rows = rows;
            Cursor = Cursors.Default;
            Height = rows.Count * Neon.Px(24);
        }

        protected override void Draw(Graphics g)
        {
            int rh = Neon.Px(24);
            for (int i = 0; i < _rows.Count; i++)
            {
                int y = i * rh;
                var keyFont = Neon.F(8.25f, FontStyle.Regular, "Consolas");
                var ks = TextRenderer.MeasureText(_rows[i].Value, keyFont);
                var kr = M(new RectangleF(Width - ks.Width - Neon.Px(18), y + Neon.Px(3), ks.Width + Neon.Px(14), rh - Neon.Px(6)));
                using (var p = Neon.Round(kr, kr.Height / 2))
                {
                    using (var b = new SolidBrush(Neon.Card2)) g.FillPath(b, p);
                    using (var pen = new Pen(Neon.A(Neon.Cyan, 110), 1f)) g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, _rows[i].Value, keyFont, Rectangle.Round(kr), Neon.Cyan,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                var tr = M(new Rectangle(Neon.Px(2), y, (int)(Width - kr.Width - Neon.Px(14)), rh));
                Neon.Draw(g, _rows[i].Key, Neon.F(9f), tr, Neon.Text, Neon.Start);
            }
        }
    }

    /// <summary>The animated character (frames from the embedded sprite sheet).</summary>
    internal static class BoySprite
    {
        public const int FrameCount = 30;
        public const int FrameMs = 100;
        private static Bitmap[] _frames;

        public static Bitmap[] Frames
        {
            get
            {
                if (_frames == null) Load();
                return _frames;
            }
        }

        private static void Load()
        {
            try
            {
                using (var st = typeof(BoySprite).Assembly.GetManifestResourceStream("boy.png"))
                using (var sheet = new Bitmap(st))
                {
                    int fw = sheet.Width / FrameCount, fh = sheet.Height;
                    var frames = new Bitmap[FrameCount];
                    for (int i = 0; i < FrameCount; i++)
                    {
                        var f = new Bitmap(fw, fh, PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(f))
                            g.DrawImage(sheet, new Rectangle(0, 0, fw, fh), new Rectangle(i * fw, 0, fw, fh), GraphicsUnit.Pixel);
                        frames[i] = f;
                    }
                    _frames = frames;
                }
            }
            catch (Exception ex)
            {
                Log.Write("Sprite load failed: " + ex.Message);
                _frames = new Bitmap[0];
            }
        }

        public static int CurrentFrame => (int)((Environment.TickCount & int.MaxValue) / FrameMs % FrameCount);

        /// <summary>Draws a pulsing neon glow and the current frame, fitted to the bottom-centre of the area.</summary>
        public static void Draw(Graphics g, RectangleF area, float glowScale = 1f)
        {
            var frames = Frames;
            double t = (Environment.TickCount & int.MaxValue) / 1000.0;
            double k = (Math.Sin(t * 1.7) + 1) / 2;
            Color glow = Neon.Mix(Neon.Cyan, Neon.Magenta, k);

            float gw = area.Width * 0.92f * glowScale, gh = gw;
            var gr = new RectangleF(area.X + (area.Width - gw) / 2, area.Y + area.Height * 0.42f - gh / 2, gw, gh);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(gr);
                using (var b = new PathGradientBrush(path)
                {
                    CenterColor = Neon.A(glow, 120),
                    SurroundColors = new[] { Neon.A(glow, 0) }
                })
                    g.FillPath(b, path);
            }
            var ring = RectangleF.Inflate(gr, -gw * 0.2f, -gh * 0.2f);
            using (var pen = new Pen(Neon.A(glow, 140), Neon.Px(1.6f)))
                g.DrawEllipse(pen, ring);

            if (frames.Length == 0) return;
            var f = frames[CurrentFrame % frames.Length];
            float scale = Math.Min(area.Width / f.Width, area.Height / f.Height);
            float w = f.Width * scale, h = f.Height * scale;
            var dst = new RectangleF(area.X + (area.Width - w) / 2, area.Bottom - h, w, h);
            var oldMode = g.InterpolationMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(f, dst);
            g.InterpolationMode = oldMode;
        }
    }

    /// <summary>Bottom tab bar like a mobile app.</summary>
    internal sealed class NeonNav : NeonControl
    {
        private readonly string[] _labels;
        private readonly Action<Graphics, RectangleF, Color>[] _icons;
        private int _selected;
        private int _hover = -1;

        public event EventHandler SelectedIndexChanged;

        public NeonNav(string[] labels, Action<Graphics, RectangleF, Color>[] icons, int selected)
        {
            _labels = labels;
            _icons = icons;
            _selected = selected;
            BackColor = Neon.Bg;
            Height = Neon.Px(70);
        }

        public int SelectedIndex
        {
            get => _selected;
            set
            {
                if (_selected == value) return;
                _selected = value;
                Invalidate();
                SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private RectangleF Bar => new RectangleF(Neon.Px(12), Neon.Px(6), Width - Neon.Px(24), Height - Neon.Px(14));

        private RectangleF Slot(int i)
        {
            var b = Bar;
            float w = b.Width / _labels.Length;
            int visual = Neon.Rtl ? _labels.Length - 1 - i : i;
            return new RectangleF(b.X + visual * w, b.Y, w, b.Height);
        }

        private int IndexAt(Point p)
        {
            for (int i = 0; i < _labels.Length; i++) if (Slot(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = IndexAt(e.Location);
            if (h != _hover)
            {
                _hover = h;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = IndexAt(e.Location);
            if (i >= 0) SelectedIndex = i;
        }

        protected override void Draw(Graphics g)
        {
            var bar = Bar;
            using (var p = Neon.Round(bar, Neon.Px(22)))
            {
                using (var b = new SolidBrush(Neon.Card)) g.FillPath(b, p);
                using (var b = Neon.Grad(bar, Neon.A(Neon.Cyan, 110), Neon.A(Neon.Magenta, 110)))
                using (var pen = new Pen(b, 1f))
                    g.DrawPath(pen, p);
            }
            for (int i = 0; i < _labels.Length; i++)
            {
                var s = Slot(i);
                bool sel = i == _selected;
                var pill = new RectangleF(s.X + s.Width / 2 - Neon.Px(22), s.Y + Neon.Px(5), Neon.Px(44), Neon.Px(26));
                if (sel)
                {
                    using (var p = Neon.Round(pill, pill.Height / 2))
                    {
                        Neon.Glow(g, p, Neon.Purple, 0.9f);
                        using (var b = Neon.Grad(pill, Neon.A(Neon.Cyan, 70), Neon.A(Neon.Magenta, 70))) g.FillPath(b, p);
                    }
                }
                else if (i == _hover)
                {
                    using (var p = Neon.Round(pill, pill.Height / 2))
                    using (var b = new SolidBrush(Neon.A(Color.White, 16)))
                        g.FillPath(b, p);
                }
                var ir = RectangleF.Inflate(pill, -Neon.Px(11), -Neon.Px(4));
                _icons[i](g, ir, sel ? Color.White : Neon.Muted);
                var tr = new Rectangle((int)s.X, (int)(pill.Bottom + Neon.Px(2)), (int)s.Width, Neon.Px(18));
                Neon.Draw(g, _labels[i], sel ? Neon.Semi(8.5f) : Neon.F(8.5f), tr, sel ? Neon.Cyan : Neon.Muted, Neon.Center);
            }
        }
    }

    /// <summary>Little vector icons used by the chips and the tab bar.</summary>
    internal static class Icons
    {
        private static Pen P(Color c, float w = 1.8f) => new Pen(c, Neon.Px(w)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };

        private static RectangleF Fit(RectangleF box, float aspect)
        {
            float w = box.Width, h = w / aspect;
            if (h > box.Height)
            {
                h = box.Height;
                w = h * aspect;
            }
            return new RectangleF(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        }

        public static void Shape(Graphics g, RectangleF box, Color c, LensShape shape)
        {
            using (var pen = P(c, 2f))
            {
                switch (shape)
                {
                    case LensShape.Circle:
                        g.DrawEllipse(pen, Fit(box, 1f));
                        break;
                    case LensShape.Square:
                        g.DrawRectangle(pen, Rectangle.Round(Fit(box, 1f)));
                        break;
                    case LensShape.Rectangle:
                        g.DrawRectangle(pen, Rectangle.Round(Fit(box, 1.6f)));
                        break;
                    case LensShape.Rounded:
                    {
                        var r = Fit(box, 1.6f);
                        using (var p = Neon.Round(r, r.Height * 0.28f)) g.DrawPath(pen, p);
                        break;
                    }
                    case LensShape.Ellipse:
                        g.DrawEllipse(pen, Fit(box, 1.7f));
                        break;
                    case LensShape.Pill:
                    {
                        var r = Fit(box, 2.4f);
                        using (var p = Neon.Round(r, r.Height / 2)) g.DrawPath(pen, p);
                        break;
                    }
                    case LensShape.Strip:
                    {
                        var r = Fit(box, 3.6f);
                        using (var p = Neon.Round(r, r.Height * 0.25f)) g.DrawPath(pen, p);
                        using (var thin = P(Neon.A(c, 160), 1.2f))
                            g.DrawLine(thin, r.X + r.Width * 0.18f, r.Y + r.Height / 2, r.Right - r.Width * 0.18f, r.Y + r.Height / 2);
                        break;
                    }
                }
            }
        }

        public static void Frame(Graphics g, RectangleF box, Color c, FrameStyle style)
        {
            var r = Fit(box, 1f);
            r.Inflate(-Neon.Px(2), -Neon.Px(2));
            switch (style)
            {
                case FrameStyle.Static:
                    using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta, 45))
                    using (var pen = new Pen(b, Neon.Px(4)))
                        g.DrawEllipse(pen, r);
                    break;
                case FrameStyle.Animated:
                    using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta, 45))
                    using (var pen = new Pen(b, Neon.Px(4)))
                        g.DrawArc(pen, r, 20, 270);
                    using (var pen = P(c, 2f))
                    {
                        float cx = r.X + r.Width / 2 + (float)Math.Cos(Math.PI * 290 / 180) * r.Width / 2;
                        float cy = r.Y + r.Height / 2 + (float)Math.Sin(Math.PI * 290 / 180) * r.Height / 2;
                        g.DrawLine(pen, cx, cy, cx + Neon.Px(5), cy - Neon.Px(1));
                        g.DrawLine(pen, cx, cy, cx + Neon.Px(1), cy + Neon.Px(5));
                    }
                    break;
                case FrameStyle.Pulse:
                    using (var pen = new Pen(Neon.Magenta, Neon.Px(3))) g.DrawEllipse(pen, RectangleF.Inflate(r, -Neon.Px(4), -Neon.Px(4)));
                    using (var pen = new Pen(Neon.A(Neon.Magenta, 110), Neon.Px(1.5f))) g.DrawEllipse(pen, r);
                    break;
                default:
                    for (int i = 0; i < 6; i++)
                        using (var pen = new Pen(MagniGlow.LensForm.FromHue(i / 6.0), Neon.Px(4)))
                            g.DrawArc(pen, r, i * 60, 62);
                    break;
            }
        }

        public static void TwoColors(Graphics g, RectangleF box, Color a, Color b)
        {
            var r = Fit(box, 1.7f);
            float d = r.Height;
            var c1 = new RectangleF(r.X, r.Y, d, d);
            var c2 = new RectangleF(r.Right - d, r.Y, d, d);
            using (var br = new SolidBrush(b)) g.FillEllipse(br, c2);
            using (var br = new SolidBrush(a)) g.FillEllipse(br, c1);
            using (var pen = new Pen(Neon.Card2, Neon.Px(1.5f))) g.DrawEllipse(pen, c1);
        }

        // Tab bar icons
        public static void Lens(Graphics g, RectangleF box, Color c)
        {
            var r = Fit(box, 1f);
            using (var pen = P(c, 2f))
            {
                var e = new RectangleF(r.X, r.Y, r.Width * 0.7f, r.Height * 0.7f);
                g.DrawEllipse(pen, e);
                g.DrawLine(pen, e.Right - e.Width * 0.12f, e.Bottom - e.Height * 0.12f, r.Right, r.Bottom);
            }
        }

        public static void SizeTab(Graphics g, RectangleF box, Color c)
        {
            var r = Fit(box, 1.25f);
            using (var pen = P(c, 2f))
            {
                using (var p = Neon.Round(r, Neon.Px(3))) g.DrawPath(pen, p);
                float a = r.Width * 0.22f;
                float x1 = r.X + r.Width * 0.25f, y1 = r.Bottom - r.Height * 0.28f;
                float x2 = r.Right - r.Width * 0.25f, y2 = r.Y + r.Height * 0.28f;
                g.DrawLine(pen, x1, y1, x2, y2);
                g.DrawLine(pen, x2, y2, x2 - a, y2);
                g.DrawLine(pen, x2, y2, x2, y2 + a);
                g.DrawLine(pen, x1, y1, x1 + a, y1);
                g.DrawLine(pen, x1, y1, x1, y1 - a);
            }
        }

        public static void FrameTab(Graphics g, RectangleF box, Color c)
        {
            var r = Fit(box, 1f);
            using (var pen = P(c, 2f))
            {
                g.DrawEllipse(pen, r);
                g.DrawEllipse(pen, RectangleF.Inflate(r, -r.Width * 0.24f, -r.Height * 0.24f));
            }
        }

        public static void Gear(Graphics g, RectangleF box, Color c)
        {
            var r = Fit(box, 1f);
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, ro = r.Width / 2, ri = ro * 0.62f;
            using (var pen = P(c, 2f))
            {
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    g.DrawLine(pen, cx + (float)Math.Cos(a) * ri, cy + (float)Math.Sin(a) * ri,
                        cx + (float)Math.Cos(a) * ro, cy + (float)Math.Sin(a) * ro);
                }
                g.DrawEllipse(pen, cx - ri, cy - ri, ri * 2, ri * 2);
                g.DrawEllipse(pen, cx - ri * 0.35f, cy - ri * 0.35f, ri * 0.7f, ri * 0.7f);
            }
        }

        public static void Info(Graphics g, RectangleF box, Color c)
        {
            var r = Fit(box, 1f);
            using (var pen = P(c, 2f))
            {
                g.DrawEllipse(pen, r);
                float cx = r.X + r.Width / 2;
                g.DrawLine(pen, cx, r.Y + r.Height * 0.45f, cx, r.Bottom - r.Height * 0.24f);
            }
            using (var b = new SolidBrush(c))
                g.FillEllipse(b, r.X + r.Width / 2 - Neon.Px(1.4f), r.Y + r.Height * 0.24f, Neon.Px(2.8f), Neon.Px(2.8f));
        }
    }

    /// <summary>Dark neon look for the tray menu.</summary>
    internal sealed class NeonMenuRenderer : ToolStripProfessionalRenderer
    {
        public NeonMenuRenderer() : base(new NeonColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Neon.Cyan : e.Item.Selected ? Color.White : Neon.Text;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Neon.Cyan;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            Neon.HQ(g);
            var r = e.ImageRectangle;
            r.Inflate(-1, -1);
            using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta, 45)) g.FillEllipse(b, r);
            using (var pen = new Pen(Color.White, Math.Max(1.6f, r.Width / 8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, r.X + r.Width * 0.27f, r.Y + r.Height * 0.52f, r.X + r.Width * 0.44f, r.Y + r.Height * 0.69f);
                g.DrawLine(pen, r.X + r.Width * 0.44f, r.Y + r.Height * 0.69f, r.X + r.Width * 0.74f, r.Y + r.Height * 0.33f);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var r = e.Item.ContentRectangle;
            int y = r.Y + r.Height / 2;
            using (var b = Neon.Grad(new RectangleF(r.X, y, Math.Max(1, r.Width), 1), Neon.A(Neon.Cyan, 90), Neon.A(Neon.Magenta, 90)))
            using (var pen = new Pen(b, 1f))
                e.Graphics.DrawLine(pen, r.X + 8, y, r.Right - 8, y);
        }

        private sealed class NeonColors : ProfessionalColorTable
        {
            private static readonly Color Sel = Color.FromArgb(0x33, 0x25, 0x66);
            public override Color ToolStripDropDownBackground => Neon.Card;
            public override Color ImageMarginGradientBegin => Neon.Card;
            public override Color ImageMarginGradientMiddle => Neon.Card;
            public override Color ImageMarginGradientEnd => Neon.Card;
            public override Color MenuBorder => Neon.Purple;
            public override Color MenuItemBorder => Neon.Magenta;
            public override Color MenuItemSelected => Sel;
            public override Color MenuItemSelectedGradientBegin => Sel;
            public override Color MenuItemSelectedGradientEnd => Sel;
            public override Color MenuItemPressedGradientBegin => Sel;
            public override Color MenuItemPressedGradientEnd => Sel;
            public override Color SeparatorDark => Neon.Border;
            public override Color SeparatorLight => Neon.Card;
            public override Color CheckBackground => Neon.Card;
            public override Color CheckSelectedBackground => Sel;
            public override Color CheckPressedBackground => Sel;
        }
    }
}
