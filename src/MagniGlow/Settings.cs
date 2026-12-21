using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace MagniGlow
{
    public enum LensMode { Follow, Fixed }
    public enum LensShape { Circle, Rounded, Rectangle, Square, Ellipse, Pill, Strip }
    public enum FrameStyle { Static, Animated, Pulse, Rainbow }
    public enum ColorMode { Normal, Inverted, Grayscale, InvertedGray }

    /// <summary>All user settings. Public fields are saved automatically (key=value file).</summary>
    public sealed class Settings
    {
        public const int MinSize = 80;
        public const int MaxSize = 2000;
        public const double MinZoom = 1.25;
        public const double MaxZoom = 16.0;
        public const int MaxThickness = 30;

        public string Language = "ar";
        public LensMode Mode = LensMode.Follow;
        public bool Pinned = false;
        public LensShape Shape = LensShape.Circle;
        public int Width = 320;
        public int Height = 320;
        public int FixedX = int.MinValue;
        public int FixedY = int.MinValue;
        public double Zoom = 2.0;
        public FrameStyle Frame = FrameStyle.Animated;
        public Color FrameColor1 = Color.FromArgb(0, 229, 255);
        public Color FrameColor2 = Color.FromArgb(176, 0, 255);
        public int FrameThickness = 6;
        public int AnimationSpeed = 4;
        public ColorMode Colors = ColorMode.Normal;
        public bool Smoothing = true;
        public bool ShowCursor = true;
        public bool LensVisible = true;
        public bool FirstRun = true;
        /// <summary>Remembered size of each shape, e.g. "Circle=320x320;Strip=640x110".</summary>
        public string ShapeSizes = "";

        private static FieldInfo[] Fields => typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance);

        public static string DefaultDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MagniGlow");

        public static string DefaultPath => Path.Combine(DefaultDirectory, "settings.ini");

        /// <summary>Circle and Square always have width == height.</summary>
        public static bool IsSquare(LensShape shape) => shape == LensShape.Circle || shape == LensShape.Square;

        public static Size DefaultSize(LensShape shape)
        {
            switch (shape)
            {
                case LensShape.Circle: return new Size(320, 320);
                case LensShape.Square: return new Size(300, 300);
                case LensShape.Pill: return new Size(360, 110);
                case LensShape.Strip: return new Size(640, 110);
                default: return new Size(420, 240);
            }
        }

        private Dictionary<LensShape, Size> ReadShapeSizes()
        {
            var map = new Dictionary<LensShape, Size>();
            foreach (var part in (ShapeSizes ?? "").Split(';'))
            {
                var kv = part.Split('=');
                if (kv.Length != 2) continue;
                var wh = kv[1].Split('x');
                if (wh.Length == 2 && Enum.TryParse(kv[0], out LensShape sh) && Enum.IsDefined(typeof(LensShape), sh) &&
                    int.TryParse(wh[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) &&
                    int.TryParse(wh[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h))
                    map[sh] = new Size(Util.Clamp(w, MinSize, MaxSize), Util.Clamp(h, MinSize, MaxSize));
            }
            return map;
        }

        /// <summary>Stores the current width/height as the size of the current shape.</summary>
        public void RememberSize()
        {
            var map = ReadShapeSizes();
            map[Shape] = new Size(Width, IsSquare(Shape) ? Width : Height);
            ShapeSizes = string.Join(";", map.Select(p => p.Key + "=" + p.Value.Width.ToString(CultureInfo.InvariantCulture) +
                                                          "x" + p.Value.Height.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>Changes the shape and restores the size last used with it.</summary>
        public void SwitchShape(LensShape shape)
        {
            if (shape == Shape) return;
            RememberSize();
            Shape = shape;
            var map = ReadShapeSizes();
            Size sz = map.TryGetValue(shape, out var saved) ? saved : DefaultSize(shape);
            Width = sz.Width;
            Height = sz.Height;
            Clamp();
        }

        public void Clamp()
        {
            if (Language != "ar" && Language != "en") Language = "ar";
            Width = Util.Clamp(Width, MinSize, MaxSize);
            Height = Util.Clamp(Height, MinSize, MaxSize);
            if (double.IsNaN(Zoom) || double.IsInfinity(Zoom)) Zoom = 2.0;
            Zoom = Math.Max(MinZoom, Math.Min(MaxZoom, Zoom));
            FrameThickness = Util.Clamp(FrameThickness, 0, MaxThickness);
            AnimationSpeed = Util.Clamp(AnimationSpeed, 1, 10);
            if (!Enum.IsDefined(typeof(LensMode), Mode)) Mode = LensMode.Follow;
            if (!Enum.IsDefined(typeof(LensShape), Shape)) Shape = LensShape.Circle;
            if (!Enum.IsDefined(typeof(FrameStyle), Frame)) Frame = FrameStyle.Animated;
            if (!Enum.IsDefined(typeof(ColorMode), Colors)) Colors = ColorMode.Normal;
            if (IsSquare(Shape)) Height = Width;
        }

        /// <summary>Copies every setting from another instance (keeps this object's identity).</summary>
        public void CopyFrom(Settings other)
        {
            foreach (var f in Fields) f.SetValue(this, f.GetValue(other));
        }

        public static Settings Load() => LoadFrom(DefaultPath);

        public void Save() => SaveTo(DefaultPath);

        public static Settings LoadFrom(string path)
        {
            var s = new Settings();
            try
            {
                if (File.Exists(path))
                {
                    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        var line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                    foreach (var f in Fields)
                    {
                        if (!map.TryGetValue(f.Name, out var value)) continue;
                        if (TryParse(f.FieldType, value, out object parsed)) f.SetValue(s, parsed);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("Settings load failed: " + ex.Message);
            }
            s.Clamp();
            return s;
        }

        public void SaveTo(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new StringBuilder();
                sb.AppendLine("# MagniGlow settings");
                foreach (var f in Fields)
                    sb.Append(f.Name).Append('=').AppendLine(Format(f.GetValue(this)));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                Log.Write("Settings save failed: " + ex.Message);
            }
        }

        private static string Format(object v)
        {
            switch (v)
            {
                case null: return "";
                case Color c: return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case bool b: return b ? "true" : "false";
                case IFormattable fmt: return fmt.ToString(null, CultureInfo.InvariantCulture);
                default: return v.ToString();
            }
        }

        private static bool TryParse(Type t, string s, out object result)
        {
            result = null;
            try
            {
                if (t == typeof(string)) { result = s; return true; }
                if (t == typeof(int))
                {
                    if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)) { result = i; return true; }
                    return false;
                }
                if (t == typeof(double))
                {
                    if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)) { result = d; return true; }
                    return false;
                }
                if (t == typeof(bool))
                {
                    if (bool.TryParse(s, out bool b)) { result = b; return true; }
                    return false;
                }
                if (t == typeof(Color))
                {
                    if (s.Length == 7 && s[0] == '#' &&
                        int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                    {
                        result = Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
                        return true;
                    }
                    return false;
                }
                if (t.IsEnum)
                {
                    if (int.TryParse(s, out _)) return false; // only accept names
                    result = Enum.Parse(t, s, true);
                    return Enum.IsDefined(t, result);
                }
            }
            catch
            {
                // ignore bad values, keep default
            }
            return false;
        }
    }

    internal static class Util
    {
        public static int Clamp(int v, int min, int max) => v < min ? min : (v > max ? max : v);
    }

    internal static class Log
    {
        public static void Write(string message)
        {
            try
            {
                Directory.CreateDirectory(Settings.DefaultDirectory);
                string path = Path.Combine(Settings.DefaultDirectory, "error.log");
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch
            {
                // logging must never crash the app
            }
        }
    }
}
