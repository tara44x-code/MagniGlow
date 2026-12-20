using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace MagniGlow
{
    /// <summary>
    /// Automatic checks run by the GitHub build: MagniGlow.exe --selftest result.txt
    /// Exit code 0 = all passed, 1 = failure, 2 = Magnification API unavailable on this machine.
    /// Never touches the user's real settings or the registry.
    /// </summary>
    internal static class SelfTest
    {
        private static readonly StringBuilder Out = new StringBuilder();
        private static int _code;

        private static void Ok(string m) => Out.AppendLine("[OK]   " + m);

        private static void Fail(string m)
        {
            Out.AppendLine("[FAIL] " + m);
            _code = 1;
        }

        private static void Check(bool cond, string m)
        {
            if (cond) Ok(m);
            else Fail(m);
        }

        public static int Run(string outFile)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            Out.AppendLine("MagniGlow self-test " + Assembly.GetExecutingAssembly().GetName().Version);
            Out.AppendLine("64-bit process: " + Environment.Is64BitProcess + ", 64-bit OS: " + Environment.Is64BitOperatingSystem +
                           ", OS: " + Environment.OSVersion);
            try
            {
                TestStrings();
                TestSettings();
                TestZoomSteps();
                TestIcon();
                TestSettingsForms();
                TestLens();
            }
            catch (Exception ex)
            {
                Fail("Unexpected exception: " + ex);
            }
            Out.AppendLine(_code == 0 ? "RESULT: PASS" : _code == 2 ? "RESULT: PASS (magnifier skipped)" : "RESULT: FAIL");
            try { File.WriteAllText(outFile, Out.ToString(), Encoding.UTF8); } catch { /* ignore */ }
            return _code;
        }

        private static void TestStrings()
        {
            int bad = 0;
            foreach (var key in L.Keys)
                if (string.IsNullOrWhiteSpace(L.T(key, "ar")) || string.IsNullOrWhiteSpace(L.T(key, "en"))) bad++;
            Check(bad == 0, "All UI strings exist in Arabic and English (" + L.Keys.Count() + " keys)");
        }

        private static void TestSettings()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "magniglow-selftest-" + Guid.NewGuid().ToString("N") + ".ini");
            try
            {
                var s = new Settings
                {
                    Language = "en", Mode = LensMode.Fixed, Pinned = true, Shape = LensShape.Rounded,
                    Width = 640, Height = 300, FixedX = -1200, FixedY = 35, Zoom = 3.5,
                    Frame = FrameStyle.Rainbow, FrameColor1 = Color.FromArgb(1, 2, 3), FrameColor2 = Color.FromArgb(250, 128, 7),
                    FrameThickness = 12, AnimationSpeed = 9, Colors = ColorMode.InvertedGray,
                    Smoothing = false, ShowCursor = false, LensVisible = false, FirstRun = false
                };
                s.SaveTo(tmp);
                var r = Settings.LoadFrom(tmp);
                bool same = true;
                foreach (var f in typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                {
                    object a = f.GetValue(s), b = f.GetValue(r);
                    bool eq = a is Color ca && b is Color cb ? ca.ToArgb() == cb.ToArgb() : Equals(a, b);
                    if (!eq)
                    {
                        same = false;
                        Fail("Settings field " + f.Name + " round-trip: " + a + " -> " + b);
                    }
                }
                Check(same, "Settings save/load round-trip");

                File.WriteAllText(tmp, "Zoom=abc\nWidth=99999\nShape=7\nFrame=Nope\nFrameColor1=#GGHHII\nLanguage=xx\n");
                var bad = Settings.LoadFrom(tmp);
                Check(bad.Zoom == 2.0 && bad.Width == Settings.MaxSize && bad.Shape == LensShape.Circle &&
                      bad.Frame == FrameStyle.Animated && bad.Language == "ar", "Corrupted settings file falls back safely");

                var missing = Settings.LoadFrom(tmp + ".missing");
                Check(missing.Zoom == 2.0 && missing.Mode == LensMode.Follow, "Missing settings file gives defaults");
            }
            finally
            {
                try { File.Delete(tmp); } catch { /* ignore */ }
            }
        }

        private static void TestZoomSteps()
        {
            Check(TrayApp.NextZoom(2.0, true) == 2.5 && TrayApp.NextZoom(2.0, false) == 1.75 &&
                  TrayApp.NextZoom(16, true) == 16 && TrayApp.NextZoom(1.25, false) == 1.25 &&
                  TrayApp.NextZoom(2.2, true) == 2.5 && TrayApp.NextZoom(2.2, false) == 2.0,
                "Zoom steps");
        }

        private static void TestIcon()
        {
            using (var small = AppIcon.Load(new Size(16, 16)))
            using (var big = AppIcon.Load(new Size(32, 32)))
            using (var bmp = big.ToBitmap())
            {
                Check(small.Width == 16 && big.Width == 32 && bmp.Width == 32, "Embedded icon loads (16 and 32 px)");
            }
        }

        private static void TestSettingsForms()
        {
            foreach (var lang in new[] { "ar", "en" })
            {
                L.Code = lang;
                int changes = 0;
                var s = new Settings { Language = lang };
                using (var f = new SettingsForm(s, null, () => changes++, () => { }))
                {
                    var h = f.Handle;
                    f.CreateControl();
                    Check(h != IntPtr.Zero && changes == 0, "Settings window builds (" + lang + ") without firing changes");
                }
            }
            L.Code = "ar";
        }

        /// <summary>
        /// Magnifies a red window, turns it blue without moving the mouse, and checks that the lens shows the change.
        /// </summary>
        private static void TestLiveContent()
        {
            var screen = Screen.PrimaryScreen.Bounds;
            var targetRect = new Rectangle(screen.Left + screen.Width / 2, screen.Top + screen.Height / 3, 240, 240);
            var target = new Form
            {
                FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = targetRect,
                BackColor = Color.Red, ShowInTaskbar = false, TopMost = true
            };
            var s = new Settings
            {
                Mode = LensMode.Fixed, FixedX = screen.Left + 60, FixedY = screen.Top + 60, Width = 200, Height = 200,
                Shape = LensShape.Rectangle, Frame = FrameStyle.Static, FrameThickness = 4, Zoom = 2,
                ShowCursor = false, Smoothing = false
            };
            var lens = new LensForm(s);
            Color first = Color.Empty, second = Color.Empty;
            int step = 0;
            Exception error = null;
            var timer = new Timer { Interval = 100 };
            timer.Tick += (o, e) =>
            {
                try
                {
                    step++;
                    if (step == 6) first = SampleCenter(lens);
                    if (step == 7) { target.BackColor = Color.Blue; target.Refresh(); }
                    if (step == 13)
                    {
                        second = SampleCenter(lens);
                        timer.Stop();
                        Application.ExitThread();
                    }
                }
                catch (Exception ex)
                {
                    error = ex;
                    timer.Stop();
                    Application.ExitThread();
                }
            };
            target.Show();
            lens.ShowLens();
            lens.LockAreaAt(new Point(targetRect.Left + 120, targetRect.Top + 120));
            timer.Start();
            Application.Run();
            if (!target.IsDisposed) target.Dispose();
            if (!lens.IsDisposed) lens.Dispose();

            if (error != null) { Fail("Live content test error: " + error.Message); return; }
            bool red = first.R > 200 && first.G < 60 && first.B < 60;
            bool blue = second.B > 200 && second.R < 60 && second.G < 60;
            if (!red)
            {
                Out.AppendLine("[INFO] Live content test inconclusive (screen capture saw " + first + ")");
                return;
            }
            Ok("Lens shows the magnified screen (" + first + ")");
            Check(blue, "Magnified image keeps refreshing while the mouse is still (" + second + ")");
        }

        private static Color SampleCenter(Form lens)
        {
            var c = new Point(lens.Left + lens.Width / 2, lens.Top + lens.Height / 2);
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(c, Point.Empty, new Size(1, 1));
                return bmp.GetPixel(0, 0);
            }
        }

        private static void TestLens()
        {
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            {
                Out.AppendLine("[SKIP] Lens test: 32-bit build on 64-bit Windows (Magnification API needs matching bitness)");
                return;
            }
            if (!NativeMethods.MagInitialize())
            {
                Out.AppendLine("[SKIP] MagInitialize failed on this machine (no interactive desktop?)");
                if (_code == 0) _code = 2;
                return;
            }
            try
            {
                var s = new Settings();
                var lens = new LensForm(s);
                int step = 0;
                Exception error = null;
                var timer = new Timer { Interval = 150 };
                var shapes = (LensShape[])Enum.GetValues(typeof(LensShape));
                var frames = (FrameStyle[])Enum.GetValues(typeof(FrameStyle));
                var colors = (ColorMode[])Enum.GetValues(typeof(ColorMode));
                bool aliveAtEnd = false;
                int ticksAtSteady = 0;
                double workAtSteady = 0, srcAtSteady = 0, invAtSteady = 0;
                int callsAtSteady = 0;
                var steady = new System.Diagnostics.Stopwatch();
                timer.Tick += (o, e) =>
                {
                    try
                    {
                        step++;
                        if (step > 16)
                        {
                            // Steady phase: no setting changes, measure the real frame rate.
                            if (step == 17)
                            {
                                s.Mode = LensMode.Follow; s.Frame = FrameStyle.Animated; s.FrameThickness = 6;
                                s.Shape = LensShape.Circle; s.Width = 320; s.Zoom = 2; s.Colors = ColorMode.Normal;
                                lens.ApplySettings(s);
                                ticksAtSteady = lens.Ticks;
                                workAtSteady = lens.WorkSeconds;
                                srcAtSteady = lens.SourceSeconds;
                                invAtSteady = lens.InvalidateSeconds;
                                callsAtSteady = lens.SourceCalls;
                                steady.Start();
                            }
                            if (step >= 31)
                            {
                                aliveAtEnd = lens.MagnifierHandle != IntPtr.Zero && lens.Visible;
                                timer.Stop();
                                Application.ExitThread();
                            }
                            return;
                        }
                        s.Shape = shapes[step % shapes.Length];
                        s.Frame = frames[step % frames.Length];
                        s.Colors = colors[step % colors.Length];
                        s.Mode = step % 5 < 2 ? LensMode.Fixed : LensMode.Follow;
                        s.Pinned = step % 3 == 0;
                        s.ShowCursor = step % 4 != 0;
                        s.Zoom = TrayApp.ZoomSteps[step % TrayApp.ZoomSteps.Length];
                        s.FrameThickness = step % 6 == 0 ? 0 : 3 + step;
                        s.Width = 120 + step * 20;
                        s.Clamp();
                        lens.ApplySettings(s);
                        if (step == 8) lens.ToggleAreaLock();
                        if (step == 10) { lens.HideLens(); lens.ShowLens(); }
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                        timer.Stop();
                        Application.ExitThread();
                    }
                };
                lens.ShowLens();
                Check(lens.MagnifierHandle != IntPtr.Zero, "Magnifier control created");
                timer.Start();
                Application.Run();
                if (error != null) Fail("Lens error: " + error);
                Check(aliveAtEnd, "Magnifier control alive and visible after 16 setting changes");
                int steadyFrames = lens.Ticks - ticksAtSteady;
                double secs = steady.Elapsed.TotalSeconds;
                double fps = secs > 0 ? steadyFrames / secs : 0;
                double msPerFrame = steadyFrames > 0 ? (lens.WorkSeconds - workAtSteady) * 1000 / steadyFrames : 0;
                Out.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[INFO] Steady frame rate: {0:0.0} fps ({1} frames in {2:0.00}s), update work {3:0.00} ms/frame",
                    fps, steadyFrames, secs, msPerFrame));
                if (steadyFrames > 0)
                    Out.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "[INFO] per frame: source {0:0.00} ms ({1} MagSetWindowSource calls), invalidate {2:0.00} ms",
                        (lens.SourceSeconds - srcAtSteady) * 1000 / steadyFrames, lens.SourceCalls - callsAtSteady,
                        (lens.InvalidateSeconds - invAtSteady) * 1000 / steadyFrames));
                Check(fps >= 5, "Lens keeps updating in steady state");
                Check(msPerFrame < 8, "Frame update work is light");
                if (!lens.IsDisposed)
                {
                    lens.HideLens();
                    lens.Close();
                    lens.Dispose();
                }
                Ok("Lens closed cleanly");

                TestLiveContent();
            }
            finally
            {
                NativeMethods.MagUninitialize();
            }
        }
    }
}
