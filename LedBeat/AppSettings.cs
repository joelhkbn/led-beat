using System.Text.Json;
using LedBeat.Ec;

namespace LedBeat;

public sealed class PresetData
{
    public int ModeIndex { get; set; }
    public int IdleIndex { get; set; }
    public int SensitivityX10 { get; set; } = 18;
    public int FadeMs { get; set; } = 250;
    public int MinIntervalMs { get; set; } = 120;
    public int MaxDuty { get; set; } = LedController.DutyMax;
    public int ManualPercent { get; set; } = 100;
}

public sealed class AppSettings
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LedBeat");
    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string SelectedDevice { get; set; } = "";
    public int ModeIndex { get; set; }
    public int IdleIndex { get; set; }
    public int SensitivityX10 { get; set; } = 18;
    public int FadeMs { get; set; } = 250;
    public int MinIntervalMs { get; set; } = 120;
    public int MaxDuty { get; set; } = LedController.DutyMax;
    public int ManualPercent { get; set; } = 100;
    public string LastPreset { get; set; } = "";
    public Dictionary<string, PresetData> Presets { get; set; } = new();
    public bool StartMinimized { get; set; } = true;
    public bool AutoStartOnLaunch { get; set; }
    public bool PauseOnLock { get; set; } = true;
    public int IdleOffMinutes { get; set; } = 5;
    public bool GlobalHotkeys { get; set; } = true;

    public PresetData ToPreset()
    {
        return new PresetData
        {
            ModeIndex = ModeIndex,
            IdleIndex = IdleIndex,
            SensitivityX10 = SensitivityX10,
            FadeMs = FadeMs,
            MinIntervalMs = MinIntervalMs,
            MaxDuty = MaxDuty,
            ManualPercent = ManualPercent
        };
    }

    public void ApplyPreset(PresetData p)
    {
        if (p == null) return;
        ModeIndex = p.ModeIndex;
        IdleIndex = p.IdleIndex;
        SensitivityX10 = p.SensitivityX10;
        FadeMs = p.FadeMs;
        MinIntervalMs = p.MinIntervalMs;
        MaxDuty = p.MaxDuty;
        ManualPercent = p.ManualPercent;
        Normalize();
    }

    public void Normalize()
    {
        ModeIndex = Math.Clamp(ModeIndex, 0, 2);
        IdleIndex = Math.Clamp(IdleIndex, 0, 1);
        SensitivityX10 = Math.Clamp(SensitivityX10, 12, 40);
        FadeMs = Math.Clamp(FadeMs, 60, 600);
        MinIntervalMs = Math.Clamp(MinIntervalMs, 80, 350);
        MaxDuty = Math.Clamp(MaxDuty, 60, LedController.DutyMax);
        ManualPercent = Math.Clamp(ManualPercent, 0, 100);
        IdleOffMinutes = Math.Clamp(IdleOffMinutes, 0, 120);
        SelectedDevice ??= "";
        LastPreset ??= "";
        if (Presets == null) Presets = new();
        foreach (var key in Presets.Keys.ToList())
        {
            if (string.IsNullOrWhiteSpace(key) || Presets[key] == null)
            {
                Presets.Remove(key);
                continue;
            }
            var p = Presets[key];
            p.ModeIndex = Math.Clamp(p.ModeIndex, 0, 2);
            p.IdleIndex = Math.Clamp(p.IdleIndex, 0, 1);
            p.SensitivityX10 = Math.Clamp(p.SensitivityX10, 12, 40);
            p.FadeMs = Math.Clamp(p.FadeMs, 60, 600);
            p.MinIntervalMs = Math.Clamp(p.MinIntervalMs, 80, 350);
            p.MaxDuty = Math.Clamp(p.MaxDuty, 60, LedController.DutyMax);
            p.ManualPercent = Math.Clamp(p.ManualPercent, 0, 100);
        }
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (s != null)
                {
                    s.Normalize();
                    return s;
                }
            }
        }
        catch
        {
            // corrupt or unreadable settings: fall back to defaults
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(SettingsDir);
            var json = JsonSerializer.Serialize(this, JsonOptions);
            var tmp = SettingsPath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SettingsPath, true);
        }
        catch
        {
            // ignore write failures (read-only profile etc.)
        }
    }
}
