using System.IO;
using System.Text.Json;

namespace CatCursor.Models;

public enum BehaviorMode
{
    FollowCursor,
    PlayfulZoomies,
    FreeRoam,
    SitAndWatch,
    AvoidCursor
}

public class AppSettings
{
    public string CompanionId { get; set; } = "black-cat";
    public BehaviorMode BehaviorMode { get; set; } = BehaviorMode.FollowCursor;
    public double Scale { get; set; } = 1.0;
    public double SpeedMultiplier { get; set; } = 1.0;
    public bool ShowCursorDot { get; set; } = true;
    public bool ShowPawPrints { get; set; } = true;
    public bool ClickReactions { get; set; } = true;
    public bool DragCarryBehavior { get; set; } = true;
    public bool EnableIdleRatChase { get; set; } = true;
    public bool EnableStickerOutline { get; set; } = true;
    public bool Enable3DEffect { get; set; } = true;
    public bool IsVoiceMuted { get; set; } = false;
    public double VoiceVolume { get; set; } = 0.65;
    public int CompanionCount { get; set; } = 1;
    public bool StartWithWindows { get; set; } = false;
    public bool AutoUpdateEnabled { get; set; } = true;
    public bool IsPaused { get; set; } = false;
    public bool ShowStudioOnStart { get; set; } = true;

    private static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CatCursor");

    private static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded != null)
                {
                    loaded.Scale = Math.Clamp(loaded.Scale, 0.45, 2.2);
                    loaded.SpeedMultiplier = Math.Clamp(loaded.SpeedMultiplier, 0.4, 2.2);
                    loaded.VoiceVolume = Math.Clamp(loaded.VoiceVolume, 0.0, 1.0);
                    loaded.CompanionCount = Math.Clamp(loaded.CompanionCount, 1, 3);
                    loaded.StartWithWindows = CatCursor.Utilities.StartupManager.IsEnabled();
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to default settings if file is unreadable.
        }

        return new AppSettings
        {
            StartWithWindows = CatCursor.Utilities.StartupManager.IsEnabled()
        };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            var json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore persistence errors gracefully.
        }
    }
}
