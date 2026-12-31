using System;
using System.IO;
using System.Text.Json;

namespace BanasthaliEditor;

/// <summary>What the app remembers between runs. One small JSON file per Windows user.</summary>
public sealed class AppSettings
{
    public string BaseUrl { get; set; } = "";
    public string Token { get; set; } = "";
    public string LocalFolder { get; set; } = "";
    public bool UseLocal { get; set; }
    public int WindowWidth { get; set; } = 1280;
    public int WindowHeight { get; set; } = 880;
    public bool Maximised { get; set; }

    private static string Folder =>
        !string.IsNullOrEmpty(Bootstrap.DataFolder)
            ? Bootstrap.DataFolder
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BanasthaliEditor");

    private static string FilePath => Path.Combine(Folder, "settings.json");

    public bool IsPaired => !string.IsNullOrWhiteSpace(Token) &&
                            (UseLocal ? !string.IsNullOrWhiteSpace(LocalFolder)
                                      : !string.IsNullOrWhiteSpace(BaseUrl));

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var json = File.ReadAllText(FilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // A corrupt settings file must never stop the app opening.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // Nothing useful to do here; the session still works.
        }
    }
}
