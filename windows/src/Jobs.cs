using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace CarPlayAdvanced
{
    /// <summary>Runs one process at a time with no window, stdin closed, and its output streamed back as text.</summary>
    public sealed class Job
    {
        public string Title;
        public bool Stoppable;
        Process proc;
        readonly StringBuilder text = new StringBuilder();

        public static string FindGitBash()
        {
            var cands = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Git\bin\bash.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Git\bin\bash.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Git\bin\bash.exe"),
            }.ToList();
            // git.exe on PATH: ...\Git\cmd\git.exe -> ...\Git\bin\bash.exe
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
            {
                try
                {
                    if (dir.Length == 0 || !File.Exists(Path.Combine(dir, "git.exe"))) continue;
                    var gitRoot = Path.GetDirectoryName(dir.TrimEnd('\\'));
                    if (gitRoot != null) cands.Add(Path.Combine(gitRoot, @"bin\bash.exe"));
                }
                catch { }
            }
            return cands.FirstOrDefault(File.Exists);
        }

        /// <summary>Windows command-line quoting (CommandLineToArgvW / MSVCRT rules).</summary>
        public static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"', '&', '|', '<', '>', '^' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int bs = 0;
            foreach (var c in a)
            {
                if (c == '\\') { bs++; continue; }
                if (c == '"') { sb.Append('\\', bs * 2 + 1); bs = 0; sb.Append('"'); continue; }
                sb.Append('\\', bs); bs = 0; sb.Append(c);
            }
            sb.Append('\\', bs * 2).Append('"');
            return sb.ToString();
        }

        /// <param name="onOutput">called on a worker thread with each piece of text</param>
        /// <param name="onExit">called on a worker thread with the exit code and the whole output</param>
        public void Start(string exe, string[] args, Action<string> onOutput, Action<int, string> onExit)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = string.Join(" ", args.Select(Quote)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Payload.AppDir,
            };
            proc = Process.Start(psi);
            proc.StandardInput.Close();
            void Pump(StreamReader r)
            {
                var buf = new char[4096];
                int n;
                while ((n = r.Read(buf, 0, buf.Length)) > 0)
                {
                    var s = new string(buf, 0, n).Replace("\r\n", "\n");
                    lock (text) text.Append(s);
                    onOutput(s);
                }
            }
            var tOut = new Thread(() => Pump(proc.StandardOutput)) { IsBackground = true };
            var tErr = new Thread(() => Pump(proc.StandardError)) { IsBackground = true };
            tOut.Start(); tErr.Start();
            new Thread(() =>
            {
                proc.WaitForExit();
                tOut.Join(); tErr.Join();
                string all; lock (text) all = text.ToString();
                onExit(proc.ExitCode, all);
            }) { IsBackground = true }.Start();
        }

        /// <summary>Stops the process and everything it started (bash, ssh).</summary>
        public void Kill()
        {
            try
            {
                if (proc == null || proc.HasExited) return;
                var k = Process.Start(new ProcessStartInfo("taskkill.exe", "/T /F /PID " + proc.Id) { CreateNoWindow = true, UseShellExecute = false });
                k?.WaitForExit(5000);
            }
            catch { }
        }
    }
}
