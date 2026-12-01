using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CarPlayAdvanced
{
    /// <summary>
    /// Turns the stream of hu-snapshot-remote.ksh (on stdin) into a snapshot folder: files\&lt;path&gt; (raw bytes), listings\*.txt,
    /// MANIFEST.tsv (kind, size, sha256, path, note), SUMMARY.txt and, only when the whole stream arrived and every file's size
    /// checked out, COMPLETE. A snapshot without COMPLETE must not be trusted.
    /// </summary>
    public static class SnapshotParser
    {
        static readonly Regex Bad = new Regex("[<>:\"|?*\\x00-\\x1f]");
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        sealed class StreamError : Exception { public StreamError(string m) : base(m) { } }

        /// <summary>stdin in small reads: asking a Cygwin/MSYS pipe (Git's ssh) for megabytes in one read can hang.</summary>
        sealed class ChunkReader
        {
            readonly Stream s;
            byte[] buf = new byte[1 << 20];
            int start, end;
            bool eof;
            public ChunkReader(Stream s) { this.s = s; }

            bool Fill()
            {
                if (eof) return false;
                if (start > 0) { Buffer.BlockCopy(buf, start, buf, 0, end - start); end -= start; start = 0; }
                if (end + 65536 > buf.Length) Array.Resize(ref buf, buf.Length * 2);
                int n = s.Read(buf, end, 65536);
                if (n <= 0) { eof = true; return false; }
                end += n;
                return true;
            }

            public byte[] ReadLine()
            {
                int scanned = 0;                     // bytes after start already searched (Fill may move the data)
                while (true)
                {
                    int i = Array.IndexOf(buf, (byte)10, start + scanned, end - start - scanned);
                    if (i >= 0)
                    {
                        var line = new byte[i + 1 - start];
                        Buffer.BlockCopy(buf, start, line, 0, line.Length);
                        start = i + 1;
                        return line;
                    }
                    scanned = end - start;
                    if (!Fill())
                    {
                        var rest = new byte[end - start];
                        Buffer.BlockCopy(buf, start, rest, 0, rest.Length);
                        start = end;
                        return rest;
                    }
                }
            }

            public byte[] Read(long n)
            {
                var o = new MemoryStream();
                while (o.Length < n)
                {
                    if (start == end && !Fill()) break;
                    int take = (int)Math.Min(n - o.Length, end - start);
                    o.Write(buf, start, take);
                    start += take;
                }
                return o.ToArray();
            }
        }

        public static int Run(string outDir)
        {
            var stdout = new StreamWriter(Console.OpenStandardOutput(), Utf8) { AutoFlush = true };
            var stderr = new StreamWriter(Console.OpenStandardError(), Utf8) { AutoFlush = true };
            try
            {
                stdout.Write(Parse(new ChunkReader(Console.OpenStandardInput()), outDir, stderr));
                return 0;
            }
            catch (Exception e) when (e is StreamError || e is FormatException || e is IOException)
            {
                stderr.Write("\nSNAPSHOT FAILED: " + e.Message + "\nThis snapshot is incomplete (no COMPLETE file): do not rely on it. Run it again.\n");
                return 1;
            }
        }

        static string LocalPath(string root, string remote)
        {
            var parts = remote.Trim('/').Split('/').Where(p => p != "" && p != "." && p != "..").Select(p => Bad.Replace(p, "_"));
            return Path.Combine(new[] { root, "files" }.Concat(parts).ToArray());
        }

        static string Line(ChunkReader r)
        {
            var b = r.ReadLine();
            if (b.Length == 0) throw new StreamError("the stream ended early (connection lost?)");
            return Utf8.GetString(b).TrimEnd('\r', '\n');
        }

        static List<string> TextBlock(ChunkReader r, string end)
        {
            var lines = new List<string>();
            while (true)
            {
                var l = Line(r);
                if (l == end) return lines;
                lines.Add(l);
            }
        }

        static string Parse(ChunkReader r, string outDir, TextWriter progress)
        {
            Directory.CreateDirectory(Path.Combine(outDir, "files"));
            Directory.CreateDirectory(Path.Combine(outDir, "listings"));
            var manifest = new List<string[]>();
            var counts = new Dictionary<string, int> { ["file"] = 0, ["link"] = 0, ["missing"] = 0, ["unreadable"] = 0, ["other"] = 0, ["dir"] = 0 };
            long total = 0;
            var first = Line(r);
            if (!first.StartsWith("@@BEGIN 1 ")) throw new StreamError("unexpected start of stream: " + Cut(first, 120));
            var node = first.Substring("@@BEGIN 1 ".Length);
            using (var sha = SHA256.Create())
            {
                while (true)
                {
                    var line = Line(r);
                    if (line == "@@END") break;
                    int sp = line.IndexOf(' ');
                    var tag = sp < 0 ? line : line.Substring(0, sp);
                    var rest = sp < 0 ? "" : line.Substring(sp + 1);
                    switch (tag)
                    {
                        case "@@T":
                            {
                                var name = Bad.Replace(rest.Replace('/', '_'), "_").Trim('_');
                                if (name == "") name = "block";
                                File.WriteAllText(Path.Combine(outDir, "listings", name + ".txt"), string.Join("\n", TextBlock(r, "@@TEND")) + "\n", Utf8);
                                break;
                            }
                        case "@@F":
                            {
                                int sp2 = rest.IndexOf(' ');
                                if (sp2 < 0) throw new StreamError("bad file header: " + Cut(line, 120));
                                long size = long.Parse(rest.Substring(0, sp2));
                                var path = rest.Substring(sp2 + 1);
                                var data = r.Read(size);
                                if (data.Length != size) throw new StreamError($"{path}: got {data.Length} of {size} bytes");
                                var trailer = Line(r);
                                if (trailer != "@@E " + size) throw new StreamError($"{path}: changed while it was read, or the stream is out of step ({Cut(trailer, 60)})");
                                var dest = LocalPath(outDir, path);
                                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                                File.WriteAllBytes(dest, data);
                                var h = BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
                                manifest.Add(new[] { "file", size.ToString(), h, path, "" });
                                counts["file"]++;
                                total += size;
                                if (counts["file"] % 100 == 0) progress.Write($"    ... {counts["file"]} files, {total / 1e6:0.0} MB\n");
                                break;
                            }
                        case "@@L":
                            {
                                var info = string.Join(" ", TextBlock(r, "@@LEND"));
                                int a = info.IndexOf(" -> ", StringComparison.Ordinal);
                                manifest.Add(new[] { "link", "", "", rest, a >= 0 ? info.Substring(a + 4) : info });
                                counts["link"]++;
                                break;
                            }
                        case "@@D":
                            manifest.Add(new[] { "dir", "", "", rest, "" });
                            counts["dir"]++;
                            break;
                        case "@@X":
                        case "@@U":
                        case "@@O":
                            {
                                var kind = tag == "@@X" ? "missing" : tag == "@@U" ? "unreadable" : "other";
                                manifest.Add(new[] { kind, "", "", rest, "" });
                                counts[kind]++;
                                break;
                            }
                        default:
                            throw new StreamError("unexpected line in the stream: " + Cut(line, 120));
                    }
                }
            }
            var sb = new StringBuilder("kind\tsize\tsha256\tpath\tnote\n");
            foreach (var row in manifest) sb.Append(string.Join("\t", row)).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "MANIFEST.tsv"), sb.ToString(), Utf8);
            var summary = $"Head unit node: {node}\nFiles copied: {counts["file"]} ({total / 1e6:0.0} MB)\nLinks recorded: {counts["link"]}\n" +
                          $"Folders: {counts["dir"]}\nMissing: {counts["missing"]}\nUnreadable: {counts["unreadable"]}\nOther (not a regular file): {counts["other"]}\n";
            File.WriteAllText(Path.Combine(outDir, "SUMMARY.txt"), summary, Utf8);
            File.WriteAllText(Path.Combine(outDir, "COMPLETE"), "The whole stream arrived and every file size checked out.\n", Utf8);
            return summary;
        }

        static string Cut(string s, int n) => s.Length <= n ? s : s.Substring(0, n);
    }
}
