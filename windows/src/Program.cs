using System;
using System.IO;
using System.Windows;

namespace CarPlayAdvanced
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Called by hu-snapshot.sh: the head unit's stream on stdin -> a snapshot folder.
            if (args.Length == 2 && args[0] == "--parse-snapshot")
                return SnapshotParser.Run(args[1]);

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.DispatcherUnhandledException += (s, e) =>
            {
                MessageBox.Show("Unexpected error:\n\n" + e.Exception.Message, "CarPlay Advanced", MessageBoxButton.OK, MessageBoxImage.Error);
                e.Handled = true;
            };
            MainWindow win;
            try
            {
                Payload.Prepare();
                win = new MainWindow(SelfTest.Parse(args));
            }
            catch (Exception ex)
            {
                MessageBox.Show("CarPlay Advanced could not start:\n\n" + ex.Message, "CarPlay Advanced", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
            return app.Run(win);
        }
    }

    /// <summary>Developer self-test: --selftest &lt;png&gt; [page] renders the window to a PNG and exits.</summary>
    public sealed class SelfTest
    {
        public string Png;
        public int Page = 1;
        public string Action = "";

        public static SelfTest Parse(string[] args)
        {
            if (args.Length < 2 || args[0] != "--selftest") return null;
            var t = new SelfTest { Png = Path.GetFullPath(args[1]) };
            if (args.Length > 2 && int.TryParse(args[2], out var p)) t.Page = p;
            if (args.Length > 3) t.Action = args[3];
            return t;
        }
    }
}
