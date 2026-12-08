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
    public bool ManualFontOverride { get; set; }
    public bool ManualLineStepOverride { get; set; }

    public bool EraseTypedPrefix { get; set; } = true;
    public bool SingleLineMode { get; set; } = true;
    public bool AutoCaretTrack { get; set; } = true;
    public bool LineWaitMode { get; set; } = true;
    public bool AutoAdvanceWhenTyped { get; set; }
    public bool RealisticTypos { get; set; } = true;
    public bool LoopEnabled { get; set; }
    public bool SingleKeyFHotkeys { get; set; } = true;
    public bool FocusLockAutoHide { get; set; } = true;
    public bool InstantLineReveal { get; set; }

    public string? LanguageOverride { get; set; } // "tr", "en", etc., or null (auto)
    public double? DockLeft { get; set; }
    public double? DockTop { get; set; }

    public static string AppDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GhostCodeOverlay");

    public static string DefaultPath => Path.Combine(AppDataDirectory, "settings.json");
    public static string LastScriptPath => Path.Combine(AppDataDirectory, "last_script.txt");

    public static void SaveLastScript(string code, string? customPath = null)
    {
        if (string.IsNullOrWhiteSpace(code)) return;
        string path = customPath ?? LastScriptPath;
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, code);
            File.Move(tempPath, path, overwrite: true);
        }
        catch { }
    }

    public static string? LoadLastScript(string? customPath = null)
    {
        string path = customPath ?? LastScriptPath;
        try
        {
            if (!File.Exists(path)) return null;
            var info = new FileInfo(path);
            if (info.Length == 0 || info.Length > 512 * 1024) return null;
            string text = File.ReadAllText(path);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch
        {
            return null;
        }
    }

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
            if (loaded.DockLeft.HasValue && (double.IsNaN(loaded.DockLeft.Value) || double.IsInfinity(loaded.DockLeft.Value)))
                loaded.DockLeft = null;
            if (loaded.DockTop.HasValue && (double.IsNaN(loaded.DockTop.Value) || double.IsInfinity(loaded.DockTop.Value)))
                loaded.DockTop = null;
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
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            // Never crash on read-only / restricted filesystem
        }
    }
}
