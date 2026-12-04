using System;
using System.IO;
using System.Reflection;

namespace VideoCompressorApp;

/// <summary>
/// アプリケーションに埋め込まれた FFmpeg バイナリを
/// 実行時に一時ディレクトリへ展開し、そのパスを提供するクラス。
/// </summary>
public static class EmbeddedFFmpeg
{
    // 展開先: %LOCALAPPDATA%\VideoCompressorApp\ffmpeg\
    private static readonly string ExtractDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VideoCompressorApp",
        "ffmpeg"
    );

    public static string FFmpegPath { get; private set; } = string.Empty;
    public static string FFprobePath { get; private set; } = string.Empty;

    /// <summary>
    /// 埋め込みリソースから ffmpeg.exe / ffprobe.exe を展開します。
    /// 同バージョンがすでに存在する場合はスキップします。
    /// </summary>
    public static void EnsureExtracted()
    {
        FFmpegPath = Path.Combine(ExtractDir, "ffmpeg.exe");
        FFprobePath = Path.Combine(ExtractDir, "ffprobe.exe");

        if (File.Exists(FFmpegPath) && File.Exists(FFprobePath))
        {
            // すでに展開済みの場合はスキップ
            return;
        }

        if (!Directory.Exists(ExtractDir))
        {
            Directory.CreateDirectory(ExtractDir);
        }

        ExtractResource("VideoCompressorApp.ffmpeg.ffmpeg.exe", FFmpegPath);
        ExtractResource("VideoCompressorApp.ffmpeg.ffprobe.exe", FFprobePath);
    }

    /// <summary>
    /// 埋め込みリソースが利用可能かどうかを確認します（バイナリが埋め込まれているか）。
    /// </summary>
    public static bool IsEmbeddedAvailable()
    {
        var asm = Assembly.GetExecutingAssembly();
        var names = asm.GetManifestResourceNames();
        foreach (var name in names)
        {
            if (name.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void ExtractResource(string resourceName, string outputPath)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream(resourceName)
            ?? throw new FileNotFoundException(
                $"埋め込みリソース '{resourceName}' が見つかりません。\n" +
                "プロジェクトの ffmpeg フォルダに ffmpeg.exe と ffprobe.exe を配置し、" +
                "ビルドアクションを 'EmbeddedResource' に設定してください。");

        using var fileStream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
        stream.CopyTo(fileStream);
    }
}
