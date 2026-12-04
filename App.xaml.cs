using System;
using System.Windows;

namespace VideoCompressorApp;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 埋め込みFFmpegバイナリをローカルに展開する
        try
        {
            EmbeddedFFmpeg.EnsureExtracted();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"FFmpegの初期化中にエラーが発生しました。\n{ex.Message}\n\n" +
                "設定画面から手動でFFmpegのパスを指定してください。",
                "初期化エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
