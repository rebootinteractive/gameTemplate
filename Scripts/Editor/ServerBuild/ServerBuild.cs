using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CorePublic.Editor.ServerBuild
{
    /// <summary>
    /// Starts a build of this project on the studio build server (Jenkins, through Reboot Hub) for the
    /// branch and commit checked out here, in force mode. It runs the reboot-hub command of the Claude Code
    /// plugin, which uses the hub key that `reboot-hub login` saved on this computer, so Unity never
    /// handles a key. The server builds what is pushed to GitHub, not local files.
    /// </summary>
    public static class ServerBuild
    {
        private const string MenuRoot = "Reboot/Build On Server/";

        private static Task<CommandResult> _running;
        private static string _runningLabel;

        public static bool IsRunning => _running != null;

        [MenuItem(MenuRoot + "All Platforms", false, 2000)]
        public static void BuildAll() => Start("all");

        [MenuItem(MenuRoot + "iOS", false, 2001)]
        public static void BuildIos() => Start("ios");

        [MenuItem(MenuRoot + "Android", false, 2002)]
        public static void BuildAndroid() => Start("android");

        [MenuItem(MenuRoot + "All Platforms", true)]
        [MenuItem(MenuRoot + "iOS", true)]
        [MenuItem(MenuRoot + "Android", true)]
        private static bool CanBuild() => !IsRunning;

        public static void Start(string platform)
        {
            if (IsRunning) return;

            string root = Directory.GetParent(Application.dataPath).FullName;

            if (!TryGetGitInfo(root, out var project, out var branch, out var commit, out var dirty, out string gitError))
            {
                EditorUtility.DisplayDialog("Build on server", gitError, "OK");
                return;
            }

            string hub = FindHubCommand();
            if (hub == null)
            {
                EditorUtility.DisplayDialog("Build on server",
                    "The reboot-hub command wasn't found. Install the reboot-hub Claude Code plugin and run " +
                    "`reboot-hub login` once (ask Claude: \"set up Reboot Hub\").", "OK");
                return;
            }

            string node = FindNode();
            if (node == null)
            {
                EditorUtility.DisplayDialog("Build on server",
                    "Node.js wasn't found (looked in PATH, nvm, Homebrew and the default install folders). " +
                    "The reboot-hub command needs Node 22.16 or newer.", "OK");
                return;
            }

            string message =
                $"Project: {project}\nBranch: {branch}\nCommit: {commit.Substring(0, 8)}\n" +
                $"Platform: {platform}\nForce: on (skips the version-increment check)\n\n" +
                "The server builds the pushed commit. Its status is posted in #builds.";
            if (dirty)
                message += "\n\nYou have uncommitted changes. They won't be in the build.";

            if (!EditorUtility.DisplayDialog("Build on server", message, "Build", "Cancel"))
                return;

            string input = "{" +
                           $"\"project\":{Json(project)}," +
                           $"\"branch\":{Json(branch)}," +
                           $"\"commit\":{Json(commit)}," +
                           $"\"platform\":{Json(platform)}," +
                           "\"force\":true}";

            string args = $"{Quote(hub)} call builds build {Quote(input)}";
            _runningLabel = $"{project} {branch} ({platform})";
            _running = Task.Run(() => Run(node, args, root, 120000));
            EditorApplication.update += Poll;
            Debug.Log($"[Build on server] Sending build request: {_runningLabel}, commit {commit}");
        }

        private static void Poll()
        {
            if (_running == null || !_running.IsCompleted) return;

            EditorApplication.update -= Poll;
            var result = _running.IsFaulted
                ? new CommandResult(-1, "", _running.Exception?.GetBaseException().Message)
                : _running.Result;
            _running = null;

            if (result.ExitCode == 0)
            {
                Debug.Log($"[Build on server] Started: {_runningLabel}\n{result.Output}");
                EditorUtility.DisplayDialog("Build on server",
                    $"Build started: {_runningLabel}.\nIts status is posted in #builds.\n\n{Trim(result.Output)}", "OK");
            }
            else
            {
                string error = string.IsNullOrWhiteSpace(result.Error) ? result.Output : result.Error;
                Debug.LogError($"[Build on server] Failed: {_runningLabel}\n{error}");
                EditorUtility.DisplayDialog("Build on server",
                    $"The build request failed.\n\n{Trim(error)}\n\nIf the key was refused, run `reboot-hub login` again.",
                    "OK");
            }
        }

        // ---------- git ----------

        private static bool TryGetGitInfo(string root, out string project, out string branch, out string commit,
            out bool dirty, out string error)
        {
            project = branch = commit = null;
            dirty = false;

            var url = Git(root, "remote get-url origin");
            if (url.ExitCode != 0)
            {
                error = "This project has no git remote named origin.\n\n" + Trim(url.Error);
                return false;
            }

            // https://github.com/org/Repo.git or git@github.com:org/Repo.git -> Repo
            string trimmed = url.Output.Trim().TrimEnd('/');
            if (trimmed.EndsWith(".git")) trimmed = trimmed.Substring(0, trimmed.Length - 4);
            project = trimmed.Split('/', ':').Last();

            branch = Git(root, "rev-parse --abbrev-ref HEAD").Output.Trim();
            if (string.IsNullOrEmpty(branch) || branch == "HEAD")
            {
                error = "No branch is checked out (detached HEAD). Check out a branch first.";
                return false;
            }

            commit = Git(root, "rev-parse HEAD").Output.Trim();
            if (commit.Length < 8)
            {
                error = "Couldn't read the current commit.";
                return false;
            }

            var upstream = Git(root, "rev-parse --abbrev-ref --symbolic-full-name @{u}");
            if (upstream.ExitCode != 0)
            {
                error = $"Branch '{branch}' isn't pushed to GitHub yet, so the server can't build it. Push it first.";
                return false;
            }

            var ahead = Git(root, "rev-list --count @{u}..HEAD").Output.Trim();
            if (ahead != "0")
            {
                error = $"Branch '{branch}' has {ahead} commit(s) that aren't pushed. " +
                        "The server can only build pushed commits. Push first.";
                return false;
            }

            dirty = !string.IsNullOrWhiteSpace(Git(root, "status --porcelain --untracked-files=no").Output);
            error = null;
            return true;
        }

        private static CommandResult Git(string root, string args) => Run("git", args, root, 15000);

        // ---------- finding the tools ----------

        /// <summary>The newest installed reboot-hub plugin's command (bin/reboot-hub, a Node script).</summary>
        private static string FindHubCommand()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string claudeDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            if (string.IsNullOrEmpty(claudeDir)) claudeDir = Path.Combine(home, ".claude");

            string cache = Path.Combine(claudeDir, "plugins", "cache", "reboot", "reboot-hub");
            if (Directory.Exists(cache))
            {
                var newest = Directory.GetDirectories(cache)
                    .Select(d => (dir: d, version: ParseVersion(Path.GetFileName(d))))
                    .Where(x => x.version != null && File.Exists(Path.Combine(x.dir, "bin", "reboot-hub")))
                    .OrderByDescending(x => x.version)
                    .FirstOrDefault();
                if (newest.dir != null) return Path.Combine(newest.dir, "bin", "reboot-hub");
            }

            string marketplace = Path.Combine(claudeDir, "plugins", "marketplaces", "reboot", "plugins", "reboot-hub",
                "bin", "reboot-hub");
            return File.Exists(marketplace) ? marketplace : null;
        }

        /// <summary>
        /// Node from PATH, else the usual install places. Unity started from the Dock doesn't get the
        /// shell's PATH, so nvm and Homebrew installs are searched directly.
        /// </summary>
        private static string FindNode()
        {
            bool windows = Application.platform == RuntimePlatform.WindowsEditor;
            string exe = windows ? "node.exe" : "node";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            var candidates = (Environment.GetEnvironmentVariable("PATH") ?? "")
                .Split(Path.PathSeparator)
                .Where(p => !string.IsNullOrEmpty(p))
                .Select(p => Path.Combine(p, exe))
                .ToList();

            string nvm = Path.Combine(home, ".nvm", "versions", "node");
            if (Directory.Exists(nvm))
            {
                candidates.AddRange(Directory.GetDirectories(nvm)
                    .Select(d => (dir: d, version: ParseVersion(Path.GetFileName(d).TrimStart('v'))))
                    .Where(x => x.version != null)
                    .OrderByDescending(x => x.version)
                    .Select(x => Path.Combine(x.dir, "bin", "node")));
            }

            if (windows)
            {
                candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "nodejs", "node.exe"));
                string nvmHome = Environment.GetEnvironmentVariable("NVM_SYMLINK");
                if (!string.IsNullOrEmpty(nvmHome)) candidates.Add(Path.Combine(nvmHome, "node.exe"));
            }
            else
            {
                candidates.Add("/opt/homebrew/bin/node");
                candidates.Add("/usr/local/bin/node");
                candidates.Add(Path.Combine(home, ".volta", "bin", "node"));
            }

            return candidates.FirstOrDefault(File.Exists);
        }

        private static Version ParseVersion(string text) => Version.TryParse(text, out var v) ? v : null;

        // ---------- processes ----------

        private readonly struct CommandResult
        {
            public readonly int ExitCode;
            public readonly string Output;
            public readonly string Error;

            public CommandResult(int exitCode, string output, string error)
            {
                ExitCode = exitCode;
                Output = output ?? "";
                Error = error ?? "";
            }
        }

        private static CommandResult Run(string file, string args, string workingDir, int timeoutMs)
        {
            var info = new ProcessStartInfo(file, args)
            {
                WorkingDirectory = workingDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            // The reboot-hub launcher is `#!/usr/bin/env node`; give it node's folder in PATH as well.
            string dir = Path.GetDirectoryName(file);
            if (!string.IsNullOrEmpty(dir))
                info.EnvironmentVariables["PATH"] = dir + Path.PathSeparator + info.EnvironmentVariables["PATH"];

            try
            {
                using var process = Process.Start(info);
                if (process == null) return new CommandResult(-1, "", $"Couldn't start {file}.");
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMs))
                {
                    try { process.Kill(); } catch { /* already exited */ }
                    return new CommandResult(-1, "", $"{Path.GetFileName(file)} timed out.");
                }

                return new CommandResult(process.ExitCode, output.Result, error.Result);
            }
            catch (Exception e)
            {
                return new CommandResult(-1, "", $"Couldn't run {file}: {e.Message}");
            }
        }

        // Paths and JSON hold no quotes but the JSON's own; escape those only (backslashes stay as they are).
        private static string Quote(string arg) => "\"" + arg.Replace("\"", "\\\"") + "\"";

        private static string Json(string value) =>
            "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        private static string Trim(string text)
        {
            text = (text ?? "").Trim();
            return text.Length > 600 ? text.Substring(0, 600) + "…" : text;
        }
    }
}
