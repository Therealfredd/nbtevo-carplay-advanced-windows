using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;

namespace CarPlayAdvanced
{
    /// <summary>
    /// The installer, plugin and scripts travel inside the exe. At start they are written to
    /// %LOCALAPPDATA%\CarPlayAdvanced\app-&lt;hash&gt;\ (once per version) and checked; older versions are removed.
    /// Your backups, logs and snapshots live in Documents\CarPlay Advanced\ instead, which is never cleaned up.
    /// </summary>
    public static class Payload
    {
        const string Prefix = "payload/";
        // Files that run under bash or ksh, or are uploaded to the head unit as text: must have Unix line endings.
        static readonly string[] TextExt = { ".sh", ".ksh", ".xml", ".manifest" };

        public static string AppDir { get; private set; }
        public static string RepoDir => Path.Combine(AppDir, "repo");
        public static string ToolsDir => Path.Combine(AppDir, "tools");
        public static string DataDir { get; private set; }
        public static string BackupsDir => Path.Combine(DataDir, "Backups");
        public static string SnapshotsDir => Path.Combine(DataDir, "Snapshots");
        public static string LogsDir => Path.Combine(DataDir, "Logs");
        public static string ExePath => Assembly.GetExecutingAssembly().Location;
        public static string Version
        {
            get
            {
                var a = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                return a?.InformationalVersion ?? "?";
            }
        }

        public static void Prepare()
        {
            var asm = Assembly.GetExecutingAssembly();
            var names = asm.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            if (names.Count == 0) throw new InvalidOperationException("This exe has no installer files inside (bad build).");

            var files = new List<KeyValuePair<string, byte[]>>();
            using (var sha = SHA256.Create())
            {
                foreach (var n in names)
                {
                    byte[] data;
                    using (var s = asm.GetManifestResourceStream(n))
                    using (var ms = new MemoryStream()) { s.CopyTo(ms); data = ms.ToArray(); }
                    var rel = n.Substring(Prefix.Length).Replace('\\', '/');
                    if (TextExt.Contains(Path.GetExtension(rel).ToLowerInvariant())) data = ToLf(data);
                    var nameBytes = System.Text.Encoding.UTF8.GetBytes(rel + "\0");
                    sha.TransformBlock(nameBytes, 0, nameBytes.Length, null, 0);
                    sha.TransformBlock(data, 0, data.Length, null, 0);
                    files.Add(new KeyValuePair<string, byte[]>(rel, data));
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                var hash = BitConverter.ToString(sha.Hash, 0, 6).Replace("-", "").ToLowerInvariant();

                var baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CarPlayAdvanced");
                AppDir = Path.Combine(baseDir, "app-" + hash);
                if (!IsComplete(AppDir, files))
                {
                    if (Directory.Exists(AppDir)) Directory.Delete(AppDir, true);
                    var tmp = AppDir + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    foreach (var f in files)
                    {
                        var p = Path.Combine(tmp, f.Key.Replace('/', Path.DirectorySeparatorChar));
                        Directory.CreateDirectory(Path.GetDirectoryName(p));
                        File.WriteAllBytes(p, f.Value);
                    }
                    Directory.Move(tmp, AppDir);
                    if (!IsComplete(AppDir, files)) throw new IOException("The installer files could not be written to " + AppDir);
                }
                // Older versions of the app's files (never the data folder).
                foreach (var d in Directory.GetDirectories(baseDir, "app-*"))
                    if (!string.Equals(d, AppDir, StringComparison.OrdinalIgnoreCase))
                        try { Directory.Delete(d, true); } catch { }
            }

            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CarPlay Advanced");
            Directory.CreateDirectory(BackupsDir);
            Directory.CreateDirectory(SnapshotsDir);
            Directory.CreateDirectory(LogsDir);

            // Inherited by every script the app starts (also the HUD probe's own console window).
            Environment.SetEnvironmentVariable("CPA_DATA", DataDir);
            Environment.SetEnvironmentVariable("CPA_EXE", ExePath);
        }

        static bool IsComplete(string dir, List<KeyValuePair<string, byte[]>> files)
        {
            if (!Directory.Exists(dir)) return false;
            foreach (var f in files)
            {
                var p = Path.Combine(dir, f.Key.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(p)) return false;
                var b = File.ReadAllBytes(p);
                if (b.Length != f.Value.Length || !b.SequenceEqual(f.Value)) return false;
            }
            return true;
        }

        /// <summary>CRLF -> LF (a checkout with Windows line endings would break the head unit's scripts).</summary>
        static byte[] ToLf(byte[] b)
        {
            if (Array.IndexOf(b, (byte)13) < 0) return b;
            var o = new MemoryStream(b.Length);
            for (int i = 0; i < b.Length; i++)
            {
                if (b[i] == 13 && i + 1 < b.Length && b[i + 1] == 10) continue;
                o.WriteByte(b[i]);
            }
            return o.ToArray();
        }
    }
}
