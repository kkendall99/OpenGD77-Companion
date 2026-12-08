// OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
// see license.txt. No commercial use.
//
// A window on an OpenGD77 radio over its USB cable: for now the TYT MD-9600,
// with the KD7YCX Edition firmware that has the USB link
// (docs/development.md). Called APRS Companion up to 1.6.

using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("OpenGD77 Companion")]
[assembly: AssemblyProduct("OpenGD77 Companion")]
[assembly: AssemblyCopyright("Copyright (C) 2026 KD7YCX. OpenGD77 licence, no commercial use.")]
[assembly: AssemblyVersion("1.12.0.0")]
[assembly: AssemblyFileVersion("1.12.0.0")]

namespace OpenGD77Companion
{
    public static class Program
    {
        public const string Name = "OpenGD77 Companion";
        public const string Version = "1.12";

        // Where the program keeps what it hears. The preview (companion/preview)
        // points it somewhere else, so that its pretend stations never mix with real ones.
        private static string dataFolder;

        public static string DataFolder
        {
            get { return dataFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Core.DataFolder.Name); }
            internal set { dataFolder = value; }
        }

        // What became of the folder of the program's old name, for the Details
        // page; null when there was nothing to do.
        public static string DataFolderNote { get; private set; }

        // The program's picture, for the corner of a window and the taskbar:
        // the same file the .exe itself shows in a folder (app.ico, made by
        // icon/make_icon.py). Null if it cannot be read; the window then keeps
        // the standard one.
        private static Icon windowIcon;
        private static bool windowIconTried;

        public static Icon WindowIcon()
        {
            if (!windowIconTried)
            {
                windowIconTried = true;
                try
                {
                    using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("app.ico"))
                    {
                        if (s != null)
                        {
                            windowIcon = new Icon(s);
                        }
                    }
                }
                catch (Exception)
                {
                    windowIcon = null;
                }
            }
            return windowIcon;
        }

        [STAThread]
        public static void Main()
        {
            // Started twice by a double double-click: the second copy could not
            // have the radio's port, and would say so confusingly.
            Mutex once = null;
            bool first = true;
            try
            {
                // The name it had as APRS Companion, so that an older copy
                // and this one never run at once: both would want the radio.
                once = new Mutex(true, @"Local\APRS-Companion-KD7YCX", out first);
            }
            catch (UnauthorizedAccessException)
            {
                first = false; // a copy started by another account holds it
            }
            catch (Exception)
            {
                first = true;  // the check itself failed: better two copies than none
            }
            try
            {
                if (!first)
                {
                    MessageBox.Show("The companion is already running. Look for its window on the taskbar.", Name,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                // Before anything reads or writes it: the old name's folder,
                // the first time.
                if (dataFolder == null)
                {
                    dataFolder = Core.DataFolder.Choose(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), note => DataFolderNote = note);
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) =>
                {
                    Problem(e.Exception);
                    try
                    {
                        WindowProblem?.Invoke(e.Exception);
                    }
                    catch (Exception)
                    {
                        // The window itself is what failed; the file has it.
                    }
                };
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Problem(e.ExceptionObject as Exception);

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            finally
            {
                if (once != null)
                {
                    once.Dispose();
                }
            }
        }

        // A problem on the window's thread, for its Details page, so that "Copy
        // everything" carries it. Called on the window's thread.
        public static event Action<Exception> WindowProblem;

        // Anything unexpected goes to a file in the data folder, so that it can
        // be sent in; the program carries on where it can.
        public static void Problem(Exception e)
        {
            try
            {
                Directory.CreateDirectory(DataFolder);
                File.AppendAllText(Path.Combine(DataFolder, "problems.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Name + " " + Version + "\r\n" + e + "\r\n\r\n");
            }
            catch (Exception)
            {
                // Nowhere left to put it.
            }
        }
    }
}
