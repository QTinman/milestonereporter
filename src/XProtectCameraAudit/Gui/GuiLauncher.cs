using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace XProtectCameraAudit.Gui
{
    /// <summary>
    /// Opens the window when the tool is started with no arguments. The program stays a
    /// console application so the command line keeps its output and exit codes; started
    /// by double-click, the console window it was given is let go.
    /// </summary>
    static class GuiLauncher
    {
        [DllImport("kernel32.dll")]
        static extern bool FreeConsole();

        [DllImport("kernel32.dll")]
        static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

        public static int Run()
        {
            // Alone on the console = it was made for us (Explorer); a shell's console is left be.
            try { if (GetConsoleProcessList(new uint[2], 2) <= 1) FreeConsole(); }
            catch { }

            // The window has its own STA thread (file dialogs need it); Main stays as it
            // is for the command line, and each run gets a plain thread like Main's.
            var ui = new Thread(() =>
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();
            return 0;
        }
    }
}
