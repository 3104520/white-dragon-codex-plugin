using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace DragonQuota
{
    internal static class LocalInsights
    {
        private static string Folder()
        {
            string home = Environment.GetEnvironmentVariable("CODEX_HOME");
            if (String.IsNullOrWhiteSpace(home))
                home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            return Path.Combine(home, "plugins", "cache", "white-dragon-local", "white-dragon",
                typeof(LocalInsights).Assembly.GetName().Version.ToString(3), "insights");
        }

        private static Map Error(string code) { return new Map { { "error", code } }; }

        public static Task<Map> ReadAsync(object samples)
        {
            return RunAsync(samples == null ? "archive" : "score", samples);
        }

        public static Task<Map> QuestionsAsync()
        {
            return RunAsync("questions", null);
        }

        private static async Task<Map> RunAsync(string mode, object samples)
        {
            string directory = Folder();
            string node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs", "node.exe");
            if (!File.Exists(node)) node = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "nodejs", "node.exe");
            if (!File.Exists(node) || !File.Exists(Path.Combine(directory, "insights.mjs"))) return Error("runtime");
            var info = new ProcessStartInfo(node, "--no-warnings --no-addons insights.mjs " + mode) {
                WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            // The local reader needs no account environment, CLI configuration or API keys.
            info.EnvironmentVariables.Clear();
            foreach (string key in new[] { "SystemRoot", "WINDIR", "TEMP", "TMP" })
                info.EnvironmentVariables[key] = Environment.GetEnvironmentVariable(key) ?? "";
            if (mode == "archive")
                info.EnvironmentVariables["APPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            using (var proc = new Process { StartInfo = info })
            {
                bool started = false;
                try
                {
                    started = proc.Start();
                    if (!started) return Error("runtime");
                    proc.BeginErrorReadLine();
                    var output = proc.StandardOutput.ReadToEndAsync();
                    var timeout = Task.Delay(10000);
                    if (samples != null)
                    {
                        var data = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(samples));
                        var write = proc.StandardInput.BaseStream.WriteAsync(data, 0, data.Length);
                        if (await Task.WhenAny(write, timeout).ConfigureAwait(false) != write) return Error("timeout");
                        await write.ConfigureAwait(false);
                    }
                    proc.StandardInput.Close();
                    if (await Task.WhenAny(output, timeout).ConfigureAwait(false) != output) return Error("timeout");
                    var result = await output.ConfigureAwait(false);
                    if (!proc.WaitForExit(800) || proc.ExitCode != 0) return Error("runtime");
                    return CodexUsage.Parse(result) ?? Error("unavailable");
                }
                catch (IOException) { return Error("unavailable"); }
                catch (InvalidOperationException) { return Error("unavailable"); }
                catch (System.ComponentModel.Win32Exception) { return Error("runtime"); }
                finally
                {
                    if (started)
                    {
                        try { if (!proc.HasExited) proc.Kill(); }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }
        }
    }
}
