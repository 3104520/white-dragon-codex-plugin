using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DragonQuota
{
    internal sealed class InstalledPlugin
    {
        public string Name;
        public string Source;
        public string Version;
        public bool Enabled;
    }

    internal static class PluginCatalog
    {
        // Read the same installed view as Codex. Never read plugin files, config, credentials or tool arguments.
        public static async Task<InstalledPlugin[]> ReadAsync(bool includeCloud = false, string proxy = null)
        {
            string executable = CodexUsage.FindCodex();
            if (executable == null) return null;
            if (includeCloud)
                return Parse(await ReadJson(executable, "plugin list --json", Task.Delay(45000), proxy).ConfigureAwait(false));

            // An unscoped list can still contact remote services with remote_plugin off.
            // Query registered sources individually and bound the duration of the entire local read.
            Task timeout = Task.Delay(12000);
            var json = await ReadJson(executable, "plugin marketplace list --json", timeout, null).ConfigureAwait(false);
            if (json == null) return null;
            var sources = CodexUsage.GetValue(CodexUsage.Parse(json), "marketplaces") as object[];
            if (sources == null) return null;
            var entries = new List<InstalledPlugin>();
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in sources)
            {
                string name = CodexUsage.GetString(source as Dictionary<string, object>, "name");
                if (String.IsNullOrWhiteSpace(name) || name.Length > 200 ||
                    name.Any(c => c == '"' || c == '\\' || Char.IsControl(c)) || !visited.Add(name)) continue;
                if (timeout.IsCompleted) return null;
                string command = "plugin list --json --marketplace=\"" + name + "\"";
                var local = Parse(await ReadJson(executable, command, timeout, null).ConfigureAwait(false));
                if (local == null) return null;
                entries.AddRange(local);
            }
            return entries.ToArray();
        }

        private static async Task<string> ReadJson(string executable, string command, Task timeout, string proxy)
        {
            var start = new ProcessStartInfo(executable, command) {
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            if (!String.IsNullOrEmpty(proxy))
                start.EnvironmentVariables["HTTP_PROXY"] = start.EnvironmentVariables["HTTPS_PROXY"] = proxy;
            using (var process = new Process { StartInfo = start })
            {
                bool started = false;
                try
                {
                    started = process.Start();
                    if (!started) return null;
                    process.StandardInput.Close();
                    process.BeginErrorReadLine();
                    var read = process.StandardOutput.ReadToEndAsync();
                    if (await Task.WhenAny(read, timeout).ConfigureAwait(false) != read) return null;
                    string json = await read.ConfigureAwait(false);
                    if (!process.WaitForExit(500) || process.ExitCode != 0) return null;
                    return json;
                }
                catch (IOException) { return null; }
                catch (System.ComponentModel.Win32Exception) { return null; }
                catch (InvalidOperationException) { return null; }
                finally
                {
                    if (started)
                    {
                        try { if (!process.HasExited) process.Kill(); }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }
        }

        internal static InstalledPlugin[] Parse(string json)
        {
            if (String.IsNullOrWhiteSpace(json)) return null;
            var data = CodexUsage.Parse(json);
            var rows = CodexUsage.GetValue(data, "installed") as object[];
            if (rows == null) return null;
            var list = new List<InstalledPlugin>();
            foreach (var row in rows)
            {
                var plugin = row as Dictionary<string, object>;
                string name = CodexUsage.GetString(plugin, "name");
                if (String.IsNullOrWhiteSpace(name) || Object.Equals(CodexUsage.GetValue(plugin, "installed"), false)) continue;
                list.Add(new InstalledPlugin {
                    Name = name, Source = CodexUsage.GetString(plugin, "marketplaceName") ?? "",
                    Version = CodexUsage.GetString(plugin, "version") ?? "—",
                    Enabled = Object.Equals(CodexUsage.GetValue(plugin, "enabled"), true)
                });
            }
            return list.OrderByDescending(p => p.Enabled).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
