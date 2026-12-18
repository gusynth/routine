using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RoutineDesktop.Models;

/// <summary>
/// Aceita timestamp salvo como ISO string (public/app.js) ou epoch numérico legado sem falhar.
/// </summary>
public sealed class FlexibleTimestampConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("O")
                : reader.GetDouble().ToString(CultureInfo.InvariantCulture),
            _ => null
        };
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteStringValue(value);
    }
}

public sealed class FlexibleLongConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt64(out var v)) return v;
            return (long)Math.Round(reader.GetDouble());
        }
        if (reader.TokenType == JsonTokenType.String &&
            long.TryParse(reader.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return 0;
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);
}

public sealed class FlexibleIntConverter : JsonConverter<int>
{
    public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt32(out var v)) return v;
            return (int)Math.Round(reader.GetDouble());
        }
        if (reader.TokenType == JsonTokenType.String &&
            int.TryParse(reader.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return 0;
    }

    public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);
}

public sealed class FlexibleEpochMsConverter : JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt64(out var v)) return v;
            return (long)Math.Round(reader.GetDouble());
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            var s = reader.GetString();
            if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
                return dto.ToUnixTimeMilliseconds();
            if (long.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return 0;
    }

    public override void Write(Utf8JsonWriter writer, long value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);
}

public sealed class FlexibleNullableEpochMsConverter : JsonConverter<long?>
{
    public override long? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt64(out var v)) return v;
            return (long)Math.Round(reader.GetDouble());
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            var s = reader.GetString();
            if (string.IsNullOrWhiteSpace(s)) return null;
            if (DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
                return dto.ToUnixTimeMilliseconds();
            if (long.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                return parsed;
        }
        return null;
    }

    public override void Write(Utf8JsonWriter writer, long? value, JsonSerializerOptions options)
    {
        if (value is null) writer.WriteNullValue();
        else writer.WriteNumberValue(value.Value);
    }
}

public sealed class StateEnvelope
{
    [JsonPropertyName("state")]
    public RoutineState? State { get; set; }

    [JsonPropertyName("revision")]
    public int Revision { get; set; }
}

public sealed class RoutineState
{
    [JsonPropertyName("profile")]
    public ProfileData Profile { get; set; } = new();

    [JsonPropertyName("currentCycle")]
    public string CurrentCycle { get; set; } = "";

    [JsonPropertyName("cycles")]
    public List<CycleData> Cycles { get; set; } = [];

    [JsonPropertyName("goals")]
    public List<GoalData> Goals { get; set; } = [];

    [JsonPropertyName("favorites")]
    public List<FavoriteMealData> Favorites { get; set; } = [];

    [JsonPropertyName("diary")]
    public Dictionary<string, DiaryEntry> Diary { get; set; } = [];

    [JsonPropertyName("hydration")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HydrationData? Hydration { get; set; }

    [JsonPropertyName("history")]
    public List<HistoryEntry> History { get; set; } = [];
}

public sealed class HydrationData
{
    [JsonPropertyName("goalMl")]
    public int GoalMl { get; set; } = 3000;

    [JsonPropertyName("presetMl")]
    public int PresetMl { get; set; } = 1000;

    [JsonPropertyName("presetName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PresetName { get; set; } = "garrafa 1L";

    [JsonPropertyName("days")]
    public Dictionary<string, HydrationDayData> Days { get; set; } = [];
}

public sealed class HydrationDayData
{
    [JsonPropertyName("totalMl")]
    public int TotalMl { get; set; }

    [JsonPropertyName("entries")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<HydrationEntryData>? Entries { get; set; }
}

public sealed class HydrationEntryData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("ml")]
    public int Ml { get; set; }

    [JsonPropertyName("at")]
    [JsonConverter(typeof(FlexibleLongConverter))]
    public long At { get; set; }
}

public sealed class ProfileData
{
    [JsonPropertyName("height")]
    public double Height { get; set; } = 175;

    [JsonPropertyName("weight")]
    public double Weight { get; set; } = 70;

    [JsonPropertyName("age")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Age { get; set; }

    [JsonPropertyName("setupComplete")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SetupComplete { get; set; }

    [JsonPropertyName("weightKnown")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? WeightKnown { get; set; }

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("weights")]
    public List<WeightEntry> Weights { get; set; } = [];
}

public sealed class WeightEntry
{
    [JsonPropertyName("date")]
    public string Date { get; set; } = "";

    [JsonPropertyName("weight")]
    public double Weight { get; set; }

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";
}

public sealed class CycleData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("goal")]
    public int Goal { get; set; } = 30;

    [JsonPropertyName("start")]
    public string Start { get; set; } = "";

    [JsonPropertyName("workouts")]
    public List<WorkoutData> Workouts { get; set; } = [];
}

public sealed class WorkoutData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("schedule")]
    public string Schedule { get; set; } = "";

    [JsonPropertyName("exercises")]
    public List<ExerciseData> Exercises { get; set; } = [];
}

public sealed class ExerciseData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("block")]
    public string Block { get; set; } = "Força";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "reps";

    [JsonPropertyName("target")]
    public string Target { get; set; } = "10";

    [JsonPropertyName("sets")]
    public int Sets { get; set; } = 3;

    [JsonPropertyName("autoSeconds")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AutoSeconds { get; set; }

    [JsonPropertyName("rest")]
    public int Rest { get; set; } = 60;
}

public sealed class GoalData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

public sealed class FavoriteMealData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("text")]
    public string Text { get; set; } = "";
}

public sealed class DiaryEntry
{
    [JsonPropertyName("meals")]
    public Dictionary<string, string> Meals { get; set; } = [];

