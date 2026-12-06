using System.IO;
using System.Text.Json;

namespace GhostCodeOverlay.Services;

/// <summary>
/// Persists user preferences (speed, opacity, font, line step, language, F-key mode, dock position)
/// cleanly to %LocalAppData%\GhostCodeOverlay\settings.json using built-in System.Text.Json.
/// </summary>
public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public double SpeedMultiplier { get; set; } = 0.85;
    public double CodeOpacity { get; set; } = 0.92;
    public double BackdropOpacity { get; set; } = 0.66;
    public double FontSize { get; set; } = 14.5;
    public double LineStepPx { get; set; } = 20.0;
    public int ThemeId { get; set; } = (int)GhostTheme.CyberCyan;
    public bool ManualFontOverride { get; set; } = false;
    public bool ManualLineStepOverride { get; set; } = false;

    public bool EraseTypedPrefix { get; set; } = true;
    public bool SingleLineMode { get; set; } = true;
    public bool AutoCaretTrack { get; set; } = true;
    public bool LineWaitMode { get; set; } = true;
    public bool AutoAdvanceWhenTyped { get; set; } = false;
    public bool RealisticTypos { get; set; } = true;
    public bool LoopEnabled { get; set; } = false;
    public bool SingleKeyFHotkeys { get; set; } = true;

    public string? LanguageOverride { get; set; } // "tr", "en", or null (auto)
    public double? DockLeft { get; set; }
    public double? DockTop { get; set; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GhostCodeOverlay",
        "settings.json");

    public static AppSettings Load(string? customPath = null)
    {
        string path = customPath ?? DefaultPath;
        try
        {
            if (!File.Exists(path))
                return new AppSettings();

            string json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json);
            if (loaded == null) return new AppSettings();

            loaded.SpeedMultiplier = Math.Clamp(loaded.SpeedMultiplier, 0.20, 3.0);
            loaded.CodeOpacity = Math.Clamp(loaded.CodeOpacity, 0.20, 1.0);
            loaded.BackdropOpacity = Math.Clamp(loaded.BackdropOpacity, 0.0, 0.92);
            loaded.FontSize = Math.Clamp(loaded.FontSize, 10.0, 28.0);
            loaded.LineStepPx = Math.Clamp(loaded.LineStepPx, 12.0, 42.0);
            loaded.ThemeId = Math.Clamp(loaded.ThemeId, 0, 3);
            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(string? customPath = null)
    {
        string path = customPath ?? DefaultPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string json = JsonSerializer.Serialize(this, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch
        {
            // Never crash on read-only / restricted filesystem
        }
    }
}
