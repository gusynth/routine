using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace RoutineSetup;

public static class WindowsIntegration {
    const string RegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Routine";
    public static string DataDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Routine");
    public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Routine");
    public static string? InstalledDirectory { get { using var key=Registry.CurrentUser.OpenSubKey(RegistryPath); return key?.GetValue("InstallLocation") as string; } }
    public static string? InstalledVersion {
        get {
            var dir = InstalledDirectory;
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) {
                try { return InstallEngine.ReadManifest(dir).Version; } catch { }
            }
            using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
            var regVer = key?.GetValue("DisplayVersion") as string;
            return !string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir) && !string.IsNullOrWhiteSpace(regVer) ? regVer : null;
        }
    }
    public static bool HasDesktopShortcut(string root) {
        if (!File.Exists(DesktopLink)) return false;
        try {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            try {
                dynamic link = shell.CreateShortcut(DesktopLink);
                try { return string.Equals((string)link.TargetPath, Path.Combine(root, "Routine.exe"), StringComparison.OrdinalIgnoreCase); }
                finally { Marshal.FinalReleaseComObject(link); }
            } finally { Marshal.FinalReleaseComObject(shell); }
        } catch { return false; }
    }
    public static string ProjectId(string root) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(InstallEngine.Full(root).ToLowerInvariant()))).ToLowerInvariant();
    public static bool Running(string root) {
        try { using var mutex = Mutex.OpenExisting("Local\\RoutineLauncher-" + ProjectId(root)); return true; }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }
    public static void RequestClose(string root) {
        try { using var signal = EventWaitHandle.OpenExisting("Local\\RoutineStop-" + ProjectId(root)); signal.Set(); }
        catch (WaitHandleCannotBeOpenedException) { }
    }
    static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Routine.lnk");
    static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Routine.lnk");
    static void Shortcut(string path, string root) {
        // Refuse to overwrite another app's identically named shortcut.
        Type t = Type.GetTypeFromProgID("WScript.Shell")!; dynamic shell = Activator.CreateInstance(t)!;
        try {
            dynamic link = shell.CreateShortcut(path);
            try {
                if (File.Exists(path) && !string.Equals((string)link.TargetPath, Path.Combine(root,"Routine.exe"), StringComparison.OrdinalIgnoreCase) && !LegacyShortcut(link)) throw new SetupFailure("R-IN-012", "Já existe outro atalho chamado Routine. Renomeie-o ou desmarque o atalho da área de trabalho.");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                link.TargetPath = Path.Combine(root, "Routine.exe"); link.Arguments = ""; link.WorkingDirectory = root; link.IconLocation = Path.Combine(root, "assets", "routine.ico"); link.Description = "Seu ritmo. Sua evolução."; link.Save();
            } finally { Marshal.FinalReleaseComObject(link); }
        } finally { Marshal.FinalReleaseComObject(shell); }
    }
    static bool LegacyShortcut(dynamic link) {
        try {
            string directory=(string)link.WorkingDirectory;
            if (!string.Equals((string)link.TargetPath,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"wscript.exe"),StringComparison.OrdinalIgnoreCase)) return false;
            string script=((string)link.Arguments).Trim().Trim('"');
            if (!string.Equals(script,Path.Combine(directory,"Iniciar Routine.vbs"),StringComparison.OrdinalIgnoreCase)) return false;
            using var package=JsonDocument.Parse(File.ReadAllText(Path.Combine(directory,"package.json")));
            return package.RootElement.GetProperty("name").GetString()=="routine" && File.Exists(Path.Combine(directory,"assets","routine.ico"));
        } catch { return false; }
    }
    public sealed class IntegrationSnapshot {
        readonly Dictionary<string,(object value,RegistryValueKind kind)> values=new();
        readonly Dictionary<string,byte[]?> links=new();
        readonly bool existed;
        public IntegrationSnapshot() {
            using var key=Registry.CurrentUser.OpenSubKey(RegistryPath); existed=key!=null;
            if(key!=null) foreach(var name in key.GetValueNames()) values[name]=(key.GetValue(name)!,key.GetValueKind(name));
            foreach(var file in new[]{StartMenuLink,DesktopLink}) links[file]=File.Exists(file)?File.ReadAllBytes(file):null;
        }
        public void Restore() {
            Registry.CurrentUser.DeleteSubKeyTree(RegistryPath,false);
            if(existed) { using var key=Registry.CurrentUser.CreateSubKey(RegistryPath); foreach(var (name,v) in values)key.SetValue(name,v.value,v.kind); }
            foreach(var (file,bytes) in links) { if(bytes==null)File.Delete(file);else File.WriteAllBytes(file,bytes); }
        }
    }
    public static bool DataServerRunning() {
        try {
            using var control=JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDirectory,".runtime","server-control.json")));
            var project=control.RootElement.GetProperty("projectId").GetString();
            if(System.Text.RegularExpressions.Regex.IsMatch(project??"","^[a-f0-9]{64}$")) {
                try{using var controller=Mutex.OpenExisting("Local\\RoutineLauncher-"+project);return true;}catch(WaitHandleCannotBeOpenedException){}
            }
            using var client=new HttpClient{Timeout=TimeSpan.FromSeconds(1)};
            int port=control.RootElement.GetProperty("port").GetInt32();
            if(port!=3000)return false;
            using var health=JsonDocument.Parse(client.GetStringAsync("http://127.0.0.1:3000/api/health").GetAwaiter().GetResult());
            return health.RootElement.GetProperty("app").GetString()=="routine" && health.RootElement.GetProperty("pid").GetInt32()==control.RootElement.GetProperty("pid").GetInt32() && health.RootElement.GetProperty("projectId").GetString()==control.RootElement.GetProperty("projectId").GetString();
        } catch{return false;}
    }
    public static void RequestDataServerClose() {
        if(!DataServerRunning())return;
        using var control=JsonDocument.Parse(File.ReadAllText(Path.Combine(DataDirectory,".runtime","server-control.json")));
        var id=control.RootElement.GetProperty("projectId").GetString()!;
        if(!System.Text.RegularExpressions.Regex.IsMatch(id,"^[a-f0-9]{64}$"))return;
        try{using var signal=EventWaitHandle.OpenExisting("Local\\RoutineStop-"+id);signal.Set();}catch(WaitHandleCannotBeOpenedException){}
    }
    static void RemoveShortcut(string path, string root) {
        if (!File.Exists(path)) return;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        try { dynamic link = shell.CreateShortcut(path); try { if (string.Equals((string)link.TargetPath, Path.Combine(root,"Routine.exe"), StringComparison.OrdinalIgnoreCase)) File.Delete(path); } finally { Marshal.FinalReleaseComObject(link); } }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
    public static void Register(string root, bool desktop) {
        var manifest = InstallEngine.ReadManifest(root);
        Shortcut(StartMenuLink, root);
        if (desktop) Shortcut(DesktopLink, root);
        else RemoveShortcut(DesktopLink, root);
        using var key = Registry.CurrentUser.CreateSubKey(RegistryPath);
        key.SetValue("DisplayName", "Routine"); key.SetValue("DisplayVersion", manifest.Version); key.SetValue("Publisher", "Routine contributors");
        key.SetValue("InstallLocation", root); key.SetValue("DisplayIcon", Path.Combine(root,"assets","routine.ico"));
        key.SetValue("UninstallString", "\"" + Path.Combine(root,"Routine.exe") + "\" --uninstall");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord); key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        long bytes = Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);
        key.SetValue("EstimatedSize", (int)(bytes/1024), RegistryValueKind.DWord);
    }
    public static void Unregister(string root) {
        RemoveShortcut(StartMenuLink, root); RemoveShortcut(DesktopLink, root);
        using var key = Registry.CurrentUser.OpenSubKey(RegistryPath);
        if (string.Equals(key?.GetValue("InstallLocation") as string, root, StringComparison.OrdinalIgnoreCase)) Registry.CurrentUser.DeleteSubKeyTree(RegistryPath);
    }
    public static void ExportData(string destination) {
        if (InstallEngine.Inside(destination, DataDirectory)) throw new SetupFailure("R-UN-004", "Salve o backup fora da pasta de dados do Routine.");
        InstallEngine.NoLinks(DataDirectory);
        using var stream = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var dir in new[] { DataDirectory, Path.Combine(DataDirectory,"backups") }) {
            if (!Directory.Exists(dir)) continue; InstallEngine.NoLinks(dir);
            foreach (var file in Directory.EnumerateFiles(dir, "*.json")) {
                InstallEngine.NoLinks(file);
                if (dir == DataDirectory && Path.GetFileName(file) != "database.json") continue;
                zip.CreateEntryFromFile(file, Path.GetRelativePath(DataDirectory,file).Replace('\\','/'));
            }
        }
    }
}