    [JsonPropertyName("checks")]
    public Dictionary<string, bool> Checks { get; set; } = [];

    [JsonPropertyName("goalNames")]
    public Dictionary<string, string> GoalNames { get; set; } = [];

    [JsonPropertyName("status")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Status { get; set; }

    [JsonPropertyName("updatedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(FlexibleTimestampConverter))]
    public string? UpdatedAt { get; set; }
}

public sealed class HistoryEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("cycleId")]
    public string CycleId { get; set; } = "";

    [JsonPropertyName("cycleName")]
    public string CycleName { get; set; } = "";

    [JsonPropertyName("date")]
    public string Date { get; set; } = "";

    [JsonPropertyName("started")]
    [JsonConverter(typeof(FlexibleLongConverter))]
    public long Started { get; set; }

    [JsonPropertyName("duration")]
    [JsonConverter(typeof(FlexibleIntConverter))]
    public int Duration { get; set; }

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("workout")]
    public WorkoutData Workout { get; set; } = new();

    [JsonIgnore]
    public string WorkoutName => string.IsNullOrWhiteSpace(Workout?.Name) ? "Treino" : Workout.Name;

    [JsonPropertyName("results")]
    public List<SetResult> Results { get; set; } = [];
}

public sealed class SetResult
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("block")]
    public string Block { get; set; } = "Força";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "reps";

    [JsonPropertyName("target")]
    public string Target { get; set; } = "";

    [JsonPropertyName("sets")]
    public int Sets { get; set; } = 1;

    [JsonPropertyName("rest")]
    public int Rest { get; set; }

    [JsonPropertyName("series")]
    public int Series { get; set; } = 1;

    [JsonPropertyName("actual")]
    public int Actual { get; set; }

    [JsonPropertyName("estimated")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Estimated { get; set; }
}

public sealed class MobileInfoResponse
{
    [JsonPropertyName("active")]
    public bool Active { get; set; }

    [JsonPropertyName("port")]
    public int Port { get; set; }

    [JsonPropertyName("networks")]
    public List<NetworkEndpoint> Networks { get; set; } = [];
}

public sealed class NetworkEndpoint
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("ip")]
    public string Ip { get; set; } = "";

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
}

public sealed class InviteResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("token")]
    public string Token { get; set; } = "";

    [JsonPropertyName("pairCode")]
    public string PairCode { get; set; } = "";

    [JsonPropertyName("expiresAt")]
    [JsonConverter(typeof(FlexibleEpochMsConverter))]
    public long ExpiresAt { get; set; }
}

public sealed class DevicesResponse
{
    [JsonPropertyName("pending")]
    public List<PendingDevice> Pending { get; set; } = [];

    [JsonPropertyName("devices")]
    public List<AuthorizedDevice> Devices { get; set; } = [];
}

public sealed class PendingDevice
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    [JsonPropertyName("expiresAt")]
    [JsonConverter(typeof(FlexibleEpochMsConverter))]
    public long ExpiresAt { get; set; }
}

public sealed class AuthorizedDevice
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("createdAt")]
    [JsonConverter(typeof(FlexibleEpochMsConverter))]
    public long CreatedAt { get; set; }

    [JsonPropertyName("expiresAt")]
    [JsonConverter(typeof(FlexibleEpochMsConverter))]
    public long ExpiresAt { get; set; }

    [JsonPropertyName("lastSeen")]
    [JsonConverter(typeof(FlexibleNullableEpochMsConverter))]
    public long? LastSeen { get; set; }
}

public sealed class BackupsListResponse
{
    [JsonPropertyName("backups")]
    public List<BackupItem> Backups { get; set; } = [];
}

public sealed class BackupItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("revision")]
    public int? Revision { get; set; }

    [JsonPropertyName("type")]
    public string? Type { get; set; }

    [JsonPropertyName("invalid")]
    public bool Invalid { get; set; }

    [JsonPropertyName("summary")]
    public BackupSummary? Summary { get; set; }
}

public sealed class BackupSummary
{
    [JsonPropertyName("cycles")]
    public int Cycles { get; set; }

    [JsonPropertyName("workouts")]
    public int Workouts { get; set; }

    [JsonPropertyName("sessions")]
    public int History { get; set; }

    [JsonPropertyName("diaryDays")]
    public int DiaryDays { get; set; }
}

public sealed class BackupPreviewResponse
{
    [JsonPropertyName("token")]
    public string Token { get; set; } = "";

    [JsonPropertyName("revision")]
    public int Revision { get; set; }

    [JsonPropertyName("current")]
    public BackupSummary? Current { get; set; }

    [JsonPropertyName("backup")]
    public BackupSummary? Backup { get; set; }

    [JsonPropertyName("pendingDevices")]
    public int PendingDevices { get; set; }
}

public sealed class DesktopPreferences
{
    public int PrefsSchemaVersion { get; set; } = 2;
    public string ThemeId { get; set; } = "phosphor";
    public bool ReducedMotion { get; set; }
    public bool AmbientDither { get; set; } = true;
    public bool SidebarCollapsed { get; set; }
    public double BeepVolume { get; set; } = 0.7;
    public bool ShowPreviousInTraining { get; set; } = true;
    public string DefaultTrainingMode { get; set; } = "auto"; // manual | auto
    public int DefaultTransitionSeconds { get; set; } = 5;
    public string DefaultCircuitRest { get; set; } = "round"; // round | exercise
    public string CloseBehavior { get; set; } = "ask"; // ask | server-only | exit
    public int LastCelebratedStreakMilestone { get; set; }
}
