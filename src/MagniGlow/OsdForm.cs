using System;
using System.Drawing;
using System.Windows.Forms;
using MagniGlow.UI;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    /// <summary>Small neon bubble that shows feedback (size, zoom, mode) next to the lens.</summary>
    internal sealed class OsdForm : Form
    {
        private string _title = "";
        private string _sub = "";
        private Size _regionSize;
        private readonly Timer _hide = new Timer();

        public OsdForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Neon.Bg;
            Text = "MagniGlow OSD";
            Size = new Size(10, 10);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            _hide.Tick += (o, e) => HideNow();
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, 240, LWA_ALPHA);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hide.Dispose();
            base.Dispose(disposing);
        }

        /// <summary>Shows the bubble below (or above) the anchor. ms = 0 keeps it until HideNow().</summary>
        public void ShowAt(string title, string sub, Rectangle anchor, int ms)
        {
            _title = title ?? "";
            _sub = sub ?? "";
            var tf = Neon.Semi(12f);
            var sf = Neon.F(8.5f);
            var flags = TextFormatFlags.NoPadding | (L.Rtl ? TextFormatFlags.RightToLeft : 0);
            Size ts = TextRenderer.MeasureText(_title, tf, Size.Empty, flags);
            Size ss = _sub.Length > 0 ? TextRenderer.MeasureText(_sub, sf, Size.Empty, flags) : Size.Empty;
            int w = Math.Max(ts.Width, ss.Width) + Neon.Px(44);
            int h = ts.Height + (ss.Height > 0 ? ss.Height + Neon.Px(4) : 0) + Neon.Px(20);

            var wa = Screen.FromRectangle(anchor).WorkingArea;
            int x = anchor.Left + anchor.Width / 2 - w / 2;
            int y = anchor.Bottom + Neon.Px(12);
            if (y + h > wa.Bottom) y = anchor.Top - h - Neon.Px(12);
            if (y < wa.Top) y = wa.Top + Neon.Px(12);
            x = Math.Max(wa.Left + 8, Math.Min(x, wa.Right - w - 8));

            Bounds = new Rectangle(x, y, w, h);
            if (_regionSize != Size)
            {
                _regionSize = Size;
                var old = Region;
                using (var p = Neon.Round(new RectangleF(0, 0, w, h), h / 2f))
                    Region = new Region(p);
                old?.Dispose();
            }
            if (!Visible) Show();
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            Invalidate();

            _hide.Stop();
            if (ms > 0)
            {
                _hide.Interval = ms;
                _hide.Start();
            }
        }

        public void HideNow()
        {
            _hide.Stop();
            if (Visible) Hide();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Neon.HQ(g);
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (var b = Neon.Grad(r, Neon.Card2, Neon.Bg2, 90)) g.FillRectangle(b, ClientRectangle);
            using (var p = Neon.Round(new RectangleF(1, 1, Width - 3, Height - 3), (Height - 3) / 2f))
            using (var b = Neon.Grad(r, Neon.Cyan, Neon.Magenta))
            using (var pen = new Pen(b, Neon.Px(1.6f)))
                g.DrawPath(pen, p);

            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding |
                        (L.Rtl ? TextFormatFlags.RightToLeft : 0);
            if (_sub.Length == 0)
            {
                TextRenderer.DrawText(g, _title, Neon.Semi(12f), ClientRectangle, Color.White, flags);
                return;
            }
            int th = TextRenderer.MeasureText(_title, Neon.Semi(12f)).Height;
            int top = Neon.Px(10);
            TextRenderer.DrawText(g, _title, Neon.Semi(12f), new Rectangle(0, top, Width, th), Color.White, flags);
            TextRenderer.DrawText(g, _sub, Neon.F(8.5f), new Rectangle(0, top + th + Neon.Px(2), Width, Height - th - top - Neon.Px(10)),
                Neon.Cyan, flags);
        }
    }
}
