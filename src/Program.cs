using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Capturenito")]
[assembly: AssemblyProduct("Capturenito")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]

namespace Capturenito
{
    internal static class Program
    {
        public const string MutexName = @"Local\Capturenito.Instance";
        public const string ShowEventName = @"Local\Capturenito.ShowPanel";
        public const string ExitEventName = @"Local\Capturenito.Exit";

        /// <summary>
        /// Capturenito.exe          start (or, if already running, open the panel)
        /// Capturenito.exe --exit   stop the running instance
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            bool exitRequested = false;
            foreach (var a in args)
                if (a.Equals("--exit", StringComparison.OrdinalIgnoreCase) || a.Equals("/exit", StringComparison.OrdinalIgnoreCase))
                    exitRequested = true;

            // The manifest already declares Per-Monitor V2; this is a fallback when it is missing.
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    Signal(exitRequested ? ExitEventName : ShowEventName);
                    return;
                }
                if (exitRequested) return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Settings.Log(e.Exception);
                    try { Toast.ShowMessage("Terjadi error: " + e.Exception.Message, 5000); } catch { }
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    var ex = e.ExceptionObject as Exception;
                    if (ex != null) Settings.Log(ex);
                };

                Application.Run(new AppMain());
                GC.KeepAlive(mutex);
            }
        }

        static void Signal(string eventName)
        {
            try
            {
                using (var ev = EventWaitHandle.OpenExisting(eventName)) ev.Set();
            }
            catch { }
        }
    }
}
