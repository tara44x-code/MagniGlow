using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MagniGlow
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            int st = Array.FindIndex(args, a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase));
            if (st >= 0)
            {
                string outFile = st + 1 < args.Length ? args[st + 1] : "selftest.txt";
                string shots = st + 2 < args.Length ? args[st + 2] : null;
                return SelfTest.Run(outFile, shots);
            }

            bool fromStartup = args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (o, e) => ReportError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (o, e) => Log.Write("Unhandled: " + e.ExceptionObject);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            UI.Neon.InitScale();

            var settings = Settings.Load();
            L.Code = settings.Language;

            // The Magnification API does not work from a 32-bit process on 64-bit Windows (WOW64).
            if (Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess)
            {
                Msg.Show(L.T("Wrong32"), MessageBoxIcon.Warning);
                return 3;
            }

            using (var mutex = new Mutex(true, @"Local\MagniGlow.SingleInstance", out bool created))
            {
                if (!created)
                {
                    if (!fromStartup) Msg.Show(L.T("AlreadyRunning"));
                    return 0;
                }

                if (!NativeMethods.MagInitialize())
                {
                    Msg.Show(L.T("InitFail"), MessageBoxIcon.Error);
                    return 4;
                }

                try
                {
                    Application.Run(new TrayApp(settings));
                }
                finally
                {
                    NativeMethods.MagUninitialize();
                    GC.KeepAlive(mutex);
                }
            }
            return 0;
        }

        private static void ReportError(Exception ex)
        {
            Log.Write(ex.ToString());
            try
            {
                Msg.Show(L.T("Error") + "\n\n" + ex.Message, MessageBoxIcon.Error);
            }
            catch
            {
                // ignore
            }
        }
    }
}
