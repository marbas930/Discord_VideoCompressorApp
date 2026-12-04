using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace VideoCompressorApp;

public partial class MainWindow : Window
{
    private AppSettings _settings = null!;
    private string? _selectedFilePath;
    private double _videoDurationSeconds;
    
    private DispatcherTimer _playbackTimer;
    private bool _isPlaying = false;
    private bool _isSeeking = false;

    public MainWindow()
    {
        InitializeComponent();
        
        // 再生ヘッド同期用タイマー初期化
        _playbackTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _playbackTimer.Tick += PlaybackTimer_Tick;

        LoadSettings();
    }

    private void LoadSettings()
    {
        _settings = AppSettings.Load();
        TxtFFmpegDir.Text = _settings.FFmpegDirectory;

        // 埋め込みFFmpegが展開済みの場合は警告不要（起動時に App.xaml.cs で展開済み）
        // 念のため起動チェックを非同期で実行
        Task.Run(() =>
        {
            try
            {
                VideoProcessor.ResolveExecutablePath(_settings.FFmpegDirectory, "ffmpeg.exe");
                VideoProcessor.ResolveExecutablePath(_settings.FFmpegDirectory, "ffprobe.exe");
            }
            catch
            {
                // 埋め込みFFmpegが正常に展開されていない場合のみ警告
                if (!EmbeddedFFmpeg.IsEmbeddedAvailable())
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        MessageBox.Show(
                            "FFmpeg または FFprobe が検出できませんでした。\n" +
                            "設定画面（歯車アイコン）からインストール先ディレクトリを指定してください。\n" +
                            "もしくは、システム環境変数PATHに追加してください。",
                            "FFmpeg検出エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
                        SettingsModal.Visibility = Visibility.Visible;
                    }));
                }
            }
        });

    }

    #region ドラッグ＆ドロップ イベントハンドラ

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
            DropZoneBorder.Stroke = (Brush)FindResource("AccentHoverBrush");
            DropZoneBorder.Fill = new SolidColorBrush(Color.FromRgb(0x28, 0x28, 0x28));
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void DropZone_DragLeave(object sender, DragEventArgs e)
    {
        DropZoneBorder.Stroke = (Brush)FindResource("CardBorderBrush");
        DropZoneBorder.Fill = (Brush)FindResource("CardBackgroundBrush");
    }

    private async void DropZone_Drop(object sender, DragEventArgs e)
    {
        DropZoneBorder.Stroke = (Brush)FindResource("CardBorderBrush");
        DropZoneBorder.Fill = (Brush)FindResource("CardBackgroundBrush");

        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files != null && files.Length > 0)
            {
                await ProcessFileSelectionAsync(files[0]);
            }
        }
    }

    #endregion

    #region ファイル選択とクリア

    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new OpenFileDialog
        {
            Filter = "動画ファイル (*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.flv;*.webm)|*.mp4;*.mkv;*.avi;*.mov;*.wmv;*.flv;*.webm|すべてのファイル (*.*)|*.*",
            Title = "圧縮する動画ファイルの選択"
        };

        if (openFileDialog.ShowDialog() == true)
        {
            _ = ProcessFileSelectionAsync(openFileDialog.FileName);
        }
    }

    private async Task ProcessFileSelectionAsync(string filePath)
    {
        try
        {
            string ext = Path.GetExtension(filePath).ToLower();
            if (ext != ".mp4" && ext != ".mkv" && ext != ".avi" && ext != ".mov" && ext != ".wmv" && ext != ".flv" && ext != ".webm")
            {
                MessageBox.Show("未対応のファイル形式です。動画ファイルを指定してください。", "ファイル形式エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SetUiEnabled(false);
            TxtStatus.Text = "動画情報を取得中...";
            PrgProgress.Value = 0;
            ProgressContainer.Visibility = Visibility.Visible;

            // 動画の長さ（秒）の取得
            _videoDurationSeconds = await VideoProcessor.GetDurationAsync(_settings.FFmpegDirectory, filePath);
            _selectedFilePath = filePath;

            // ファイル情報表示
            var fileInfo = new FileInfo(filePath);
            double sizeMB = fileInfo.Length / (1024.0 * 1024.0);
            TimeSpan time = TimeSpan.FromSeconds(_videoDurationSeconds);

            TxtFileName.Text = Path.GetFileName(filePath);
            TxtFileInfo.Text = $"サイズ: {sizeMB:F1} MB | 長さ: {time:mm\\:ss}";

            FileInfoContainer.Visibility = Visibility.Visible;
            BtnCompress.IsEnabled = true;

            // MediaElementにソースを設定
            VideoPreview.Source = new Uri(filePath);
            VideoPreview.Play();
            VideoPreview.Pause(); // 一旦読み込んで停止させる
        }
        catch (Exception ex)
        {
            MessageBox.Show($"ファイルの読み込みに失敗しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            ClearFileSelection();
        }
        finally
        {
            SetUiEnabled(true);
            ProgressContainer.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearFileButton_Click(object sender, RoutedEventArgs e)
    {
        ClearFileSelection();
    }

    private void ClearFileSelection()
    {
        _playbackTimer.Stop();
        VideoPreview.Close();
        _selectedFilePath = null;
        _videoDurationSeconds = 0;
        _isPlaying = false;
        
        FileInfoContainer.Visibility = Visibility.Collapsed;
        BtnCompress.IsEnabled = false;
        ProgressContainer.Visibility = Visibility.Collapsed;
        PrgProgress.Value = 0;
        
        PreviewPlaceholder.Visibility = Visibility.Visible;
        BtnPlay.IsEnabled = false;
        BtnPlay.Content = "\uE768"; // 再生アイコン
        BtnMute.IsEnabled = false;
        TxtPlaybackTime.Text = "00:00 / 00:00";

        // スライダーリセット
        TimelineSlider.Minimum = 0;
        TimelineSlider.Maximum = 100;
        TimelineSlider.SelectionStart = 0;
        TimelineSlider.SelectionEnd = 100;
        TimelineSlider.Value = 0;
        UpdateCutTimeLabels();
    }

    private void SetUiEnabled(bool enabled)
    {
        bool isGif = CmbOutputFormat?.SelectedIndex == 1;
        BtnCompress.IsEnabled = enabled && _selectedFilePath != null;
        ChkRemoveAudio.IsEnabled = enabled && !isGif;
        ChkScaleDown.IsEnabled = enabled;
        BtnPlay.IsEnabled = enabled && _selectedFilePath != null;
        BtnMute.IsEnabled = enabled && _selectedFilePath != null;
    }

    #endregion

    #region 動画プレビューとタイムラインの連携

    private void VideoPreview_MediaOpened(object sender, RoutedEventArgs e)
    {
        if (VideoPreview.NaturalDuration.HasTimeSpan)
        {
            double duration = VideoPreview.NaturalDuration.TimeSpan.TotalSeconds;
            _videoDurationSeconds = duration;

            // スライダーの範囲設定
            TimelineSlider.Minimum = 0;
            TimelineSlider.Maximum = duration;
            TimelineSlider.SelectionStart = 0;
            TimelineSlider.SelectionEnd = duration;
            TimelineSlider.Value = 0;

            PreviewPlaceholder.Visibility = Visibility.Collapsed;
            BtnPlay.IsEnabled = true;
            BtnMute.IsEnabled = true;

            UpdateCutTimeLabels();
            UpdatePlaybackTimeLabel();
        }
    }

    private void VideoPreview_MediaEnded(object sender, RoutedEventArgs e)
    {
        // 再生が終了したら開始位置に戻す
        VideoPreview.Position = TimeSpan.FromSeconds(TimelineSlider.SelectionStart);
        TimelineSlider.Value = TimelineSlider.SelectionStart;
        PauseVideo();
    }

    private void PlaybackTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isSeeking && _isPlaying)
        {
            double currentPos = VideoPreview.Position.TotalSeconds;
            
            // カット終了位置に到達したら開始位置に戻して一時停止
            if (currentPos >= TimelineSlider.SelectionEnd)
            {
                VideoPreview.Position = TimeSpan.FromSeconds(TimelineSlider.SelectionStart);
                TimelineSlider.Value = TimelineSlider.SelectionStart;
                PauseVideo();
            }
            else
            {
                TimelineSlider.Value = currentPos;
            }
            UpdatePlaybackTimeLabel();
        }
    }

    private void TimelineSlider_PlayheadSeeked(object? sender, double seekValue)
    {
        if (_selectedFilePath == null) return;

        // シーク中
        VideoPreview.Position = TimeSpan.FromSeconds(seekValue);
        UpdatePlaybackTimeLabel();
        UpdateCutTimeLabels();
    }

    private void TimelineSlider_PlayheadDragStarted(object? sender, EventArgs e)
    {
        _isSeeking = true;
        PauseVideo();
    }

    private void TimelineSlider_PlayheadDragCompleted(object? sender, EventArgs e)
    {
        _isSeeking = false;
    }

    private void BtnPlay_Click(object sender, RoutedEventArgs e)
    {
        if (_isPlaying)
        {
            PauseVideo();
        }
        else
        {
            PlayVideo();
        }
    }

    private void PlayVideo()
    {
        VideoPreview.Play();
        _isPlaying = true;
        BtnPlay.Content = "\uE769"; // 一時停止アイコン (Pause)
        _playbackTimer.Start();
    }

    private void PauseVideo()
    {
        VideoPreview.Pause();
        _isPlaying = false;
        BtnPlay.Content = "\uE768"; // 再生アイコン (Play)
        _playbackTimer.Stop();
    }

    private void BtnMute_Click(object sender, RoutedEventArgs e)
    {
        VideoPreview.IsMuted = !VideoPreview.IsMuted;
        if (VideoPreview.IsMuted)
        {
            BtnMute.Content = "\uE74F"; // ミュートアイコン (Volume 0)
        }
        else
        {
            BtnMute.Content = "\uE767"; // 通常音量アイコン (Volume 3)
        }
    }

    private void UpdatePlaybackTimeLabel()
    {
        TimeSpan current = TimeSpan.FromSeconds(TimelineSlider.Value);
        TimeSpan total = TimeSpan.FromSeconds(_videoDurationSeconds);
        TxtPlaybackTime.Text = $"{current:mm\\:ss} / {total:mm\\:ss}";
    }

    private void UpdateCutTimeLabels()
    {
        double start = TimelineSlider.SelectionStart;
        double end = TimelineSlider.SelectionEnd;
        double duration = Math.Max(0, end - start);

        TxtCutStart.Text = FormatTime(start);
        TxtCutEnd.Text = FormatTime(end);
        TxtCutDuration.Text = $"{duration:F1}秒";
    }

    private string FormatTime(double seconds)
    {
        TimeSpan span = TimeSpan.FromSeconds(seconds);
        return $"{span:mm\\:ss}.{span.Milliseconds / 100}";
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        // オプション変更時の処理（必要に応じてサイズ再計算警告などを入れる）
    }

    private void CmbOutputFormat_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ChkRemoveAudio == null || TxtGifAudioNotice == null) return;

        bool isGif = CmbOutputFormat.SelectedIndex == 1;
        if (isGif)
        {
            ChkRemoveAudio.IsChecked = true;
            ChkRemoveAudio.IsEnabled = false;
            TxtGifAudioNotice.Visibility = Visibility.Visible;
        }
        else
        {
            ChkRemoveAudio.IsEnabled = _selectedFilePath != null;
            TxtGifAudioNotice.Visibility = Visibility.Collapsed;
        }
    }

    #endregion

    #region 設定モーダルの操作

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        TxtFFmpegDir.Text = _settings.FFmpegDirectory;
        SettingsModal.Visibility = Visibility.Visible;
    }

    private void CloseSettings_Click(object sender, RoutedEventArgs e)
    {
        SettingsModal.Visibility = Visibility.Collapsed;
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        string dirPath = TxtFFmpegDir.Text.Trim();
        
        if (!string.IsNullOrEmpty(dirPath) && !Directory.Exists(dirPath))
        {
            MessageBox.Show("指定されたディレクトリが存在しません。確認してください。", "設定エラー", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _settings.FFmpegDirectory = dirPath;
        _settings.Save();
        SettingsModal.Visibility = Visibility.Collapsed;
        
        MessageBox.Show("設定を保存しました。", "設定保存完了", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BrowseFFmpegDir_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "FFmpegが配置されているフォルダの選択",
            InitialDirectory = string.IsNullOrEmpty(TxtFFmpegDir.Text) ? null : TxtFFmpegDir.Text
        };

        if (dialog.ShowDialog() == true)
        {
            TxtFFmpegDir.Text = dialog.FolderName;
        }
    }

    #endregion

    #region 圧縮の実行

    private async void CompressButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_selectedFilePath)) return;

        bool isGif = CmbOutputFormat.SelectedIndex == 1;
        string defaultFileName = Path.GetFileNameWithoutExtension(_selectedFilePath) + (isGif ? "_animated.gif" : "_compressed.mp4");
        string filter = isGif ? "GIF Animation (*.gif)|*.gif" : "MP4 Video (*.mp4)|*.mp4";
        string title = isGif ? "保存するGIFアニメーションの指定" : "圧縮された動画の保存先を指定";

        // 出力ファイルの選択
        var saveFileDialog = new SaveFileDialog
        {
            Filter = filter,
            FileName = defaultFileName,
            InitialDirectory = Path.GetDirectoryName(_selectedFilePath),
            Title = title
        };

        if (saveFileDialog.ShowDialog() != true) return;

        string outputPath = saveFileDialog.FileName;

        try
        {
            PauseVideo(); // 圧縮中はプレビュー再生を停止
            SetUiEnabled(false);
            ProgressContainer.Visibility = Visibility.Visible;
            
            bool removeAudio = ChkRemoveAudio.IsChecked == true;
            bool maintainAspectRatio = ChkScaleDown.IsChecked == true;

            double startTime = TimelineSlider.SelectionStart;
            double endTime = TimelineSlider.SelectionEnd;

            // 処理実行 (カット範囲とGIFフラグを引数として渡す)
            await VideoProcessor.CompressVideoAsync(
                _settings.FFmpegDirectory,
                _selectedFilePath,
                outputPath,
                removeAudio,
                maintainAspectRatio,
                startTime,
                endTime,
                isGif,
                (status, progress) =>
                {
                    Dispatcher.Invoke(() =>
                    {
                        TxtStatus.Text = status;
                        TxtPercent.Text = $"{progress:F0}%";
                        PrgProgress.Value = progress;
                    });
                }
            );

            TxtStatus.Text = isGif ? "GIF出力完了！" : "圧縮完了！";
            TxtPercent.Text = "100%";
            PrgProgress.Value = 100;

            string successMessage = isGif ? "GIFアニメーションの書き出しが正常に完了しました！" : "動画の圧縮が正常に完了しました！";
            MessageBox.Show(successMessage, "完了", MessageBoxButton.OK, MessageBoxImage.Information);

            // エクスプローラでファイルを選択した状態で開く
            try
            {
                string? dir = Path.GetDirectoryName(outputPath);
                if (dir != null)
                {
                    Process.Start("explorer.exe", $"/select,\"{outputPath}\"");
                }
            }
            catch { }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"処理中にエラーが発生しました。\n{ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetUiEnabled(true);
        }
    }

    #endregion
}