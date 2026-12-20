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
        private const int WM_ENTERSIZEMOVE = 0x0231;
        private const int WMSZ_LEFT = 1, WMSZ_RIGHT = 2, WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5,
            WMSZ_BOTTOM = 6, WMSZ_BOTTOMLEFT = 7;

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
        private bool _resizeMode;
        private double _sizeAspect = 1;
        private POINT _areaCenter;
        private ColorMode? _appliedColors;
        private bool? _appliedSmoothing;
        private RECT _lastSource;
        private bool _sourceValid;
        private readonly System.Collections.Generic.List<IntPtr> _excluded = new System.Collections.Generic.List<IntPtr>();

        public event EventHandler MenuRequested;
        public event EventHandler PinToggleRequested;
        public event EventHandler ResizeModeExitRequested;
        public event EventHandler BoundsCommitted;
        public event EventHandler UserChangingBounds;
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
            Size = TargetSize();
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);

            _timer = new Timer { Interval = 15 };
            _timer.Tick += OnTick;
        }

        public IntPtr MagnifierHandle => _mag;
        public int Ticks => _ticks;
        public bool AreaLocked => _areaLocked;
        public bool InResizeMode => _resizeMode;

        /// <summary>Diagnostics for the self-test.</summary>
        public double WorkSeconds { get; private set; }
        public double SourceSeconds { get; private set; }
        public double InvalidateSeconds { get; private set; }
        public int SourceCalls { get; private set; }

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

            ApplyFilterList();

            _appliedColors = null;
            _appliedSmoothing = null;
            _sourceValid = false;
            ApplyTransform();
            UpdateRegions();
        }

        /// <summary>Never magnify our own windows (otherwise we would see a lens inside the lens).</summary>
        private void ApplyFilterList()
        {
            if (_mag == IntPtr.Zero) return;
            var list = new System.Collections.Generic.List<IntPtr> { Handle };
            list.AddRange(_excluded);
            MagSetWindowFilterList(_mag, MW_FILTERMODE_EXCLUDE, list.Count, list.ToArray());
        }

        /// <summary>Keeps another of our windows (e.g. the size bubble) out of the magnified image.</summary>
        public void ExcludeWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || _excluded.Contains(hwnd)) return;
            _excluded.Add(hwnd);
            ApplyFilterList();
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
            SetResizeMode(false);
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

        /// <summary>
        /// Resize mode: the lens stops following the mouse and stops letting clicks through,
        /// shows handles, and can be moved and resized freely with the mouse.
        /// </summary>
        public void SetResizeMode(bool on)
        {
            if (_resizeMode == on) return;
            _resizeMode = on;
            if (!IsHandleCreated) return;
            if (!on && _s.Mode == LensMode.Fixed)
            {
                _s.FixedX = Left;
                _s.FixedY = Top;
            }
            UpdateClickThrough();
            UpdateRegions();
            Invalidate();
        }

        // ------------------------------------------------------------------ layout

        private static bool IsRound(LensShape s) => s == LensShape.Circle || s == LensShape.Ellipse || s == LensShape.Pill;

        private int Thickness(int w, int h)
        {
            int t = _s.FrameThickness;
            if (_resizeMode) t = Math.Max(t, 12);
            return Math.Max(0, Math.Min(t, Math.Min(w, h) / 4));
        }

        private int Radius(int w, int h)
        {
            switch (_s.Shape)
            {
                case LensShape.Rounded: return Math.Min(32, Math.Min(w, h) / 4);
                case LensShape.Strip: return Math.Min(18, Math.Min(w, h) / 3);
                case LensShape.Pill: return Math.Min(w, h) / 2;
                default: return 0;
            }
        }

        private Size TargetSize() =>
            new Size(_s.Width, Settings.IsSquare(_s.Shape) ? _s.Width : _s.Height);

        private void LayoutLens()
        {
            if (_layingOut) return;
            _layingOut = true;
            try
            {
                Size sz = TargetSize();
                Point loc;
                if (_resizeMode && Visible)
                {
                    loc = Location;
                }
                else if (_s.Mode == LensMode.Fixed)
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
                case LensShape.Ellipse:
                    outer = CreateEllipticRgn(0, 0, w + 1, h + 1);
                    inner = CreateEllipticRgn(0, 0, iw + 1, ih + 1);
                    break;
                case LensShape.Rounded:
                case LensShape.Strip:
                case LensShape.Pill:
                {
                    int r = Radius(w, h);
                    int ir = _s.Shape == LensShape.Pill ? Math.Min(iw, ih) / 2 : Math.Max(0, r - t);
                    outer = CreateRoundRectRgn(0, 0, w + 1, h + 1, 2 * r, 2 * r);
                    inner = ir > 0 ? CreateRoundRectRgn(0, 0, iw + 1, ih + 1, 2 * ir, 2 * ir) : CreateRectRgn(0, 0, iw, ih);
                    break;
                }
                default:
                    outer = CreateRectRgn(0, 0, w, h);
                    inner = CreateRectRgn(0, 0, iw, ih);
                    break;
            }
            // The system owns the regions after SetWindowRgn succeeds.
            SetWindowRgn(Handle, outer, true);
            SetWindowRgn(_mag, inner, true);
            _sourceValid = false;
            Invalidate();
        }

        private void UpdateClickThrough()
        {
            bool ct = !_resizeMode && (_s.Mode == LensMode.Follow || _s.Pinned);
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
            _sourceValid = false;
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
            // MagSetWindowSource is the expensive call; the image still refreshes on every repaint without it.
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

            if (_s.Mode == LensMode.Follow && !_resizeMode)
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

            bool animated = _s.Frame != FrameStyle.Static && _s.FrameThickness > 0;
            if (animated || _resizeMode)
            {
                _phase = (_phase + dt * Math.Max(2, _s.AnimationSpeed) * 0.08) % 1.0;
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

            if (_resizeMode) DrawHandles(g, rc, t, r);
        }

        private void DrawHandles(Graphics g, Rectangle rc, int t, int r)
        {
            float half = t / 2f;
            var m = new RectangleF(half, half, rc.Width - t, rc.Height - t);
            float cx = m.X + m.Width / 2, cy = m.Y + m.Height / 2;
            var pts = new PointF[8];
            if (_s.Shape == LensShape.Circle || _s.Shape == LensShape.Ellipse)
            {
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    pts[i] = new PointF(cx + (float)(Math.Cos(a) * m.Width / 2), cy + (float)(Math.Sin(a) * m.Height / 2));
                }
            }
            else
            {
                float rm = _s.Shape == LensShape.Pill ? Math.Min(m.Width, m.Height) / 2 : Math.Max(0, r - half);
                float k = rm * (1 - 0.7071f);
                pts[0] = new PointF(m.Left + k, m.Top + k);
                pts[1] = new PointF(cx, m.Top);
                pts[2] = new PointF(m.Right - k, m.Top + k);
                pts[3] = new PointF(m.Right, cy);
                pts[4] = new PointF(m.Right - k, m.Bottom - k);
                pts[5] = new PointF(cx, m.Bottom);
                pts[6] = new PointF(m.Left + k, m.Bottom - k);
                pts[7] = new PointF(m.Left, cy);
            }
            float dot = Math.Max(4f, t * 0.42f);
            double pulse = (Math.Sin(_phase * 2 * Math.PI * 3) + 1) / 2;
            using (var glow = new SolidBrush(Color.FromArgb((int)(90 + 80 * pulse), 0, 229, 255)))
            using (var fill = new SolidBrush(Color.White))
            using (var ring = new Pen(Color.FromArgb(255, 255, 43, 214), 1.5f))
            {
                foreach (var p in pts)
                {
                    float gr = dot * 1.7f;
                    g.FillEllipse(glow, p.X - gr, p.Y - gr, gr * 2, gr * 2);
                    g.FillEllipse(fill, p.X - dot, p.Y - dot, dot * 2, dot * 2);
                    g.DrawEllipse(ring, p.X - dot, p.Y - dot, dot * 2, dot * 2);
                }
            }
        }

        private GraphicsPath ShapePath(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            if (r.Width <= 0 || r.Height <= 0) return p;
            switch (_s.Shape)
            {
                case LensShape.Circle:
                case LensShape.Ellipse:
                    p.AddEllipse(r);
                    break;
                case LensShape.Rectangle:
                case LensShape.Square:
                    p.AddRectangle(r);
                    break;
                default:
                {
                    float rad = _s.Shape == LensShape.Pill ? Math.Min(r.Width, r.Height) / 2 : radius;
                    if (rad <= 0.5f)
                    {
                        p.AddRectangle(r);
                        break;
                    }
                    float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
                    p.AddArc(r.X, r.Y, d, d, 180, 90);
                    p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                    p.CloseFigure();
                    break;
                }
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

        internal static Color FromHue(double h)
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

        // ------------------------------------------------------------------ mouse (fixed/unpinned or resize mode)

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (!IsHandleCreated) return;
            if (!_layingOut)
            {
                // The user resized the lens with the mouse.
                _s.Width = Width;
                _s.Height = Settings.IsSquare(_s.Shape) ? Width : Height;
                UserChangingBounds?.Invoke(this, EventArgs.Empty);
            }
            UpdateRegions();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (!_layingOut && !_clickThrough) UserChangingBounds?.Invoke(this, EventArgs.Empty);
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
                    if (_resizeMode) ResizeModeExitRequested?.Invoke(this, EventArgs.Empty);
                    else PinToggleRequested?.Invoke(this, EventArgs.Empty);
                    return;

                case WM_NCRBUTTONUP:
                    MenuRequested?.Invoke(this, EventArgs.Empty);
                    return;

                case WM_ENTERSIZEMOVE:
                    _sizeAspect = Height > 0 ? (double)Width / Height : 1;
                    break;

                case WM_SIZING:
                    base.WndProc(ref m);
                    ConstrainSizing(ref m);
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

        /// <summary>Keeps Circle/Square square, and keeps the proportions while Shift is held.</summary>
        private void ConstrainSizing(ref Message m)
        {
            if (m.LParam == IntPtr.Zero) return;
            bool square = Settings.IsSquare(_s.Shape);
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            if (!square && !shift) return;

            double aspect = square ? 1.0 : Math.Max(0.05, _sizeAspect);
            int edge = m.WParam.ToInt32();
            var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
            int w = r.Right - r.Left, h = r.Bottom - r.Top;

            bool horizontalEdge = edge == WMSZ_LEFT || edge == WMSZ_RIGHT;
            bool verticalEdge = edge == WMSZ_TOP || edge == WMSZ_BOTTOM;
            if (horizontalEdge) h = (int)Math.Round(w / aspect);
            else if (verticalEdge) w = (int)Math.Round(h * aspect);
            else if (w / aspect >= h) h = (int)Math.Round(w / aspect);
            else w = (int)Math.Round(h * aspect);

            w = Util.Clamp(w, Settings.MinSize, Settings.MaxSize);
            h = Util.Clamp(h, Settings.MinSize, Settings.MaxSize);
            if (square) w = h = Math.Max(w, h);

            bool fromTop = edge == WMSZ_TOP || edge == WMSZ_TOPLEFT || edge == WMSZ_TOPRIGHT;
            bool fromLeft = edge == WMSZ_LEFT || edge == WMSZ_TOPLEFT || edge == WMSZ_BOTTOMLEFT;
            if (fromTop) r.Top = r.Bottom - h; else r.Bottom = r.Top + h;
            if (fromLeft) r.Left = r.Right - w; else r.Right = r.Left + w;
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = (IntPtr)1;
        }

        private int HitTest(IntPtr lParam)
        {
            long lp = lParam.ToInt64();
            var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
            int w = ClientSize.Width, h = ClientSize.Height;
            int g = Math.Max(12, Thickness(w, h) + 4);

            if (IsRound(_s.Shape))
            {
                using (var inner = ShapePath(new RectangleF(g, g, w - 2 * g, h - 2 * g), 0))
                    if (inner.IsVisible(pt)) return HTCAPTION;
                double nx = (pt.X - w / 2.0) / (w / 2.0), ny = (pt.Y - h / 2.0) / (h / 2.0);
                double len = Math.Sqrt(nx * nx + ny * ny);
                if (len < 1e-6) return HTCAPTION;
                nx /= len;
                ny /= len;
                return EdgeCode(nx < -0.38, nx > 0.38, ny < -0.38, ny > 0.38);
            }

            return EdgeCode(pt.X < g, pt.X >= w - g, pt.Y < g, pt.Y >= h - g);
        }

        private static int EdgeCode(bool left, bool right, bool top, bool bottom)
        {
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
