using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace CarPlayAdvanced
{
    public partial class MainWindow : Window
    {
        readonly SelfTest selfTest;
        string gitBash;
        Job job;
        string headUnit = "169.254.199.99";
        readonly List<Control> actions;

        static readonly string[] Layouts = { "auto", "6wb", "6wa" };
        static readonly string[] LayoutNames = { "Automatic", "6WB", "6WA" };

        public MainWindow(SelfTest selfTest)
        {
            this.selfTest = selfTest;
            InitializeComponent();
            actions = new List<Control> { BtnInstallGit, BtnPcCheck, BtnCheckLink, BtnStatus, BtnSnapshot, BtnInstall, BtnRestart, BtnUninstall,
                                          BtnApplyLayout, BtnHudProbe, BtnStatus2, BtnRestart2, IpBox, ModeCombo, LayoutCombo, LayoutCombo2, DryRunChk };

            SideVersion.Text = "Version " + Payload.Version;
            DataHint.Text = "Your backups, logs and snapshots are kept in " + Payload.DataDir + ".";

            Nav1.Click += (s, e) => ShowPage(1);
            Nav2.Click += (s, e) => ShowPage(2);
            Nav3.Click += (s, e) => ShowPage(3);
            BtnGoInstall.Click += (s, e) => ShowPage(2);
            BtnPcCheck.Click += (s, e) => PcCheck();
            BtnInstallGit.Click += (s, e) => InstallGit();
            BtnCheckLink.Click += async (s, e) => await LinkCheck();
            BtnStatus.Click += (s, e) => Status();
            BtnStatus2.Click += (s, e) => Status();
            BtnSnapshot.Click += (s, e) => Snapshot(SnapLabel.Text);
            BtnOpenSnaps.Click += (s, e) => OpenFolder(Payload.SnapshotsDir);
            ModeCombo.SelectionChanged += (s, e) => UpdateInstallUi();
            DryRunChk.Click += (s, e) => UpdateInstallUi();
            BtnInstall.Click += (s, e) => Install();
            BtnRestart.Click += (s, e) => { if (Ask("Restart the head unit now? SSH closes with it.")) Restart(); };
            BtnRestart2.Click += (s, e) => { if (Ask("Restart the head unit now? SSH closes with it.")) Restart(); };
            BtnUninstall.Click += (s, e) => Uninstall();
            BtnApplyLayout.Click += (s, e) => SetLayout(Layouts[Math.Max(0, LayoutCombo2.SelectedIndex)], null);
            BtnHudProbe.Click += (s, e) => HudProbe();
            BtnOpenData.Click += (s, e) => OpenFolder(Payload.DataDir);
            BtnOpenBackups.Click += (s, e) => OpenFolder(Payload.BackupsDir);
            BtnOpenLogs.Click += (s, e) => OpenFolder(Payload.LogsDir);
            BtnClear.Click += (s, e) => LogBox.Clear();
            BtnStop.Click += (s, e) => { if (job != null && job.Stoppable && Ask("Stop this read-only step?")) { job.Kill(); Log("\n[stopped by you]\n"); } };
            Closing += (s, e) =>
            {
                if (job != null && !Ask("A step is still running. An install or uninstall keeps running on the head unit, but you will not see how it ends. Close anyway?", MessageBoxImage.Warning))
                    e.Cancel = true;
            };

            Log("CarPlay Advanced for Windows " + Payload.Version + ". Use at your own risk, only on a car you own; never while driving.\n");
            PcCheck();
            UpdateInstallUi();
            ShowPage(1);
            if (selfTest != null) ContentRendered += (s, e) => RunSelfTest();
        }

        // ------------------------------------------------------------------ small helpers
        static readonly Dictionary<string, (string glyph, Brush brush)> Marks = new Dictionary<string, (string, Brush)>
        {
            ["ok"] = ("✓", Brushes.SeaGreen), ["warn"] = ("!", Brushes.DarkOrange), ["fail"] = ("✗", Brushes.Crimson), ["info"] = ("•", Brushes.SlateGray),
        };

        void AddRow(Panel panel, string state, string text)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            dp.Children.Add(new TextBlock { Text = Marks[state].glyph, Width = 22, FontWeight = FontWeights.Bold, Foreground = Marks[state].brush });
            dp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Black });
            panel.Children.Add(dp);
        }

        void SetStep(int n, string state)
        {
            var t = (TextBlock)FindName("St" + n);
            var c = state == "ok" ? "#34D399" : state == "fail" ? "#F87171" : state == "warn" ? "#FBBF24" : "#6B7280";
            t.Text = state == "none" ? "○" : "●";
            t.Foreground = (Brush)new BrushConverter().ConvertFromString(c);
        }

        void Log(string s)
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => Log(s))); return; }
            LogBox.AppendText(s);
            LogBox.ScrollToEnd();
        }

        void ShowPage(int n)
        {
            for (int i = 1; i <= 3; i++)
            {
                ((FrameworkElement)FindName("Page" + i)).Visibility = i == n ? Visibility.Visible : Visibility.Collapsed;
                ((Button)FindName("Nav" + i)).Background = i == n ? (Brush)new BrushConverter().ConvertFromString("#374151") : Brushes.Transparent;
            }
            MainScroll.ScrollToTop();
        }

        bool Ask(string text, MessageBoxImage icon = MessageBoxImage.Question)
        {
            if (selfTest != null) { Log("[self-test: would ask] " + text + "\n"); return false; }
            return MessageBox.Show(this, text, "CarPlay Advanced", MessageBoxButton.YesNo, icon) == MessageBoxResult.Yes;
        }

        void Info(string text, MessageBoxImage icon = MessageBoxImage.Information)
        {
            if (selfTest != null) { Log("[self-test: would show] " + text + "\n"); return; }
            MessageBox.Show(this, text, "CarPlay Advanced", MessageBoxButton.OK, icon);
        }

        void OpenFolder(string p)
        {
            Directory.CreateDirectory(p);
            Process.Start(new ProcessStartInfo("explorer.exe", Job.Quote(p)) { UseShellExecute = true });
        }

        string HostArg => "root@" + headUnit;

        bool ReadHeadUnitBox()
        {
            var ip = IpBox.Text.Trim();
            if (!IPAddress.TryParse(ip, out _)) { Info("'" + ip + "' is not an IP address.", MessageBoxImage.Warning); return false; }
            headUnit = ip;
            SideHost.Text = HostArg;
            return true;
        }

        // ------------------------------------------------------------------ jobs
        void SetBusy(bool busy, string title)
        {
            foreach (var c in actions) c.IsEnabled = !busy;
            if (busy)
            {
                JobLabel.Text = "Running: " + title + " ...";
                BtnStop.Visibility = job != null && job.Stoppable ? Visibility.Visible : Visibility.Collapsed;
                Cursor = Cursors.AppStarting;
            }
            else
            {
                JobLabel.Text = "Idle";
                BtnStop.Visibility = Visibility.Collapsed;
                Cursor = null;
            }
        }

        bool StartProcess(string title, string exe, string[] args, bool stoppable, Action<int, string> onDone)
        {
            if (job != null) return false;
            job = new Job { Title = title, Stoppable = stoppable };
            Log($"\n===== {title}   ({DateTime.Now:HH:mm:ss}) =====\n");
            SetBusy(true, title);
            try
            {
                job.Start(exe, args, Log, (rc, text) => Dispatcher.BeginInvoke(new Action(() =>
                {
                    job = null;
                    Log($"----- finished: exit code {rc} -----\n");
                    SetBusy(false, "");
                    try { onDone(rc, text); } catch (Exception ex) { Log("\n[app error] " + ex.Message + "\n"); }
                })));
            }
            catch (Exception ex)
            {
                job = null;
                SetBusy(false, "");
                Log("Could not start: " + ex.Message + "\n");
                return false;
            }
            return true;
        }

        /// <summary>Runs one of the embedded scripts under Git for Windows' bash.</summary>
        bool RunScript(string title, string script, string[] args, bool stoppable, Action<int, string> onDone)
        {
            if (job != null) return false;
            if (gitBash == null)
            {
                Info("Git for Windows is needed first (it brings bash and ssh). Press \"Install Git for Windows\" on the Connect page.", MessageBoxImage.Warning);
                ShowPage(1);
                return false;
            }
            var all = new[] { Path.Combine(Payload.ToolsDir, "app-run.sh"), script }.Concat(args).ToArray();
            return StartProcess(title, gitBash, all, stoppable, onDone);
        }

        bool RunInstaller(string title, string[] args, bool stoppable, Action<int, string> onDone) =>
            RunScript(title, "run-installer.sh", args, stoppable, onDone);

        // ------------------------------------------------------------------ page 1: this PC
        void PcCheck()
        {
            PcChecks.Children.Clear();
            gitBash = Job.FindGitBash();
            if (gitBash != null) AddRow(PcChecks, "ok", "Git for Windows: " + gitBash);
            else AddRow(PcChecks, "fail", "Git for Windows is not installed. It is needed for its bash and ssh tools.");
            BtnInstallGit.Visibility = gitBash == null ? Visibility.Visible : Visibility.Collapsed;

            var eth = EthernetAdapters();
            if (eth.Count > 0) AddRow(PcChecks, "ok", "Ethernet adapter: " + string.Join(", ", eth.Select(a => $"{a.Name} ({(a.OperationalStatus == OperationalStatus.Up ? "connected" : "no cable link")})")));
            else AddRow(PcChecks, "warn", "No wired Ethernet adapter found. The ENET cable needs one (built in or USB-Ethernet).");
            SetStep(1, gitBash != null ? (linkOk ? "ok" : "none") : "fail");
        }

        bool linkOk;

        static List<NetworkInterface> EthernetAdapters()
        {
            var skip = new[] { "virtual", "hyper-v", "vpn", "tap-", "wintun", "tailscale", "vmware", "virtualbox", "loopback", "bluetooth", "docker", "wsl", "npcap", "zerotier", "wireguard" };
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.GigabitEthernet)
                    .Where(n => !skip.Any(k => (n.Description + " " + n.Name).ToLowerInvariant().Contains(k)))
                    .ToList();
            }
            catch { return new List<NetworkInterface>(); }
        }

        void InstallGit()
        {
            if (!Ask("Install Git for Windows now?\n\nIt is downloaded from the official winget source and installed silently; this accepts its licence (GPL v2). Windows may ask for permission. It can take a few minutes.")) return;
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
            if (!File.Exists(winget)) winget = "winget.exe";
            var args = new[] { "install", "--id", "Git.Git", "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements" };
            var started = StartProcess("Install Git for Windows", winget, args, false, (rc, text) =>
            {
                PcCheck();
                if (gitBash != null) Log("\nGit for Windows is installed.\n");
                else Info("Git for Windows could not be installed automatically. Install it from https://git-scm.com/download/win (all defaults are fine), then press Check again.", MessageBoxImage.Warning);
            });
            if (!started && job == null)
                Info("Windows Package Manager (winget) is not available. Install Git for Windows from https://git-scm.com/download/win (all defaults are fine), then press Check again.", MessageBoxImage.Warning);
        }

        // ------------------------------------------------------------------ page 1: the car
        async Task LinkCheck()
        {
            if (!ReadHeadUnitBox()) return;
            LinkChecks.Children.Clear();
            foreach (var ad in EthernetAdapters())
            {
                var ips = ad.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address.ToString()).ToList();
                var ll = ips.FirstOrDefault(i => i.StartsWith("169.254."));
                if (ad.OperationalStatus != OperationalStatus.Up) AddRow(LinkChecks, "warn", $"Ethernet '{ad.Name}': no cable link. Is the ENET cable plugged in at both ends, with the ignition on?");
                else if (ll != null) AddRow(LinkChecks, "ok", $"Ethernet '{ad.Name}' is connected, with link-local address {ll}.");
                else AddRow(LinkChecks, "warn", $"Ethernet '{ad.Name}' is connected but has no 169.254.x.x address yet ({string.Join(", ", ips)}). Windows assigns one 30-60 s after plugging in; the adapter must obtain its IP address automatically.");
            }
            AddRow(LinkChecks, "info", $"Trying {headUnit} port 22 ...");
            BtnCheckLink.IsEnabled = false;
            bool open = false;
            using (var c = new TcpClient())
            {
                try
                {
                    var t = c.ConnectAsync(headUnit, 22);
                    open = await Task.WhenAny(t, Task.Delay(4000)) == t && !t.IsFaulted && c.Connected;
                }
                catch { open = false; }
            }
            BtnCheckLink.IsEnabled = job == null;
            if (open)
            {
                AddRow(LinkChecks, "ok", $"{headUnit} answers on port 22: SSH is open. You can install now.");
                linkOk = true; SetStep(1, "ok");
            }
            else
            {
                AddRow(LinkChecks, "fail", $"{headUnit} does not answer on port 22 (SSH).");
                AddRow(LinkChecks, "info", "Ignition on and the iDrive fully started? ENET cable in at both ends? Enable SSH pressed in bavarian-ssh-client (again after any restart)? Wi-Fi off? The right address?");
                linkOk = false; SetStep(1, "fail");
            }
        }

        string ReadCarInfo(string text)
        {
            var m = Regex.Match(text, @"Head unit: (iDrive \d), ([^\r\n]+)");
            if (!m.Success) return null;
            SideCar.Text = m.Groups[1].Value + "\n" + m.Groups[2].Value;
            return m.Groups[1].Value + ", " + m.Groups[2].Value;
        }

        void Status()
        {
            if (!ReadHeadUnitBox()) return;
            RunInstaller("Head unit status (read only)", new[] { "status", "--host", HostArg }, true, (rc, text) =>
            {
                var info = ReadCarInfo(text);
                if (rc == 0)
                {
                    linkOk = true; SetStep(1, "ok");
                    if (info != null) AddRow(LinkChecks, "ok", "Head unit: " + info);
                    AddRow(LinkChecks, "ok", "Status read. The full report is in the output panel.");
                }
                else AddRow(LinkChecks, "fail", $"Could not read the status (exit code {rc}). See the output panel.");
            });
        }

        void Snapshot(string label)
        {
            if (!ReadHeadUnitBox()) return;
            label = Regex.Replace(label.Trim(), "[^A-Za-z0-9_-]", "-");
            if (label == "") label = "snapshot";
            RunScript($"Snapshot '{label}' (read only)", "hu-snapshot.sh", new[] { label, HostArg }, true, (rc, text) =>
            {
                SnapCard.Visibility = Visibility.Visible;
                SnapResult.Children.Clear();
                var m = Regex.Match(text, @"snapshot complete in Snapshots\\(\S+)");
                if (rc == 0 && m.Success)
                {
                    AddRow(SnapResult, "ok", "Snapshot complete: " + Path.Combine(Payload.SnapshotsDir, m.Groups[1].Value));
                    foreach (var l in text.Split('\n'))
                        if (Regex.IsMatch(l, "^(Files copied|Links recorded|Missing|Unreadable):")) AddRow(SnapResult, "info", l.Trim());
                    AddRow(SnapResult, "warn", "Copy the Snapshots folder to a USB stick or cloud drive as well.");
                }
                else AddRow(SnapResult, "fail", $"The snapshot failed or is incomplete (exit code {rc}). Do not rely on it; run it again. Details in the output panel.");
            });
        }

        // ------------------------------------------------------------------ page 2: install
        string[] ModeArgs()
        {
            switch (ModeCombo.SelectedIndex) { case 1: return new[] { "--hud" }; case 2: return new[] { "--full" }; default: return new string[0]; }
        }

        void UpdateInstallUi()
        {
            if (ModeHint == null) return;
            switch (ModeCombo.SelectedIndex)
            {
                case 1: ModeHint.Text = "Arrow, distance and street in the cluster and HUD. Changes nothing in the HMI itself."; break;
                case 2: ModeHint.Text = "The whole CarPlay Advanced Settings menu. Only on a supported HMI build; on iDrive 6 only if the car is coded for apps (A4A)."; break;
                default: ModeHint.Text = "iDrive 6: turn-by-turn directions only. iDrive 5: the full plugin (menu, full screen, knob and touchpad)."; break;
            }
            bool dry = DryRunChk.IsChecked == true;
            BtnInstall.Content = dry ? "Run dry run" : "Install";
            InstallWarn.Visibility = dry ? Visibility.Collapsed : Visibility.Visible;
        }

        void Install()
        {
            if (!ReadHeadUnitBox()) return;
            bool dry = DryRunChk.IsChecked == true;
            int li = Math.Max(0, LayoutCombo.SelectedIndex);
            string layout = Layouts[li];
            string modeName = ((ComboBoxItem)ModeCombo.SelectedItem).Content.ToString();
            if (!dry && !Ask($"Install CarPlay Advanced on the head unit at {headUnit}?\n\nWhat: {modeName}\nCluster layout: {LayoutNames[li]}\n\n" +
                             "Every file it changes is backed up first; Uninstall puts it back. You do this at your own risk.", MessageBoxImage.Warning))
            {
                Log("Install cancelled, nothing changed.\n");
                return;
            }
            var args = new[] { "install" }.Concat(dry ? new[] { "--dry-run" } : new string[0]).Concat(ModeArgs()).Concat(new[] { "--host", HostArg }).ToArray();
            RunInstaller(dry ? "Dry run (read only)" : "INSTALL", args, dry, (rc, text) =>
            {
                InstallResult.Children.Clear();
                var info = ReadCarInfo(text);
                if (info != null) AddRow(InstallResult, "info", "Head unit: " + info);
                var mm = Regex.Match(text, @"Install mode: (\w+)");
                if (mm.Success) AddRow(InstallResult, "info", "Install mode: " + mm.Groups[1].Value + (mm.Groups[1].Value == "hud" ? " (turn-by-turn directions in the cluster and HUD)" : " (full plugin)"));
                var cl = Regex.Match(text, @"(?m)^\s+(most|kombi|both): ([^\r\n]+)");
                if (cl.Success) AddRow(InstallResult, "info", "Cluster: " + cl.Groups[1].Value + " - " + cl.Groups[2].Value);

                bool unsupported = text.Contains("not supported yet");
                bool fullRefused = text.Contains("not in the supported list") && text.Contains("with --hud");
                if (dry)
                {
                    if (rc == 0 && !unsupported)
                    {
                        AddRow(InstallResult, "ok", "Dry run passed: every check is fine and nothing was changed. The plan is in the output panel.");
                        AddRow(InstallResult, "info", $"Cluster layout {LayoutNames[li]} would be set after the install. Untick Dry run only and press Install to install.");
                        SetStep(2, "warn");
                    }
                    else ReportFailure(rc, unsupported, fullRefused, true);
                    return;
                }
                if (rc == 0 && text.Contains("Done: CarPlay Advanced Settings is installed"))
                {
                    SetStep(2, "ok");
                    AddRow(InstallResult, "ok", "Installed. Backups are in " + Payload.BackupsDir + ".");
                    SetLayout(layout, ok =>
                    {
                        if (ok) AddRow(InstallResult, "ok", $"Cluster layout set to {LayoutNames[li]}.");
                        else AddRow(InstallResult, "warn", "The cluster layout could not be set. Try again from Remove & tools after the restart.");
                        if (Ask("Installed.\n\nThe head unit needs a restart for everything to apply. Restart it now?\n(SSH closes with it.)")) Restart();
                        else AddRow(InstallResult, "warn", "Not restarted yet: use Restart head unit below, or switch the ignition off and on.");
                    });
                }
                else
                {
                    SetStep(2, "fail");
                    ReportFailure(rc, unsupported, fullRefused, false);
                }
            });
        }

        void ReportFailure(int rc, bool unsupported, bool fullRefused, bool dry)
        {
            if (unsupported)
                AddRow(InstallResult, "fail", "The installer says this head unit software is not supported yet, so nothing was installed. Choose \"Turn-by-turn directions only\" (it does not patch the iDrive program), or report the build to the project.");
            else if (fullRefused)
            {
                AddRow(InstallResult, "fail", "The full plugin does not support this head unit software (it patches the iDrive program at fixed addresses), so nothing was installed.");
                AddRow(InstallResult, "warn", "The turn-by-turn directions do not need that patch: choose \"Turn-by-turn directions only (--hud)\" and try again.");
            }
            else if (dry)
                AddRow(InstallResult, "fail", $"The dry run stopped (exit code {rc}). Nothing was changed. Read the ERROR line in the output panel.");
            else
                AddRow(InstallResult, "fail", $"The install did not finish (exit code {rc}). The head unit rolls back by itself if a step fails there. Read the ERROR lines in the output panel; the log is in {Payload.LogsDir}.");
        }

        // ------------------------------------------------------------------ restart, layout, uninstall, probe
        void Restart()
        {
            if (!ReadHeadUnitBox()) return;
            RunInstaller("Restart head unit", new[] { "restart", "--host", HostArg }, false, (rc, text) =>
            {
                if (rc == 0) Info("The head unit is restarting; it is back in about a minute.\nPress Enable SSH again in bavarian-ssh-client before the next step here.");
                else if (rc == 3) Info("The head unit did not confirm the restart. Switch the ignition off and on.");
                else Info($"The restart command failed (exit code {rc}). Switch the ignition off and on.");
                linkOk = false; SetStep(1, "warn");
            });
        }

        /// <param name="then">null: report in a message box; else called with the result (after an install)</param>
        void SetLayout(string layout, Action<bool> then)
        {
            if (!ReadHeadUnitBox()) { then?.Invoke(false); return; }
            var started = RunScript("Cluster layout: " + layout, "hu-cluster-layout.sh", new[] { layout, HostArg }, false, (rc, text) =>
            {
                if (then != null) { then(rc == 0); return; }
                if (rc == 0) Info("Done. Now reconnect CarPlay (unplug and plug in the iPhone) and start a route.");
                else Info($"Could not set the layout (exit code {rc}). Is SSH enabled? See the output panel.", MessageBoxImage.Warning);
            });
            if (!started) then?.Invoke(false);
        }

        void Uninstall()
        {
            if (!ReadHeadUnitBox()) return;
            if (!Ask($"Uninstall CarPlay Advanced from the head unit at {headUnit} and put the original files back?", MessageBoxImage.Warning))
            {
                Log("Uninstall cancelled, nothing changed.\n");
                return;
            }
            RunInstaller("UNINSTALL", new[] { "uninstall", "--yes", "--host", HostArg }, false, (rc, text) =>
            {
                if (rc == 0 && text.Contains("Done: CarPlay Advanced Settings is uninstalled"))
                {
                    SetStep(2, "none");
                    if (Ask("Uninstalled.\n\nRestart the head unit now so the running system lets go of the plugin?")) Restart();
                }
                else Info($"The uninstall did not finish (exit code {rc}). Nothing is half-done on the head unit; read the output panel.", MessageBoxImage.Warning);
            });
        }

        void HudProbe()
        {
            if (!ReadHeadUnitBox()) return;
            if (gitBash == null) { Info("Git for Windows is needed first.", MessageBoxImage.Warning); return; }
            var args = string.Join(" ", new[] { Path.Combine(Payload.ToolsDir, "console-run.sh"), "hud-probe", "--host", HostArg }.Select(Job.Quote));
            Process.Start(new ProcessStartInfo(gitBash, args) { UseShellExecute = true, WorkingDirectory = Payload.AppDir });
            Log("HUD probe started in its own window (it asks what you see). Its result is saved in " + Payload.BackupsDir + ".\n");
        }

        // ------------------------------------------------------------------ developer self-test
        void RunSelfTest()
        {
            ShowPage(selfTest.Page);
            if (selfTest.Action.StartsWith("dry")) { DryRunChk.IsChecked = true; UpdateInstallUi(); }
            if (selfTest.Action.StartsWith("dry:"))         // dry:<address>: run a real dry run against that address
            {
                IpBox.Text = selfTest.Action.Substring(4);
                Install();
            }
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
            t.Tick += (s, e) =>
            {
                if (job != null) return;
                t.Stop();
                UpdateLayout();
                var src = PresentationSource.FromVisual(this);
                double sx = src?.CompositionTarget.TransformToDevice.M11 ?? 1, sy = src?.CompositionTarget.TransformToDevice.M22 ?? 1;
                var rtb = new RenderTargetBitmap((int)(ActualWidth * sx), (int)(ActualHeight * sy), 96 * sx, 96 * sy, PixelFormats.Pbgra32);
                rtb.Render((Visual)Content);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(selfTest.Png)) enc.Save(fs);
                Close();
            };
            t.Start();
        }
    }
}
