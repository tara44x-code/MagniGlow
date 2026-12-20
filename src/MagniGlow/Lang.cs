using System.Collections.Generic;

namespace MagniGlow
{
    /// <summary>Arabic / English UI strings.</summary>
    internal static class L
    {
        public static string Code = "ar";
        public static bool Rtl => Code == "ar";

        // key -> { Arabic, English }
        private static readonly Dictionary<string, string[]> Strings = new Dictionary<string, string[]>
        {
            ["ShowHide"] = new[] { "إظهار / إخفاء العدسة", "Show / hide lens" },
            ["FollowMouse"] = new[] { "تتبع الماوس", "Follow mouse" },
            ["Fixed"] = new[] { "ثابتة في مكان محدد", "Fixed position" },
            ["Pin"] = new[] { "تثبيت العدسة (قفل المكان وتمرير النقرات)", "Pin lens (lock + click-through)" },
            ["LockArea"] = new[] { "تجميد منطقة التكبير", "Freeze magnified area" },
            ["ZoomIn"] = new[] { "تكبير", "Zoom in" },
            ["ZoomOut"] = new[] { "تصغير", "Zoom out" },
            ["SizeUp"] = new[] { "تكبير حجم العدسة", "Bigger lens" },
            ["SizeDown"] = new[] { "تصغير حجم العدسة", "Smaller lens" },
            ["Invert"] = new[] { "عكس الألوان", "Invert colors" },
            ["Settings"] = new[] { "الإعدادات…", "Settings…" },
            ["SettingsTitle"] = new[] { "الإعدادات", "Settings" },
            ["Startup"] = new[] { "التشغيل مع بدء وندوز", "Start with Windows" },
            ["Exit"] = new[] { "خروج", "Exit" },

            ["GroupGeneral"] = new[] { "عام", "General" },
            ["GroupLens"] = new[] { "العدسة", "Lens" },
            ["GroupFrame"] = new[] { "الإطار", "Frame" },
            ["GroupImage"] = new[] { "الصورة", "Image" },
            ["Language"] = new[] { "اللغة", "Language" },
            ["Mode"] = new[] { "الوضع", "Mode" },
            ["Shape"] = new[] { "شكل العدسة", "Lens shape" },
            ["Circle"] = new[] { "دائرة", "Circle" },
            ["Rounded"] = new[] { "مستطيل بزوايا ناعمة", "Rounded rectangle" },
            ["Rectangle"] = new[] { "مستطيل", "Rectangle" },
            ["Width"] = new[] { "العرض (بكسل)", "Width (px)" },
            ["Height"] = new[] { "الارتفاع (بكسل)", "Height (px)" },
            ["Zoom"] = new[] { "قوة التكبير", "Zoom" },
            ["Frame"] = new[] { "نوع الإطار", "Frame style" },
            ["FrameStatic"] = new[] { "ثابت (تدرج لونين)", "Static (two-color)" },
            ["FrameAnimated"] = new[] { "متحرك (تدرج دوّار)", "Animated (rotating glow)" },
            ["FramePulse"] = new[] { "نابض", "Pulse" },
            ["FrameRainbow"] = new[] { "قوس قزح متحرك", "Animated rainbow" },
            ["Color1"] = new[] { "اللون الأول", "Color 1" },
            ["Color2"] = new[] { "اللون الثاني", "Color 2" },
            ["Thickness"] = new[] { "سمك الإطار (0 = بدون)", "Thickness (0 = none)" },
            ["Speed"] = new[] { "سرعة الحركة", "Animation speed" },
            ["Colors"] = new[] { "الألوان", "Colors" },
            ["ColorNormal"] = new[] { "عادي", "Normal" },
            ["ColorInverted"] = new[] { "معكوس", "Inverted" },
            ["ColorGray"] = new[] { "رمادي", "Grayscale" },
            ["ColorInvertedGray"] = new[] { "معكوس رمادي", "Inverted grayscale" },
            ["Smoothing"] = new[] { "تنعيم الصورة (وندوز 10 وأحدث)", "Smooth image (Windows 10+)" },
            ["ShowCursor"] = new[] { "إظهار المؤشر داخل العدسة", "Show cursor inside lens" },
            ["Hotkeys"] = new[] { "الاختصارات", "Hotkeys" },
            ["HotkeyHelp"] = new[]
            {
                "Ctrl+Alt+M  إظهار / إخفاء\n" +
                "Ctrl+Alt+ (+ / -)  تكبير / تصغير\n" +
                "Ctrl+Alt+PageUp / PageDown  حجم العدسة\n" +
                "Ctrl+Alt+F  تتبع الماوس ↔ ثابتة\n" +
                "Ctrl+Alt+P  تثبيت العدسة\n" +
                "Ctrl+Alt+A  تجميد منطقة التكبير\n" +
                "Ctrl+Alt+I  عكس الألوان",
                "Ctrl+Alt+M  Show / hide\n" +
                "Ctrl+Alt+ (+ / -)  Zoom in / out\n" +
                "Ctrl+Alt+PageUp / PageDown  Lens size\n" +
                "Ctrl+Alt+F  Follow mouse ↔ fixed\n" +
                "Ctrl+Alt+P  Pin lens\n" +
                "Ctrl+Alt+A  Freeze magnified area\n" +
                "Ctrl+Alt+I  Invert colors"
            },
            ["FixedHelp"] = new[]
            {
                "في الوضع الثابت: اسحب العدسة لتحريكها، واسحب الحافة لتغيير حجمها، وانقر نقرتين لتثبيتها، وعجلة الماوس للتكبير. الزر الأيمن يفتح القائمة.",
                "Fixed mode: drag the lens to move it, drag its edge to resize, double-click to pin, mouse wheel to zoom. Right-click opens the menu."
            },
            ["Reset"] = new[] { "استعادة الافتراضي", "Reset to defaults" },
            ["Close"] = new[] { "إغلاق", "Close" },
            ["Project"] = new[] { "صفحة المشروع على GitHub", "Project page on GitHub" },

            ["Running"] = new[]
            {
                "MagniGlow يعمل الآن. اضغط Ctrl+Alt+M للإظهار أو الإخفاء، والإعدادات من الأيقونة قرب الساعة.",
                "MagniGlow is running. Press Ctrl+Alt+M to show or hide it; settings are in the tray icon."
            },
            ["AlreadyRunning"] = new[]
            {
                "MagniGlow يعمل بالفعل. تجد أيقونته قرب الساعة.",
                "MagniGlow is already running. Look for its icon near the clock."
            },
            ["Wrong32"] = new[]
            {
                "هذه النسخة 32-بت ووندوزك 64-بت، ومكتبة التكبير في وندوز تتطلب النسخة المطابقة.\nشغّل الملف MagniGlow-x64.exe بدلاً منها.",
                "This is the 32-bit build but your Windows is 64-bit. The Windows magnifier API needs the matching build.\nPlease run MagniGlow-x64.exe instead."
            },
            ["InitFail"] = new[]
            {
                "تعذّر تشغيل مكتبة التكبير في وندوز (Magnification API).",
                "Could not start the Windows Magnification API."
            },
            ["HotkeyFail"] = new[]
            {
                "بعض الاختصارات مستخدمة من برنامج آخر: ",
                "Some hotkeys are used by another program: "
            },
            ["StartupFail"] = new[]
            {
                "تعذّر تغيير خيار التشغيل مع وندوز.",
                "Could not change the start-with-Windows option."
            },
            ["Error"] = new[] { "حدث خطأ غير متوقع:", "An unexpected error occurred:" },
        };

        public static IEnumerable<string> Keys => Strings.Keys;

        public static string T(string key)
        {
            if (Strings.TryGetValue(key, out var v)) return Rtl ? v[0] : v[1];
            return key;
        }

        public static string T(string key, string lang)
        {
            if (Strings.TryGetValue(key, out var v)) return lang == "ar" ? v[0] : v[1];
            return key;
        }
    }
}
