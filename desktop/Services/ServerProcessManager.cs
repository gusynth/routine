using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RoutineDesktop.Services;

/// <summary>
/// Inicia e gerencia o servidor local Node.js (server.js) sob um Win32 Job Object
/// (KILL_ON_JOB_CLOSE) com encerramento gracioso via /api/shutdown.
/// </summary>
public sealed class ServerProcessManager : IDisposable
{
    private readonly RoutinePaths _paths;
    private readonly HttpClient _probeClient = new() { Timeout = TimeSpan.FromMilliseconds(1500) };
    private Process? _nodeProcess;
    private IntPtr _jobHandle = IntPtr.Zero;
    private bool _ownsProcess;

    public int Port { get; private set; } = 3000;
    public string BaseUrl => $"http://127.0.0.1:{Port}";

    public ServerProcessManager(RoutinePaths paths)
    {
        _paths = paths;
    }

    public async Task<(bool Ok, string? Error)> EnsureStartedAsync(CancellationToken ct = default)
    {
        // 1. Verifica se já existe instância saudável do mesmo projeto na porta 3000
        if (await IsHealthyOwnServerAsync(Port, ct))
        {
            return (true, null);
        }

        // 2. Localiza node.exe e server.js
        var nodeExe = _paths.FindNodeExecutable();
        if (string.IsNullOrWhiteSpace(nodeExe))
            return (false, "runtime node.exe não encontrado. reinstale o routine ou instale node >= 22.");

        if (!File.Exists(_paths.ServerScriptPath))
            return (false, $"server.js não encontrado em {_paths.ServerScriptPath}");

        // 3. Inicia node.exe em Job Object
        var psi = new ProcessStartInfo
        {
            FileName = nodeExe,
            Arguments = $"\"{_paths.ServerScriptPath}\"",
            WorkingDirectory = _paths.ProjectRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["PORT"] = Port.ToString();
        psi.Environment["ROUTINE_DATA_DIR"] = _paths.DataDir;
        psi.Environment.Remove("ROUTINE_DB");

        _nodeProcess = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var logPath = Path.Combine(_paths.RuntimeDir, "server.log");
        var errPath = Path.Combine(_paths.RuntimeDir, "server-error.log");

        _nodeProcess.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null) AppendLog(logPath, e.Data);
        };
        _nodeProcess.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null) AppendLog(errPath, e.Data);
        };

        if (!_nodeProcess.Start())
            return (false, "falha ao iniciar o processo do servidor local.");

        _ownsProcess = true;
        _nodeProcess.BeginOutputReadLine();
        _nodeProcess.BeginErrorReadLine();
        AttachToJobObject(_nodeProcess);

        // 4. Aguarda /api/health responder (até 15s)
        var deadline = Environment.TickCount64 + 15000;
        while (Environment.TickCount64 < deadline && !ct.IsCancellationRequested)
        {
            if (_nodeProcess.HasExited)
                return (false, $"servidor local encerrou inesperadamente (código {_nodeProcess.ExitCode}). verifique .runtime/server-error.log.");

            if (await IsHealthyOwnServerAsync(Port, ct))
                return (true, null);

            await Task.Delay(80, ct);
        }

        return (false, "tempo esgotado aguardando o servidor local responder em http://127.0.0.1:3000.");
    }

    public async Task<bool> IsHealthyOwnServerAsync(int port, CancellationToken ct = default)
    {
        try
        {
            using var res = await _probeClient.GetAsync($"http://127.0.0.1:{port}/api/health", ct);
            if (!res.IsSuccessStatusCode) return false;
            var json = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("app", out var appEl) || appEl.GetString() != "routine")
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<(int Pending, List<string> Descriptions)> CheckShutdownPendingAsync()
    {
        try
        {
            var token = ReadControlToken();
            if (string.IsNullOrEmpty(token)) return (0, []);
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/shutdown-check");
            req.Headers.Add("X-Routine-Token", token);
            using var res = await _probeClient.SendAsync(req);
            if (!res.IsSuccessStatusCode) return (0, []);
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var pending = doc.RootElement.TryGetProperty("pending", out var p) ? p.GetInt32() : 0;
            var list = new List<string>();
            if (doc.RootElement.TryGetProperty("descriptions", out var d) && d.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in d.EnumerateArray())
                {
                    if (item.GetString() is { } s) list.Add(s);
                }
            }
            return (pending, list);
        }
        catch
        {
            return (0, []);
        }
    }

    public async Task ShutdownGracefullyAsync()
    {
        if (!_ownsProcess || _nodeProcess is null || _nodeProcess.HasExited) return;

        try
        {
            var token = ReadControlToken();
            if (!string.IsNullOrEmpty(token))
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/shutdown");
                req.Headers.Add("X-Routine-Token", token);
                await _probeClient.SendAsync(req);
            }
        }
        catch { }

        try
        {
            using var cts = new CancellationTokenSource(4000);
            await _nodeProcess.WaitForExitAsync(cts.Token);
        }
        catch
        {
            try { if (!_nodeProcess.HasExited) _nodeProcess.Kill(entireProcessTree: true); } catch { }
        }
    }

    private string? ReadControlToken()
    {
        try
        {
            if (!File.Exists(_paths.ServerControlPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(_paths.ServerControlPath));
            return doc.RootElement.TryGetProperty("token", out var t) ? t.GetString() : null;
        }
        catch { return null; }
    }

    private static void AppendLog(string path, string line)
    {
        try { File.AppendAllText(path, line + Environment.NewLine); } catch { }
    }

    private void AttachToJobObject(Process proc)
    {
        try
        {
            _jobHandle = CreateJobObject(IntPtr.Zero, null);
            if (_jobHandle == IntPtr.Zero) return;
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
                {
                    LimitFlags = 0x2000 // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                }
            };
            var length = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            var ptr = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                SetInformationJobObject(_jobHandle, 9, ptr, (uint)length);
                AssignProcessToJobObject(_jobHandle, proc.Handle);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _probeClient.Dispose();
        if (_nodeProcess is not null)
        {
            try { if (_ownsProcess && !_nodeProcess.HasExited) _nodeProcess.Kill(entireProcessTree: true); } catch { }
            _nodeProcess.Dispose();
        }
        if (_jobHandle != IntPtr.Zero)
        {
            CloseHandle(_jobHandle);
            _jobHandle = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpJobObjectInfo, uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);
}
