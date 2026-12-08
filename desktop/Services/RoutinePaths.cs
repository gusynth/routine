using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RoutineDesktop.Services;

public sealed class RoutinePaths
{
    public string ProjectRoot { get; }
    public string DataDir { get; }
    public string RuntimeDir { get; }
    public string ProjectId { get; }
    public string ServerScriptPath => Path.Combine(ProjectRoot, "server.js");
    public string ServerControlPath => Path.Combine(RuntimeDir, "server-control.json");
    public string PreferencesPath => Path.Combine(RuntimeDir, "desktop-prefs.json");
    public string OutboxPath => Path.Combine(RuntimeDir, "desktop-outbox.json");
    public string SessionBackupPath => Path.Combine(RuntimeDir, "desktop-session.json");
    public string DiagnosticsLogPath => Path.Combine(RuntimeDir, "desktop-diagnostics.jsonl");

    private RoutinePaths(string projectRoot, string dataDir)
    {
        ProjectRoot = Path.GetFullPath(projectRoot);
        DataDir = Path.GetFullPath(dataDir);
        RuntimeDir = Path.Combine(DataDir, ".runtime");
        Directory.CreateDirectory(RuntimeDir);

        var normalized = ProjectRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).ToLowerInvariant();
        ProjectId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
    }

    public static RoutinePaths Resolve()
    {
        var baseDir = AppContext.BaseDirectory;
        var root = FindProjectRoot(baseDir);

        var envData = Environment.GetEnvironmentVariable("ROUTINE_DATA_DIR");
        var dataDir = !string.IsNullOrWhiteSpace(envData)
            ? envData
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Routine");

        return new RoutinePaths(root, dataDir);
    }

    public string? FindNodeExecutable()
    {
        var bundled = Path.Combine(ProjectRoot, "runtime", "node", "node.exe");
        if (File.Exists(bundled)) return bundled;

        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(dir.Trim(), "node.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        return null;
    }

    private static string FindProjectRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        for (var i = 0; i < 6 && dir is not null; i++)
        {
            if (File.Exists(Path.Combine(dir.FullName, "server.js")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return startDir;
    }
}
