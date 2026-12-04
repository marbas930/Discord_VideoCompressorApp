using System;
using System.IO;
using System.Text.Json;

namespace VideoCompressorApp;

public class AppSettings
{
    private static readonly string FolderPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VideoCompressorApp"
    );
    private static readonly string FilePath = Path.Combine(FolderPath, "config.json");

    public string FFmpegDirectory { get; set; } = string.Empty;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                string json = File.ReadAllText(FilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                return settings ?? new AppSettings();
            }
        }
        catch
        {
            // 読み込み失敗時はデフォルトを返す
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            if (!Directory.Exists(FolderPath))
            {
                Directory.CreateDirectory(FolderPath);
            }
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(FilePath, json);
        }
        catch
        {
            // 保存失敗時の例外ハンドリング
        }
    }
}
