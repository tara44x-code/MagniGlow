using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static MagniGlow.NativeMethods;

namespace MagniGlow
{
    /// <summary>
    /// The lens: a top-most layered host window that paints the frame, with a Windows
    /// "Magnifier" child control inside it that shows the magnified screen.
    /// </summary>
    internal sealed class LensForm : Form
    {
        private Settings _s;
        private IntPtr _mag = IntPtr.Zero;
        private MagnifierSubclass _magSub;
        private bool _magCursor;
        private readonly Timer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastTime;
        private double _zoomCur;
        private double _phase;
        private int _ticks;
        private bool _clickThrough = true;
        private bool _layingOut;
        private bool _areaLocked;
        private POINT _areaCenter;
        private ColorMode? _appliedColors;
        private bool? _appliedSmoothing;
        private RECT _lastSource;
        private bool _sourceValid;

        public event EventHandler MenuRequested;
        public event EventHandler PinToggleRequested;
        public event EventHandler BoundsCommitted;
        public event Action<int> WheelZoom;

        public LensForm(Settings settings)
        {
            _s = settings;
            _zoomCur = settings.Zoom;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            ControlBox = false;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            Text = "MagniGlow Lens";
            BackColor = Color.Black;
            MinimumSize = new Size(Settings.MinSize, Settings.MinSize);
            MaximumSize = new Size(Settings.MaxSize, Settings.MaxSize);
            Size = new Size(settings.Width, settings.Shape == LensShape.Circle ? settings.Width : settings.Height);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            _timer = new Timer { Interval = 15 };
            _timer.Tick += OnTick;
        }

