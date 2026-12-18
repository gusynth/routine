using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using RoutineDesktop.Models;

namespace RoutineDesktop.Services;

/// <summary>
/// Cliente HTTP tipado + SSE em tempo real + persistência de preferências/outbox local.
/// Mantém 100% de compatibilidade com os contratos de server.js e lib/state.js.
/// </summary>
public sealed class RoutineApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
    private static readonly JsonSerializerOptions JsonCompactOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    private readonly HttpClient _http;
    private readonly HttpClient _sseHttp;
    private readonly RoutinePaths _paths;
    private CancellationTokenSource? _sseCts;
    private volatile bool _ssePaused;

    public string BaseUrl { get; }
    public RoutineState State { get; private set; } = CreateDefaultState();
    public int Revision { get; private set; }
    public DesktopPreferences Preferences { get; private set; }
    public bool IsConnected { get; private set; }
    public bool HasLoadedState { get; private set; }
    public bool HasPendingOutbox { get; private set; }
    public string? LastSyncError { get; private set; }
    public string? LastMobileError { get; private set; }

    public event Action? StateChanged;
    public event Action? HydrationChanged;
    public event Action? DevicesChanged;
    public event Action? SyncStatusChanged;
    public event Action<RoutineState, int>? ConflictDetected;

    public RoutineApiClient(string baseUrl, RoutinePaths paths)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _paths = paths;
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = TimeSpan.FromSeconds(10) };
        _sseHttp = new HttpClient { BaseAddress = new Uri(BaseUrl), Timeout = Timeout.InfiniteTimeSpan };
        Preferences = LoadPreferences();
        HasPendingOutbox = File.Exists(_paths.OutboxPath);
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        await LoadStateAsync(ct);
        StartSseLoop();
    }

    public async Task<bool> LoadStateAsync(CancellationToken ct = default)
    {
        try
        {
            var env = await _http.GetFromJsonAsync<StateEnvelope>("/api/state", JsonOpts, ct);
            if (env is null) return false;
            Revision = env.Revision;
            if (env.State is null)
            {
                State = CreateDefaultState();
                HasLoadedState = true;
                await SaveStateAsync(State, ct);
            }
            else
            {
                State = NormalizeState(env.State);
                HasLoadedState = true;
            }
            IsConnected = true;
            LastSyncError = null;
            HydrationChanged?.Invoke();
            SyncStatusChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            IsConnected = false;
            LastSyncError = ex.Message;
            SyncStatusChanged?.Invoke();
            return false;
        }
    }

    public async Task<bool> SaveStateAsync(RoutineState next, CancellationToken ct = default)
    {
        if (!HasLoadedState)
        {
            LastSyncError = "aguardando carregamento inicial do banco antes de salvar";
            SyncStatusChanged?.Invoke();
            return false;
        }
        var normalized = NormalizeState(next);
        try
        {
            var payload = new StateEnvelope { State = normalized, Revision = Revision };
            using var res = await _http.PostAsJsonAsync("/api/state", payload, JsonOpts, ct);

            if (res.StatusCode == HttpStatusCode.Conflict)
            {
                var conflictEnv = await res.Content.ReadFromJsonAsync<StateEnvelope>(JsonOpts, ct);
                if (conflictEnv?.State is not null)
                {
                    ConflictDetected?.Invoke(NormalizeState(conflictEnv.State), conflictEnv.Revision);
                }
                return false;
            }

            if (!res.IsSuccessStatusCode)
            {
                SaveOutbox(normalized);
                LastSyncError = $"erro HTTP {(int)res.StatusCode}";
                SyncStatusChanged?.Invoke();
                return false;
            }

            var updated = await res.Content.ReadFromJsonAsync<StateEnvelope>(JsonOpts, ct);
            if (updated?.State is not null)
            {
                State = NormalizeState(updated.State);
                Revision = updated.Revision;
            }
            ClearOutbox();
            IsConnected = true;
            LastSyncError = null;
            HydrationChanged?.Invoke();
            SyncStatusChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            SaveOutbox(normalized);
            IsConnected = false;
            LastSyncError = ex.Message;
            SyncStatusChanged?.Invoke();
            return false;
        }
    }

    public Task<bool> AddHydrationAsync(string date, int ml, CancellationToken ct = default) =>
        PostHydrationAsync(new { action = "add", date, ml }, ct);

    public Task<bool> UndoHydrationAsync(string date, CancellationToken ct = default) =>
        PostHydrationAsync(new { action = "undo", date }, ct);

    public Task<bool> SaveHydrationConfigAsync(int goalMl, int presetMl, string presetName, CancellationToken ct = default) =>
        PostHydrationAsync(new { action = "config", goalMl, presetMl, presetName }, ct);

    private async Task<bool> PostHydrationAsync(object body, CancellationToken ct = default)
    {
        try
        {
            using var res = await _http.PostAsJsonAsync("/api/hydration", body, JsonOpts, ct);
            if (!res.IsSuccessStatusCode)
            {
                LastSyncError = $"erro HTTP {(int)res.StatusCode}";
                SyncStatusChanged?.Invoke();
                return false;
            }
            var updated = await res.Content.ReadFromJsonAsync<StateEnvelope>(JsonOpts, ct);
            if (updated?.State is not null)
            {
                State = NormalizeState(updated.State);
                Revision = updated.Revision;
                HasLoadedState = true;
            }
            IsConnected = true;
            LastSyncError = null;
            HydrationChanged?.Invoke();
            SyncStatusChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            IsConnected = false;
            LastSyncError = ex.Message;
            SyncStatusChanged?.Invoke();
            return false;
        }
    }

    public async Task<bool> RetryOutboxAsync()
    {
        if (!HasLoadedState)
        {
            await LoadStateAsync();
            if (!HasLoadedState) return false;
        }
        if (!File.Exists(_paths.OutboxPath)) return true;
        try
        {
            var pending = JsonSerializer.Deserialize<RoutineState>(File.ReadAllText(_paths.OutboxPath), JsonOpts);
            if (pending is null) { ClearOutbox(); return true; }
            return await SaveStateAsync(pending);
        }
        catch { return false; }
    }

    public async Task SendPresenceAsync(bool pending, string? description = null)
    {
        try
        {
            var body = new { id = "desktop-native", pending, description = description ?? "" };
            await _http.PostAsJsonAsync("/api/presence", body, JsonOpts);
        }
        catch { }
    }

    public async Task<MobileInfoResponse?> GetMobileInfoAsync()
    {
        try { return await _http.GetFromJsonAsync<MobileInfoResponse>("/api/mobile", JsonOpts); }
        catch { return null; }
    }

    public async Task<InviteResponse?> CreateInviteAsync()
    {
        try
        {
            LastMobileError = null;
            using var res = await _http.PostAsJsonAsync("/api/access/invites", new { }, JsonOpts);
            if (!res.IsSuccessStatusCode)
            {
                LastMobileError = $"erro HTTP {(int)res.StatusCode} ao gerar convite";
                return null;
            }
            return await res.Content.ReadFromJsonAsync<InviteResponse>(JsonOpts);
        }
        catch (Exception ex)
        {
            LastMobileError = ex.Message;
            return null;
        }
    }

    public async Task<byte[]?> GetQrImageAsync(string ip, string inviteId)
    {
        try
        {
            LastMobileError = null;
            var url = $"/api/mobile/qr?ip={Uri.EscapeDataString(ip)}&invite={Uri.EscapeDataString(inviteId)}";
            using var res = await _http.GetAsync(url);
            if (!res.IsSuccessStatusCode)
            {
                LastMobileError = $"erro HTTP {(int)res.StatusCode} ao gerar imagem do qr";
                return null;
            }
            return await res.Content.ReadAsByteArrayAsync();
        }
        catch (Exception ex)
        {
            LastMobileError = ex.Message;
            return null;
        }
    }

    public async Task<DevicesResponse?> GetDevicesAsync()
    {
        try { return await _http.GetFromJsonAsync<DevicesResponse>("/api/access/devices", JsonOpts); }
        catch { return null; }
    }

    public async Task<bool> DecideAccessRequestAsync(string id, bool approve)
    {
        try
        {
            using var res = await _http.PostAsJsonAsync($"/api/access/requests/{Uri.EscapeDataString(id)}/decision", new { approve }, JsonOpts);
            return res.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<bool> RevokeDeviceAsync(string id)
    {
        try
        {
            using var res = await _http.DeleteAsync($"/api/access/devices/{Uri.EscapeDataString(id)}");
            return res.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<List<BackupItem>> GetBackupsAsync()
    {
        try
        {
            var res = await _http.GetFromJsonAsync<BackupsListResponse>("/api/backups", JsonOpts);
            return res?.Backups ?? [];
        }
        catch { return []; }
    }

    public async Task<bool> CreateManualBackupAsync()
    {
        try
        {
            using var res = await _http.PostAsJsonAsync("/api/backups", new { }, JsonOpts);
            return res.IsSuccessStatusCode;
        }
        catch { return false; }
    }

    public async Task<byte[]?> ExportBackupAsync()
    {
        try { return await _http.GetByteArrayAsync("/api/backups/export"); }
        catch { return null; }
    }

    public async Task<BackupPreviewResponse?> PreviewBackupAsync(string? backupId = null, JsonElement? rawBackup = null)
    {
        try
        {
            object body = backupId is not null
                ? new { backupId, deviceId = "desktop-native" }
                : new { backup = rawBackup, deviceId = "desktop-native" };
            using var res = await _http.PostAsJsonAsync("/api/backups/preview", body, JsonOpts);
            if (!res.IsSuccessStatusCode) return null;
            return await res.Content.ReadFromJsonAsync<BackupPreviewResponse>(JsonOpts);
        }
        catch { return null; }
    }

    public async Task<bool> RestoreBackupAsync(string token, int revision)
    {
        try
        {
            using var res = await _http.PostAsJsonAsync("/api/backups/restore", new { token, revision }, JsonOpts);
            if (!res.IsSuccessStatusCode) return false;
            var env = await res.Content.ReadFromJsonAsync<StateEnvelope>(JsonOpts);
            if (env?.State is not null)
            {
                State = NormalizeState(env.State);
                Revision = env.Revision;
                StateChanged?.Invoke();
            }
            return true;
        }
        catch { return false; }
    }

    public void SavePreferences(DesktopPreferences prefs)
    {
        Preferences = prefs;
        try { File.WriteAllText(_paths.PreferencesPath, JsonSerializer.Serialize(prefs, JsonOpts), Encoding.UTF8); }
        catch { }
    }

    public static DesktopPreferences LoadPreferencesOnly(RoutinePaths paths)
    {
        try
        {
            if (File.Exists(paths.PreferencesPath))
            {
                var loaded = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(paths.PreferencesPath), JsonOpts) ?? new();
                if (loaded.PrefsSchemaVersion < 2 || string.Equals(loaded.ThemeId, "hackerman", StringComparison.OrdinalIgnoreCase))
                    loaded.ThemeId = "phosphor";
                return loaded;
            }
        }
        catch { }
        return new DesktopPreferences();
    }

    public void SetSsePaused(bool paused)
    {
        _ssePaused = paused;
        if (paused)
        {
            _sseCts?.Cancel();
        }
        else if (HasLoadedState)
        {
            StartSseLoop();
        }
    }

    public RoutineState CloneState() =>
        JsonSerializer.Deserialize<RoutineState>(JsonSerializer.Serialize(State, JsonCompactOpts), JsonCompactOpts) ?? CreateDefaultState();

    public CycleData GetCurrentCycle() =>
        State.Cycles.FirstOrDefault(c => c.Id == State.CurrentCycle) ?? State.Cycles.First();

    private void StartSseLoop()
    {
        _sseCts?.Cancel();
        if (_ssePaused) return;
        _sseCts = new CancellationTokenSource();
        var ct = _sseCts.Token;

        _ = Task.Run(async () =>
        {
            var delayMs = 800;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using var stream = await _sseHttp.GetStreamAsync("/api/events", ct);
                    using var reader = new StreamReader(stream);
                    delayMs = 800;
                    IsConnected = true;
                    SyncStatusChanged?.Invoke();

                    string currentEvent = "message";
                    while (!ct.IsCancellationRequested)
                    {
                        var line = await reader.ReadLineAsync(ct);
                        if (line is null) break;
                        if (line.StartsWith("event:", StringComparison.Ordinal))
                        {
                            currentEvent = line[6..].Trim();
                        }
                        else if (line.StartsWith("data:", StringComparison.Ordinal))
                        {
                            var data = line[5..].Trim();
                            if (currentEvent == "access")
                            {
                                DevicesChanged?.Invoke();
                            }
                            else if (int.TryParse(data, out var rev) && rev > Revision)
                            {
                                await LoadStateAsync(ct);
                            }
                            currentEvent = "message";
                        }
                    }
                }
                catch
                {
                    IsConnected = false;
                    SyncStatusChanged?.Invoke();
                    await Task.Delay(delayMs, ct).ContinueWith(_ => { });
                    delayMs = Math.Min(delayMs * 2, 10000);
                }
            }
        }, ct);
    }

    private DesktopPreferences LoadPreferences()
    {
        try
        {
            if (File.Exists(_paths.PreferencesPath))
            {
                var loaded = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(_paths.PreferencesPath), JsonOpts) ?? new();
                if (loaded.PrefsSchemaVersion < 2)
                {
                    loaded.ThemeId = "phosphor";
                    loaded.PrefsSchemaVersion = 2;
                    SavePreferences(loaded);
                }
                else if (string.Equals(loaded.ThemeId, "hackerman", StringComparison.OrdinalIgnoreCase))
                {
                    loaded.ThemeId = "phosphor";
                    SavePreferences(loaded);
                }
                return loaded;
            }
        }
        catch { }
        return new DesktopPreferences();
    }

    private void SaveOutbox(RoutineState state)
    {
        try
        {
            File.WriteAllText(_paths.OutboxPath, JsonSerializer.Serialize(state, JsonOpts), Encoding.UTF8);
            HasPendingOutbox = true;
        }
        catch { }
    }

    private void ClearOutbox()
    {
        try { if (File.Exists(_paths.OutboxPath)) File.Delete(_paths.OutboxPath); } catch { }
        HasPendingOutbox = false;
    }

    private static RoutineState NormalizeState(RoutineState s)
    {
        s.Profile ??= new ProfileData();
        s.Profile.Weights ??= [];
        s.Cycles ??= [];
        if (s.Cycles.Count == 0) s.Cycles.Add(CreateDefaultState().Cycles[0]);
        if (string.IsNullOrEmpty(s.CurrentCycle) || s.Cycles.All(c => c.Id != s.CurrentCycle))
            s.CurrentCycle = s.Cycles[0].Id;
        s.Goals ??= [];
        s.Favorites ??= [];
        s.Diary ??= [];
        s.Hydration ??= new HydrationData();
        if (s.Hydration.GoalMl < 250 || s.Hydration.GoalMl > 15000) s.Hydration.GoalMl = 3000;
        if (s.Hydration.PresetMl < 50 || s.Hydration.PresetMl > 5000) s.Hydration.PresetMl = 1000;
        if (string.IsNullOrWhiteSpace(s.Hydration.PresetName)) s.Hydration.PresetName = "garrafa 1L";
        s.Hydration.Days ??= [];
        s.History ??= [];
        return s;
    }

    public static RoutineState CreateDefaultState()
    {
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        return new RoutineState
        {
            Profile = new ProfileData { Height = 1.7, Weight = 70, Notes = "", Weights = [] },
            CurrentCycle = "cycle-1",
            Cycles =
            [
                new CycleData
                {
                    Id = "cycle-1",
                    Name = "Ciclo 1",
                    Goal = 30,
                    Start = today,
                    Workouts =
                    [
                        new WorkoutData
                        {
                            Id = "w-a",
                            Name = "Treino A — Empurrar e Core",
                            Schedule = "Segunda, Quarta, Sexta",
                            Exercises =
                            [
                                new ExerciseData { Id = "ex-1", Name = "Mobilidade de ombros", Block = "Aquecimento", Type = "time", Target = "45", Sets = 2, Rest = 20 },
                                new ExerciseData { Id = "ex-2", Name = "Flexão de braço", Block = "Força", Type = "reps", Target = "12", Sets = 4, Rest = 60 },
                                new ExerciseData { Id = "ex-3", Name = "Prancha isométrica", Block = "Finalizador", Type = "time", Target = "45", Sets = 3, Rest = 30 }
                            ]
                        },
                        new WorkoutData
                        {
                            Id = "w-b",
                            Name = "Treino B — Puxar e Pernas",
                            Schedule = "Terça, Quinta, Sábado",
                            Exercises =
                            [
                                new ExerciseData { Id = "ex-4", Name = "Agachamento livre", Block = "Força", Type = "reps", Target = "15", Sets = 4, Rest = 60 },
                                new ExerciseData { Id = "ex-5", Name = "Barra fixa / Australiana", Block = "Força", Type = "reps", Target = "8", Sets = 4, Rest = 75 }
                            ]
                        }
                    ]
                }
            ],
            Goals =
            [
                new GoalData { Id = "g-1", Name = "Beber 2L de água" },
                new GoalData { Id = "g-2", Name = "Dormir pelo menos 7h" }
            ],
            Favorites = [],
            Diary = [],
            History = []
        };
    }

    public void Dispose()
    {
        _sseCts?.Cancel();
        _sseCts?.Dispose();
        _http.Dispose();
        _sseHttp.Dispose();
    }
}
