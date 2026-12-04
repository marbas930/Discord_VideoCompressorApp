using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace VideoCompressorApp;

public class VideoProcessor
{
    public static async Task<double> GetDurationAsync(string ffmpegDir, string inputPath)
    {
        string ffprobePath = ResolveExecutablePath(ffmpegDir, "ffprobe.exe");

        var startInfo = new ProcessStartInfo
        {
            FileName = ffprobePath,
            Arguments = $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{inputPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        string output = await process.StandardOutput.ReadToEndAsync();
        await Task.Run(() => process.WaitForExit());

        if (process.ExitCode == 0 && double.TryParse(output.Trim(), out double duration))
        {
            return duration;
        }

        string error = await process.StandardError.ReadToEndAsync();
        throw new Exception($"動画情報の取得に失敗しました。ffprobeのエラー: {error}");
    }

    public static async Task CompressVideoAsync(
        string ffmpegDir,
        string inputPath,
        string outputPath,
        bool removeAudio,
        bool maintainAspectRatio,
        double startTime,
        double endTime,
        bool isGif,
        Action<string, double> progressCallback)
    {
        progressCallback?.Invoke("動画解析中...", 0);
        double totalDuration = await GetDurationAsync(ffmpegDir, inputPath);
        if (totalDuration <= 0)
        {
            throw new Exception("動画の長さが0秒以下、または取得できませんでした。");
        }

        // カット範囲の検証と長さの決定
        double duration = endTime - startTime;
        if (duration <= 0 || startTime < 0 || endTime > totalDuration + 0.5) // 浮動小数点数誤差を考慮
        {
            throw new Exception("カット範囲の指定が不正です。");
        }

        string ffmpegPath = ResolveExecutablePath(ffmpegDir, "ffmpeg.exe");

        if (isGif)
        {
            // GIF書き出し処理 (2パス: カラーパレット抽出 -> 本エンコード)
            string palettePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}_palette.png");
            string gifFilter = maintainAspectRatio ? "fps=10,scale=320:-1:flags=lanczos" : "fps=12,scale=480:-1:flags=lanczos";
            string cutArgs = $"-ss {startTime:F3} -t {duration:F3}";

            try
            {
                // 1パス目 (カラーパレット抽出)
                string pass1Args = $"-y {cutArgs} -i \"{inputPath}\" -vf \"{gifFilter},palettegen\" \"{palettePath}\"";
                await RunFFmpegCommandAsync(ffmpegPath, pass1Args, duration, (p) =>
                {
                    progressCallback?.Invoke("1パス目: カラーパレット生成中...", p * 0.3);
                });

                // 2パス目 (GIFエンコード)
                string pass2Args = $"-y {cutArgs} -i \"{inputPath}\" -i \"{palettePath}\" -filter_complex \"[0:v]{gifFilter}[x];[x][1:v]paletteuse\" \"{outputPath}\"";
                await RunFFmpegCommandAsync(ffmpegPath, pass2Args, duration, (p) =>
                {
                    progressCallback?.Invoke("2パス目: GIFアニメーション生成中...", 30.0 + (p * 0.7));
                });
            }
            finally
            {
                if (File.Exists(palettePath))
                {
                    try { File.Delete(palettePath); } catch { }
                }
            }
            return;
        }

        // MP4 圧縮計算ロジック
        double targetSizeMB = 19.7; // 19.5MB〜20MBの安全マージン目標値
        double overheadRatio = maintainAspectRatio ? 0.010 : 0.015; // 縮小有無によるコンテナオーバーヘッド補正
        double payloadSizeKB = targetSizeMB * 1024 * (1.0 - overheadRatio);
        double totalBitrateKbps = (payloadSizeKB * 8) / duration;
        double audioBitrateKbps = removeAudio ? 0 : 128;
        double videoBitrateKbps = totalBitrateKbps - audioBitrateKbps;

        if (videoBitrateKbps < 50)
        {
            throw new Exception(
                $"カットされた長さ ({duration:F1}秒) が長すぎるため、目標サイズ（19.5MB〜20MB）に圧縮できません。\n" +
                $"計算された映像ビットレート ({videoBitrateKbps:F1} kbps) は許容限界 (50 kbps) を下回っています。"
            );
        }

        int videoBitrate = (int)Math.Round(videoBitrateKbps);

        // 2パス一時ログファイルのプレフィックス (テンポラリフォルダを使用)
        string passLogPrefix = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

        string scaleArg = maintainAspectRatio ? "-vf scale=-2:720" : "";

        // カット指定（入力ファイルシークにより高速化）
        string cutArgsMp4 = $"-ss {startTime:F3} -t {duration:F3}";

        // 1パス目 (分析)
        // 出力は NUL デバイスへ。コンテナエラー回避のため -f null NUL とする。
        string pass1ArgsMp4 = $"-y {cutArgsMp4} -i \"{inputPath}\" -c:v libx264 -b:v {videoBitrate}k -pass 1 -preset medium {scaleArg} -passlogfile \"{passLogPrefix}\" -an -f null NUL";
        
        await RunFFmpegCommandAsync(ffmpegPath, pass1ArgsMp4, duration, (p) =>
        {
            progressCallback?.Invoke("1パス目: 動画の分析中...", p * 0.3); // 全体の30%を割り当て
        });

        // 2パス目 (エンコード)
        string audioArg = removeAudio ? "-an" : "-c:a aac -b:a 128k";
        string pass2ArgsMp4 = $"-y {cutArgsMp4} -i \"{inputPath}\" -c:v libx264 -b:v {videoBitrate}k -pass 2 -preset medium {scaleArg} {audioArg} -passlogfile \"{passLogPrefix}\" \"{outputPath}\"";

        await RunFFmpegCommandAsync(ffmpegPath, pass2ArgsMp4, duration, (p) =>
        {
            progressCallback?.Invoke("2パス目: 本エンコード中...", 30.0 + (p * 0.7)); // 残り70%を割り当て
        });

        // 一時ファイルのクリーンアップ
        try
        {
            string logFile = passLogPrefix + "-0.log";
            string mbtreeLogFile = passLogPrefix + "-0.log.mbtree";
            if (File.Exists(logFile)) File.Delete(logFile);
            if (File.Exists(mbtreeLogFile)) File.Delete(mbtreeLogFile);
        }
        catch { /* 削除失敗は無視 */ }
    }

    private static async Task RunFFmpegCommandAsync(string ffmpegPath, string arguments, double durationSeconds, Action<double> progressCallback)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        using var process = new Process { StartInfo = startInfo };
        
        process.ErrorDataReceived += (sender, e) =>
        {
            if (string.IsNullOrEmpty(e.Data)) return;

            // FFmpegの出力から time=00:00:00.00 形式を抽出
            var match = Regex.Match(e.Data, @"time=(\d+):(\d+):(\d+)\.(\d+)");
            if (match.Success)
            {
                double hours = double.Parse(match.Groups[1].Value);
                double minutes = double.Parse(match.Groups[2].Value);
                double seconds = double.Parse(match.Groups[3].Value);
                double centiseconds = double.Parse(match.Groups[4].Value);

                double currentSeconds = (hours * 3600) + (minutes * 60) + seconds + (centiseconds / 100.0);
                
                if (durationSeconds > 0)
                {
                    double percent = (currentSeconds / durationSeconds) * 100.0;
                    progressCallback?.Invoke(Math.Min(percent, 100.0));
                }
            }
        };

        process.Start();
        process.BeginErrorReadLine();
        
        await Task.Run(() => process.WaitForExit());

        if (process.ExitCode != 0)
        {
            throw new Exception($"FFmpegの実行中にエラーが発生しました。(ExitCode: {process.ExitCode})");
        }
    }

    public static string ResolveExecutablePath(string ffmpegDir, string exeName)
    {
        // 1. 埋め込みFFmpeg（アプリ起動時に展開済み）を最優先で使用
        string embeddedPath = exeName == "ffmpeg.exe" ? EmbeddedFFmpeg.FFmpegPath : EmbeddedFFmpeg.FFprobePath;
        if (!string.IsNullOrEmpty(embeddedPath) && File.Exists(embeddedPath))
        {
            return embeddedPath;
        }

        // 2. ユーザー指定のディレクトリから探索
        if (!string.IsNullOrWhiteSpace(ffmpegDir))
        {
            string path = Path.Combine(ffmpegDir, exeName);
            if (File.Exists(path)) return path;
        }

        // 3. 環境変数 PATH から探索
        var paths = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator);
        if (paths != null)
        {
            foreach (var p in paths)
            {
                try
                {
                    string path = Path.Combine(p.Trim(), exeName);
                    if (File.Exists(path)) return path;
                }
                catch { }
            }
        }

        throw new FileNotFoundException(
            $"{exeName} が見つかりませんでした。\n" +
            "オプション（歯車マーク）からFFmpegのインストールディレクトリを指定するか、システム環境変数PATHに追加してください。"
        );
    }
}