        public IntPtr MagnifierHandle => _mag;
        public int Ticks => _ticks;
        /// <summary>Total time spent inside the frame update (for diagnostics).</summary>
        public double WorkSeconds { get; private set; }
        public double SourceSeconds { get; private set; }
        public double InvalidateSeconds { get; private set; }
        public int SourceCalls { get; private set; }
        public bool AreaLocked => _areaLocked;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE;
                if (_clickThrough) cp.ExStyle |= WS_EX_TRANSPARENT;
                return cp;
            }
        }

        // ------------------------------------------------------------------ lifecycle

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetLayeredWindowAttributes(Handle, 0, 255, LWA_ALPHA);
            CreateMagnifier();
            ApplySettings(_s);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _timer.Stop();
            DestroyMagnifier();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }

        private void CreateMagnifier()
        {
            DestroyMagnifier();
            int style = WS_CHILD | WS_VISIBLE | (_s.ShowCursor ? MS_SHOWMAGNIFIEDCURSOR : 0);
            _mag = CreateWindowEx(0, "Magnifier", "MagniGlowView", style, 0, 0, 10, 10,
                Handle, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero);
            if (_mag == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateWindowEx(Magnifier) failed");

            _magCursor = _s.ShowCursor;
            _magSub = new MagnifierSubclass();
            _magSub.AssignHandle(_mag);

            // Never magnify our own lens (otherwise we would see a lens inside the lens).
            MagSetWindowFilterList(_mag, MW_FILTERMODE_EXCLUDE, 1, new[] { Handle });

            _appliedColors = null;
            _appliedSmoothing = null;
            _sourceValid = false;
            ApplyTransform();
            UpdateRegions();
        }

        private void DestroyMagnifier()
        {
            if (_magSub != null)
            {
                _magSub.ReleaseHandle();
                _magSub = null;
            }
            if (_mag != IntPtr.Zero)
            {
                DestroyWindow(_mag);
                _mag = IntPtr.Zero;
            }
        }

        // ------------------------------------------------------------------ public API

        public void ApplySettings(Settings s)
        {
            _s = s;
            if (!IsHandleCreated) return;
            if (_mag == IntPtr.Zero || _magCursor != s.ShowCursor) CreateMagnifier();
            ApplyColorEffect();
            ApplySmoothing();
            UpdateClickThrough();
            LayoutLens();
            Invalidate();
        }

        public void ShowLens()
        {
            if (!Visible) Show();
            _lastTime = _clock.Elapsed.TotalSeconds;
            _timer.Start();
            OnTick(this, EventArgs.Empty);
        }

        public void HideLens()
        {
            _timer.Stop();
            if (Visible) Hide();
        }

        /// <summary>Freezes (or releases) the magnified area at the current cursor position.</summary>
        public bool ToggleAreaLock()
        {
            if (!_areaLocked && !GetCursorPos(out _areaCenter)) return false;
            _areaLocked = !_areaLocked;
            return _areaLocked;
        }

        /// <summary>Freezes the magnified area at a given screen point (used by the self-test).</summary>
        internal void LockAreaAt(Point screenPoint)
        {
            _areaCenter = new POINT { X = screenPoint.X, Y = screenPoint.Y };
            _areaLocked = true;
        }

        // ------------------------------------------------------------------ layout

        private int Thickness(int w, int h) => Math.Max(0, Math.Min(_s.FrameThickness, Math.Min(w, h) / 4));

        private static int Radius(int w, int h) => Math.Min(32, Math.Min(w, h) / 4);

        private Size TargetSize() =>
            new Size(_s.Width, _s.Shape == LensShape.Circle ? _s.Width : _s.Height);

        private void LayoutLens()
        {
            if (_layingOut) return;
            _layingOut = true;
            try
            {
                Size sz = TargetSize();
                Point loc;
                if (_s.Mode == LensMode.Fixed)
                {
                    EnsureFixedPosition(sz);
                    loc = new Point(_s.FixedX, _s.FixedY);
                }
                else
                {
                    GetCursorPos(out POINT p);
                    loc = new Point(p.X - sz.Width / 2, p.Y - sz.Height / 2);
                }
                Bounds = new Rectangle(loc, sz);
            }
            finally
            {
                _layingOut = false;
            }
            UpdateRegions();
        }

        /// <summary>Makes sure the fixed lens is on a visible screen; otherwise puts it top-right.</summary>
        private void EnsureFixedPosition(Size sz)
        {
            bool onScreen = false;
            if (_s.FixedX != int.MinValue && _s.FixedY != int.MinValue)
            {
                var r = new Rectangle(_s.FixedX, _s.FixedY, sz.Width, sz.Height);
                r.Inflate(-20, -20);
                onScreen = Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r));
            }
            if (!onScreen)
            {
                GetCursorPos(out POINT p);
                var wa = Screen.FromPoint(new Point(p.X, p.Y)).WorkingArea;
                _s.FixedX = Math.Max(wa.Left, wa.Right - sz.Width - 40);
                _s.FixedY = wa.Top + 40;
            }
        }

        private void UpdateRegions()
        {
            if (!IsHandleCreated || _mag == IntPtr.Zero) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;

            int t = Thickness(w, h);
            int iw = Math.Max(1, w - 2 * t), ih = Math.Max(1, h - 2 * t);
            SetWindowPos(_mag, IntPtr.Zero, t, t, iw, ih, SWP_NOZORDER | SWP_NOACTIVATE);

            IntPtr outer, inner;
            switch (_s.Shape)
            {
                case LensShape.Circle:
                    outer = CreateEllipticRgn(0, 0, w + 1, h + 1);
                    inner = CreateEllipticRgn(0, 0, iw + 1, ih + 1);
                    break;
                case LensShape.Rounded:
                    int r = Radius(w, h);
                    int ir = Math.Max(0, r - t);
                    outer = CreateRoundRectRgn(0, 0, w + 1, h + 1, 2 * r, 2 * r);
                    inner = ir > 0 ? CreateRoundRectRgn(0, 0, iw + 1, ih + 1, 2 * ir, 2 * ir) : CreateRectRgn(0, 0, iw, ih);
                    break;
                default:
                    outer = CreateRectRgn(0, 0, w, h);
                    inner = CreateRectRgn(0, 0, iw, ih);
                    break;
            }
            // The system owns the regions after SetWindowRgn succeeds.
            SetWindowRgn(Handle, outer, true);
            SetWindowRgn(_mag, inner, true);
            Invalidate();
        }

        private void UpdateClickThrough()
        {
            bool ct = _s.Mode == LensMode.Follow || _s.Pinned;
            _clickThrough = ct;
            int ex = GetWindowLong(Handle, GWL_EXSTYLE);
            int nex = ct ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
            if (nex != ex) SetWindowLong(Handle, GWL_EXSTYLE, nex);
        }

        // ------------------------------------------------------------------ magnifier

        private void ApplyTransform()
        {
            if (_mag == IntPtr.Zero) return;
            float z = (float)_zoomCur;
            var m = new MAGTRANSFORM { v = new[] { z, 0f, 0f, 0f, z, 0f, 0f, 0f, 1f } };
            MagSetWindowTransform(_mag, ref m);
        }

        private void ApplyColorEffect()
        {
            if (_mag == IntPtr.Zero || _appliedColors == _s.Colors) return;
            float[] m;
            switch (_s.Colors)
            {
                case ColorMode.Inverted:
                    m = new float[]
                    {
                        -1, 0, 0, 0, 0,
                        0, -1, 0, 0, 0,
                        0, 0, -1, 0, 0,
                        0, 0, 0, 1, 0,
                        1, 1, 1, 0, 1
                    };
                    break;
                case ColorMode.Grayscale:
                    m = new float[]
                    {
                        0.299f, 0.299f, 0.299f, 0, 0,
                        0.587f, 0.587f, 0.587f, 0, 0,
                        0.114f, 0.114f, 0.114f, 0, 0,
                        0, 0, 0, 1, 0,
                        0, 0, 0, 0, 1
                    };
                    break;
                case ColorMode.InvertedGray:
                    m = new float[]
                    {
                        -0.299f, -0.299f, -0.299f, 0, 0,
                        -0.587f, -0.587f, -0.587f, 0, 0,
                        -0.114f, -0.114f, -0.114f, 0, 0,
                        0, 0, 0, 1, 0,
                        1, 1, 1, 0, 1
                    };
                    break;
                default:
                    m = new float[]
                    {
                        1, 0, 0, 0, 0,
                        0, 1, 0, 0, 0,
                        0, 0, 1, 0, 0,
                        0, 0, 0, 1, 0,
                        0, 0, 0, 0, 1
                    };
                    break;
            }
            var effect = new MAGCOLOREFFECT { transform = m };
            MagSetColorEffect(_mag, ref effect);
            _appliedColors = _s.Colors;
        }

        private void ApplySmoothing()
        {
            if (_mag == IntPtr.Zero || _appliedSmoothing == _s.Smoothing) return;
            try
            {
                MagSetLensUseBitmapSmoothing(_mag, _s.Smoothing);
            }
            catch (EntryPointNotFoundException)
            {
                // Windows 7 / 8: not available, ignore.
            }
            _appliedSmoothing = _s.Smoothing;
        }

        private void UpdateSource(POINT center)
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int t = Thickness(w, h);
            int iw = w - 2 * t, ih = h - 2 * t;
            if (iw <= 0 || ih <= 0) return;

            int sw = Math.Max(1, (int)Math.Round(iw / _zoomCur));
            int sh = Math.Max(1, (int)Math.Round(ih / _zoomCur));
            Rectangle vs = SystemInformation.VirtualScreen;

            int left = center.X - sw / 2;
            int top = center.Y - sh / 2;
            left = Math.Max(vs.Left, Math.Min(left, vs.Right - sw));
            top = Math.Max(vs.Top, Math.Min(top, vs.Bottom - sh));

            var rect = new RECT { Left = left, Top = top, Right = left + sw, Bottom = top + sh };
            if (_sourceValid && rect.Left == _lastSource.Left && rect.Top == _lastSource.Top &&
                rect.Right == _lastSource.Right && rect.Bottom == _lastSource.Bottom) return;
            MagSetWindowSource(_mag, rect);
            SourceCalls++;
            _lastSource = rect;
            _sourceValid = true;
        }

        // ------------------------------------------------------------------ animation loop

        private void OnTick(object sender, EventArgs e)
        {
            if (!IsHandleCreated || _mag == IntPtr.Zero) return;
            _ticks++;

            double now = _clock.Elapsed.TotalSeconds;
            double dt = Math.Min(0.1, Math.Max(0, now - _lastTime));
            _lastTime = now;

            // Smooth zoom animation toward the target zoom.
            double target = _s.Zoom;
            if (Math.Abs(_zoomCur - target) > 0.0005)
            {
                _zoomCur += (target - _zoomCur) * Math.Min(1.0, dt * 14.0);
                if (Math.Abs(_zoomCur - target) < 0.003) _zoomCur = target;
                ApplyTransform();
            }

            if (!GetCursorPos(out POINT p)) return; // e.g. secure desktop

            if (_s.Mode == LensMode.Follow)
            {
                int x = p.X - Width / 2, y = p.Y - Height / 2;
                if (x != Left || y != Top)
                    SetWindowPos(Handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            }
            else if (_ticks % 120 == 0)
            {
                // Stay above windows that became top-most later.
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            }

            double t0 = _clock.Elapsed.TotalSeconds;
            UpdateSource(_areaLocked ? _areaCenter : p);
            double t1 = _clock.Elapsed.TotalSeconds;
            InvalidateRect(_mag, IntPtr.Zero, true);
            double t2 = _clock.Elapsed.TotalSeconds;
            SourceSeconds += t1 - t0;
            InvalidateSeconds += t2 - t1;

            if (_s.Frame != FrameStyle.Static && _s.FrameThickness > 0)
            {
                _phase = (_phase + dt * _s.AnimationSpeed * 0.08) % 1.0;
                if ((_ticks & 1) == 0) Invalidate();
            }

            WorkSeconds += _clock.Elapsed.TotalSeconds - now;
        }

        // ------------------------------------------------------------------ frame painting

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Everything is painted in OnPaint.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var rc = ClientRectangle;
            if (rc.Width <= 0 || rc.Height <= 0) return;

            int t = Thickness(rc.Width, rc.Height);
            if (t <= 0)
            {
                g.Clear(Color.Black);
                return;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = CreateFrameBrush(rc))
                g.FillRectangle(b, rc);

            int r = Radius(rc.Width, rc.Height);

            // Soft light line on the outer edge.
            using (var outerPath = ShapePath(new RectangleF(0.75f, 0.75f, rc.Width - 1.5f, rc.Height - 1.5f), r))
            using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f))
                g.DrawPath(pen, outerPath);

            // Dark line on the inner edge gives the frame depth.
            float ir = Math.Max(0, r - t);
            using (var innerPath = ShapePath(new RectangleF(t - 1f, t - 1f, rc.Width - 2 * t + 2f, rc.Height - 2 * t + 2f), ir))
            using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), 2f))
                g.DrawPath(pen, innerPath);
        }

        private GraphicsPath ShapePath(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;
            switch (_s.Shape)
            {
                case LensShape.Circle:
                    p.AddEllipse(r);
                    break;
                case LensShape.Rounded when radius > 0.5f:
                    float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
                    p.AddArc(r.X, r.Y, d, d, 180, 90);
                    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                    p.CloseFigure();
                    break;
                default:
                    p.AddRectangle(r);
                    break;
            }
            return p;
        }

        private Brush CreateFrameBrush(Rectangle rc)
        {
            Color c1 = _s.FrameColor1, c2 = _s.FrameColor2;
            float angle = (float)(_phase * 360.0);
            switch (_s.Frame)
            {
                case FrameStyle.Pulse:
                {
                    double k = (Math.Sin(_phase * 2 * Math.PI) + 1) / 2;
                    return new SolidBrush(Lerp(c1, c2, k));
                }
                case FrameStyle.Animated:
                {
                    var br = new LinearGradientBrush(rc, c1, c2, angle);
                    br.SetBlendTriangularShape(0.5f);
                    return br;
                }
                case FrameStyle.Rainbow:
                {
                    var br = new LinearGradientBrush(rc, Color.Red, Color.Blue, angle);
                    var cb = new ColorBlend(7);
                    for (int i = 0; i < 7; i++)
                    {
                        cb.Colors[i] = FromHue((i / 6.0 + _phase) % 1.0);
                        cb.Positions[i] = i / 6f;
                    }
                    br.InterpolationColors = cb;
                    return br;
                }
                default: // Static two-color gradient
                {
                    var br = new LinearGradientBrush(rc, c1, c2, 45f);
                    br.SetBlendTriangularShape(0.5f);
                    return br;
                }
            }
        }

        private static Color Lerp(Color a, Color b, double k)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * k),
                (int)(a.G + (b.G - a.G) * k),
                (int)(a.B + (b.B - a.B) * k));
        }

        private static Color FromHue(double h)
        {
            double x = h * 6.0;
            int i = (int)Math.Floor(x) % 6;
            double f = x - Math.Floor(x);
            int up = (int)(255 * f), down = (int)(255 * (1 - f));
            switch (i)
            {
                case 0: return Color.FromArgb(255, up, 0);
                case 1: return Color.FromArgb(down, 255, 0);
                case 2: return Color.FromArgb(0, 255, up);
                case 3: return Color.FromArgb(0, down, 255);
                case 4: return Color.FromArgb(up, 0, 255);
                default: return Color.FromArgb(255, 0, down);
            }
        }

        // ------------------------------------------------------------------ mouse (fixed, unpinned mode)

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (!IsHandleCreated) return;
            if (!_layingOut)
            {
                // User resized the lens with the mouse.
                _s.Width = Width;
                if (_s.Shape != LensShape.Circle) _s.Height = Height;
            }
            UpdateRegions();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!_clickThrough && e.Delta != 0) WheelZoom?.Invoke(e.Delta > 0 ? 1 : -1);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)MA_NOACTIVATE;
                    return;

                case WM_NCHITTEST:
                    if (!_clickThrough)
                    {
                        m.Result = (IntPtr)HitTest(m.LParam);
                        return;
                    }
                    break;

                case WM_NCLBUTTONDBLCLK:
                    PinToggleRequested?.Invoke(this, EventArgs.Empty);
                    return;

                case WM_NCRBUTTONUP:
                    MenuRequested?.Invoke(this, EventArgs.Empty);
                    return;

                case WM_SIZING:
                    base.WndProc(ref m);
                    if (_s.Shape == LensShape.Circle && m.LParam != IntPtr.Zero)
                    {
                        var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                        int side = Math.Max(r.Right - r.Left, r.Bottom - r.Top);
                        side = Util.Clamp(side, Settings.MinSize, Settings.MaxSize);
                        r.Right = r.Left + side;
                        r.Bottom = r.Top + side;
                        Marshal.StructureToPtr(r, m.LParam, false);
                        m.Result = (IntPtr)1;
                    }
                    return;

                case WM_EXITSIZEMOVE:
                    base.WndProc(ref m);
                    if (_s.Mode == LensMode.Fixed)
                    {
                        _s.FixedX = Left;
                        _s.FixedY = Top;
                    }
                    BoundsCommitted?.Invoke(this, EventArgs.Empty);
                    return;
            }
            base.WndProc(ref m);
        }

        private int HitTest(IntPtr lParam)
        {
            long lp = lParam.ToInt64();
            var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int w = ClientSize.Width, h = ClientSize.Height;
            int g = Math.Max(10, Thickness(w, h) + 2);

            if (_s.Shape == LensShape.Circle)
            {
                double dx = pt.X - w / 2.0, dy = pt.Y - h / 2.0;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist >= w / 2.0 - g && dx > 0 && dy > 0) return HTBOTTOMRIGHT;
                return HTCAPTION;
            }

            bool left = pt.X < g, right = pt.X >= w - g, top = pt.Y < g, bottom = pt.Y >= h - g;
            if (top && left) return HTTOPLEFT;
            if (top && right) return HTTOPRIGHT;
            if (bottom && left) return HTBOTTOMLEFT;
            if (bottom && right) return HTBOTTOMRIGHT;
            if (left) return HTLEFT;
            if (right) return HTRIGHT;
            if (top) return HTTOP;
            if (bottom) return HTBOTTOM;
            return HTCAPTION;
        }

        /// <summary>Lets mouse input pass from the magnifier control to the lens window.</summary>
        private sealed class MagnifierSubclass : NativeWindow
        {
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == WM_NCHITTEST)
                {
                    m.Result = (IntPtr)HTTRANSPARENT;
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }
}
