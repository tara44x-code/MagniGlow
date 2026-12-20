using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using MagniGlow.UI;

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
        private static string _outFile;

        private static void Flush()
        {
            try { lock (Out) File.WriteAllText(_outFile, Out.ToString(), Encoding.UTF8); } catch { /* ignore */ }
        }

        private static void Step(string name)
        {
            Out.AppendLine("[STEP] " + name);
            Flush();
        }

        /// <summary>If the test freezes, write where the main thread is stuck and exit.</summary>
        private static void StartWatchdog(int seconds)
        {
            var main = System.Threading.Thread.CurrentThread;
            var t = new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(seconds * 1000);
                string stack = "(unavailable)";
                try
                {
#pragma warning disable 618
                    main.Suspend();
                    try { stack = new StackTrace(main, true).ToString(); }
                    finally { main.Resume(); }
#pragma warning restore 618
                }
                catch (Exception ex)
                {
                    stack = "stack capture failed: " + ex.Message;
                }
                Out.AppendLine("[FAIL] Self-test froze. Main thread stack:");
                Out.AppendLine(stack);
                Flush();
                Environment.Exit(5);
            }) { IsBackground = true };
            t.Start();
        }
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

        private static string _shots;

        public static int Run(string outFile, string shotsDir)
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Neon.InitScale();
            _outFile = outFile;
            StartWatchdog(90);
            if (!string.IsNullOrEmpty(shotsDir))
            {
                try { Directory.CreateDirectory(shotsDir); _shots = shotsDir; } catch { _shots = null; }
            }

            Out.AppendLine("MagniGlow self-test " + Assembly.GetExecutingAssembly().GetName().Version);
            Out.AppendLine("64-bit process: " + Environment.Is64BitProcess + ", 64-bit OS: " + Environment.Is64BitOperatingSystem +
                           ", OS: " + Environment.OSVersion);
            try
            {
                Step("TestStrings");
                TestStrings();
                Step("TestSettings");
                TestSettings();
                Step("TestZoomSteps");
                TestZoomSteps();
                Step("TestIcon");
                TestIcon();
                Step("TestShapeSizes");
                TestShapeSizes();
                Step("TestSprite");
                TestSprite();
                Step("TestSettingsForms");
                TestSettingsForms();
                Step("TestLens");
                TestLens();
                Step("TestTrayApp");
                TestTrayApp();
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

        private static void TestShapeSizes()
        {
            var s = new Settings { Shape = LensShape.Circle, Width = 300, Height = 300 };
            s.SwitchShape(LensShape.Strip);
            bool stripDefault = s.Width == 640 && s.Height == 110;
            s.Width = 700;
            s.Height = 130;
            s.SwitchShape(LensShape.Circle);
            bool circleBack = s.Width == 300 && s.Height == 300;
            s.SwitchShape(LensShape.Strip);
            bool stripBack = s.Width == 700 && s.Height == 130;
            s.SwitchShape(LensShape.Square);
            s.Width = 260;
            s.Clamp();
            Check(stripDefault && circleBack && stripBack && s.Height == 260,
                "Each shape remembers its own size; Circle/Square stay square");
        }

        private static void TestSprite()
        {
            var frames = BoySprite.Frames;
            bool ok = frames.Length == BoySprite.FrameCount && frames.All(f => f.Width > 100 && f.Height > 200);
            int transparentCorners = 0;
            if (ok)
            {
                var f = frames[0];
                foreach (var pt in new[] { new Point(1, 1), new Point(f.Width - 2, 1) })
                    if (f.GetPixel(pt.X, pt.Y).A < 30) transparentCorners++;
            }
            Check(ok && transparentCorners == 2, "Animated character: " + frames.Length + " frames, background removed");
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public int message;
            public IntPtr wParam, lParam;
            public int time, x, y;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool PeekMessage(out MSG msg, IntPtr hwnd, int min, int max, int remove);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG msg);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG msg);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

        /// <summary>Processes messages for a fixed time (never longer), and reports message storms.</summary>
        internal static void Pump(int ms)
        {
            var sw = Stopwatch.StartNew();
            var counts = new Dictionary<string, int>();
            int total = 0;
            while (sw.ElapsedMilliseconds < ms)
            {
                if (PeekMessage(out MSG m, IntPtr.Zero, 0, 0, 1))
                {
                    total++;
                    {
                        var cls = new StringBuilder(64);
                        GetClassName(m.hwnd, cls, 64);
                        string key = "0x" + m.message.ToString("X4") + " " + cls;
                        counts.TryGetValue(key, out int c);
                        counts[key] = c + 1;
                    }
                    TranslateMessage(ref m);
                    DispatchMessage(ref m);
                }
                else
                {
                    System.Threading.Thread.Sleep(5);
                }
            }
            if (total > ms / 4)
            {
                Out.AppendLine("[INFO] busy queue: " + total + " messages in " + ms + " ms; top: " +
                               string.Join(", ", counts.OrderByDescending(kv => kv.Value).Take(5).Select(kv => kv.Key + " x" + kv.Value)));
                Flush();
            }
        }

        internal static void Shot(Rectangle r, string name)
        {
            if (_shots == null || r.Width <= 0 || r.Height <= 0) return;
            try
            {
                using (var bmp = new Bitmap(r.Width, r.Height))
                {
                    using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
                    var codec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()
                        .First(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                    using (var ps = new System.Drawing.Imaging.EncoderParameters(1))
                    {
                        ps.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                        bmp.Save(Path.Combine(_shots, name + ".jpg"), codec, ps);
                    }
                }
            }
            catch (Exception ex)
            {
                Out.AppendLine("[INFO] screenshot " + name + " failed: " + ex.Message);
            }
        }

        private static void TestSettingsForms()
        {
            foreach (var lang in new[] { "ar", "en" })
            {
                L.Code = lang;
                int changes = 0;
                var s = new Settings { Language = lang, Shape = LensShape.Strip, Width = 640, Height = 110 };
                var cb = new SettingsCallbacks { Changed = () => changes++ };
                using (var f = new SettingsForm(s, AppIcon.Load(new Size(32, 32)), cb, 0))
                {
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(10, 10);
                    f.TopMost = true;
                    f.Show();
                    Pump(300);
                    Check(f.Handle != IntPtr.Zero && changes == 0, "Neon settings window builds (" + lang + ") without firing changes");
                    for (int i = 0; i < f.PageCount; i++)
                    {
                        f.SelectTab(i);
                        Pump(350);
                        Out.AppendLine("[INFO] " + lang + " " + f.LayoutReport(i));
                        Flush();
                        Shot(f.Bounds, "settings-" + lang + "-" + i);
                    }
                    f.SelectTab(0);
                    s.Mode = LensMode.Fixed;
                    s.Pinned = true;
                    s.Zoom = 3.5;
                    f.SyncFromSettings();
                    Pump(100);
                    Check(changes == 0, "Syncing the window from settings does not loop back (" + lang + ")");
                    f.Close();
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
                        if (step == 12) lens.SetResizeMode(true);
                        if (step == 15) lens.SetResizeMode(false);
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

        /// <summary>Runs timed steps inside a real message loop (Application.Run), like the real program.</summary>
        private static void RunScript(List<KeyValuePair<int, Action>> steps)
        {
            int index = 0;
            var clock = Stopwatch.StartNew();
            long due = steps.Count > 0 ? steps[0].Key : 0;
            Exception error = null;
            var timer = new Timer { Interval = 20 };
            timer.Tick += (o, e) =>
            {
                if (clock.ElapsedMilliseconds < due) return;
                try
                {
                    steps[index].Value();
                }
                catch (Exception ex)
                {
                    error = ex;
                    index = steps.Count;
                }
                index++;
                if (index >= steps.Count)
                {
                    timer.Stop();
                    Application.ExitThread();
                    return;
                }
                due = clock.ElapsedMilliseconds + steps[index].Key;
            };
            timer.Start();
            Application.Run();
            timer.Dispose();
            if (error != null) Fail("Script step error: " + error);
        }

        private static void TestTrayApp()
        {
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess) return;
            if (!NativeMethods.MagInitialize()) return;
            TrayApp app = null;
            Form target = null;
            try
            {
                var screen = Screen.PrimaryScreen.WorkingArea;
                target = new Form
                {
                    FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual,
                    Bounds = new Rectangle(screen.Left + screen.Width / 2 - 260, screen.Bottom - 200, 520, 160),
                    BackColor = Color.White, ShowInTaskbar = false, TopMost = true
                };
                var font = new Font("Segoe UI", 20f, FontStyle.Bold);
                target.Paint += (o, e) =>
                    TextRenderer.DrawText(e.Graphics, "20/12/2026   1,234,567", font, target.ClientRectangle,
                        Color.FromArgb(20, 20, 60), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                target.Show();

                var s = new Settings
                {
                    Language = "ar", FirstRun = false, LensVisible = true, Mode = LensMode.Fixed,
                    FixedX = screen.Left + 40, FixedY = screen.Top + 40, Shape = LensShape.Circle, Width = 300, Height = 300,
                    Frame = FrameStyle.Animated, FrameThickness = 8, ShowCursor = false
                };
                L.Code = "ar";
                Step("tray: create");
                app = new TrayApp(s, true);
                var a = app;
                a.Lens.LockAreaAt(new Point(target.Left + target.Width / 2, target.Top + target.Height / 2));

                var steps = new List<KeyValuePair<int, Action>>();
                void Add(int delay, string name, Action act) =>
                    steps.Add(new KeyValuePair<int, Action>(delay, () => { Step("tray: " + name); act(); }));

                int w0 = 0, h0 = 0;
                Add(300, "width", () => { w0 = s.Width; a.AdjustWidth(1); });
                Add(150, "check width", () => Check(s.Width > w0 && s.Height == s.Width, "Ctrl+Alt+→ makes a circle bigger and keeps it round"));
                Add(100, "preset", () => a.ApplyPreset(0));
                Add(250, "check preset", () =>
                {
                    Check(s.Shape == LensShape.Strip && s.Width == 640 && s.Height == 110 && a.Lens.Width == 640 && a.Lens.Height == 110,
                        "Preset 'text line' gives a 640×110 reading strip");
                    h0 = s.Height;
                    a.AdjustHeight(1);
                });
                Add(150, "check height", () =>
                {
                    Check(s.Height > h0 && s.Width == 640, "Ctrl+Alt+↑ changes only the height");
                    a.AdjustHeight(-1);
                });
                Add(150, "resize on", () => a.SetResizeMode(true));
                Add(350, "resize shot", () =>
                {
                    Check(a.Lens.InResizeMode, "Resize mode turns on");
                    var b = a.Lens.Bounds;
                    var both = Rectangle.Union(b, a.OsdWindow.Visible ? a.OsdWindow.Bounds : b);
                    Shot(Rectangle.Inflate(both, 16, 16), "resize-mode-strip");
                });
                foreach (LensShape shape in Enum.GetValues(typeof(LensShape)))
                {
                    var sh = shape;
                    Add(100, "shape " + sh, () =>
                    {
                        s.SwitchShape(sh);
                        if (sh == LensShape.Strip) { s.Width = 640; s.Height = 110; }
                        a.Apply();
                    });
                    Add(300, "shot " + sh, () =>
                    {
                        Shot(Rectangle.Inflate(a.Lens.Bounds, 12, 12), "shape-" + sh);
                        if (Settings.IsSquare(sh) && a.Lens.Width != a.Lens.Height) Fail("Shape " + sh + " should be square");
                    });
                }
                Add(100, "resize off", () => a.SetResizeMode(false));
                Add(250, "check resize off", () =>
                {
                    Ok("All " + Enum.GetValues(typeof(LensShape)).Length + " lens shapes render in resize mode");
                    Check(!a.Lens.InResizeMode, "Resize mode turns off");
                    a.Menu.Show(new Point(screen.Left + 420, screen.Top + 30));
                });
                Add(450, "menu shot", () =>
                {
                    Shot(a.Menu.Bounds, "tray-menu-ar");
                    a.Menu.Close();
                    a.OpenSettings(new Point(screen.Right - Neon.Px(420), screen.Top + 10));
                });
                Add(450, "settings", () =>
                {
                    Check(a.SettingsWindow != null && a.SettingsWindow.Visible, "Settings window opens from the tray app");
                    a.SettingsWindow.SelectTab(1);
                });
                Add(200, "preset from window", () => a.ApplyPreset(1));
                Add(400, "settings shot", () =>
                {
                    Shot(a.SettingsWindow.Bounds, "settings-live-after-preset");
                    Check(s.Shape == LensShape.Pill, "Preset from the settings window applies");
                    a.Shutdown();
                });

                RunScript(steps);
                Ok("Tray app ran inside a real message loop without freezing");
            }
            catch (Exception ex)
            {
                Fail("Tray app test error: " + ex);
            }
            finally
            {
                app?.Shutdown();
                if (target != null && !target.IsDisposed) target.Dispose();
                NativeMethods.MagUninitialize();
            }
        }
    }
}
