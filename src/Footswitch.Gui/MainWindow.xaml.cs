using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using ScytheFootswitch.Core;
using ScytheFootswitch.Core.Services;
using ScytheFootswitch.Gui.ViewModels;

namespace ScytheFootswitch.Gui;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private readonly DispatcherTimer _connectionTimer;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _connectionTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(3),
        };
        _connectionTimer.Tick += ConnectionTimer_Tick;
        Loaded += MainWindow_Loaded;
        Closed += (_, _) => _connectionTimer.Stop();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        await LoadFromDeviceAsync();
        _connectionTimer.Start();
    }

    private async void ConnectionTimer_Tick(object? sender, EventArgs e)
    {
        if (_viewModel.IsBusy)
        {
            return;
        }

        try
        {
            var connected = await Task.Run(
                () => ScytheDeviceClient.EnumerateInterfaces().Count > 0);
            if (connected != _viewModel.IsConnected)
            {
                if (connected)
                {
                    await LoadFromDeviceAsync();
                }
                else
                {
                    SetDisconnected();
                }
            }
        }
        catch
        {
            SetDisconnected();
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) =>
        await LoadFromDeviceAsync();

    private async void BackupButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "現在のペダル設定を保存",
            Filter = "JSONバックアップ (*.json)|*.json",
            FileName = $"footswitch-backup-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            AddExtension = true,
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        await RunBusyAsync(
            "設定をバックアップしています…",
            () =>
            {
                using var device = ScytheDeviceClient.Open();
                var assignments = device.ReadAssignments();
                return BackupStore.Save(dialog.FileName, device.Info, assignments);
            },
            path =>
            {
                _viewModel.LastBackupPath = $"バックアップ: {path}";
                _viewModel.StatusMessage = "現在の設定を保存しました";
            });
    }

    private async void RestoreButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "ペダル設定を復元",
            Filter = "JSONバックアップ (*.json)|*.json",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        BackupDocument backup;
        try
        {
            backup = BackupStore.Load(dialog.FileName);
        }
        catch (Exception ex)
        {
            ShowError("バックアップを開けません", ex);
            return;
        }

        var assignments = backup.Assignments
            .Where(assignment => assignment.Pedal is 1 or 2)
            .OrderBy(assignment => assignment.Pedal)
            .ToList();
        var summary = string.Join(
            Environment.NewLine,
            assignments.Select(
                assignment => $"{PedalName(assignment.Pedal)}: {assignment.DisplayName}"));
        if (MessageBox.Show(
                this,
                $"次の設定を復元します。\n\n{summary}\n\n続行しますか？",
                "設定の復元",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunBusyAsync(
            "設定を復元しています…",
            () =>
            {
                using var device = ScytheDeviceClient.Open();
                var current = device.ReadAssignments();
                var automaticBackup = BackupStore.SaveAutomatic(device.Info, current);
                device.WriteAssignments(assignments);
                return automaticBackup;
            },
            automaticBackup =>
            {
                _viewModel.LastBackupPath = $"復元前バックアップ: {automaticBackup}";
                LoadEditors(assignments);
                ShowReconnectMessage("設定を復元しました");
            });
    }

    private async void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        IReadOnlyList<PedalAssignment> assignments;
        try
        {
            assignments =
            [
                _viewModel.LeftPedal.BuildAssignment(),
                _viewModel.RightPedal.BuildAssignment(),
            ];
        }
        catch (Exception ex)
        {
            ShowError("設定内容を確認してください", ex);
            return;
        }

        var summary = string.Join(
            Environment.NewLine,
            assignments.Select(
                assignment => $"{PedalName(assignment.Pedal)}: {assignment.DisplayName}"));
        if (MessageBox.Show(
                this,
                $"次の設定を本体へ書き込みます。\n\n{summary}\n\n" +
                "現在の設定は自動バックアップされます。続行しますか？",
                "設定の書込み",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        await RunBusyAsync(
            "本体へ書き込んでいます…",
            () =>
            {
                using var device = ScytheDeviceClient.Open();
                var current = device.ReadAssignments();
                var automaticBackup = BackupStore.SaveAutomatic(device.Info, current);
                device.WriteAssignments(assignments);
                return automaticBackup;
            },
            automaticBackup =>
            {
                _viewModel.LastBackupPath = $"変更前バックアップ: {automaticBackup}";
                LoadEditors(assignments);
                ShowReconnectMessage("設定を書き込みました");
            });
    }

    private async Task LoadFromDeviceAsync()
    {
        await RunBusyAsync(
            "デバイスから設定を読み取っています…",
            () =>
            {
                using var device = ScytheDeviceClient.Open();
                return new DeviceReadResult(device.Info, device.ReadAssignments());
            },
            result =>
            {
                _viewModel.IsConnected = true;
                _viewModel.ConnectionTitle = "フットスイッチ接続済み";
                _viewModel.DeviceDetails =
                    $"VID {result.Info.VendorId:X4} / PID {result.Info.ProductId:X4}  ·  " +
                    $"{result.Info.InterfaceName}  ·  Feature {result.Info.FeatureReportByteLength} bytes";
                _viewModel.StatusMessage = "本体の設定を読み取りました";
                LoadEditors(result.Assignments);
            },
            setDisconnectedOnFailure: true);
    }

    private void LoadEditors(IReadOnlyList<PedalAssignment> assignments)
    {
        var left = assignments.First(assignment => assignment.Pedal == 1);
        var right = assignments.First(assignment => assignment.Pedal == 2);
        _viewModel.LeftPedal.Load(left);
        _viewModel.RightPedal.Load(right);
    }

    private async Task RunBusyAsync<T>(
        string busyMessage,
        Func<T> operation,
        Action<T> onSuccess,
        bool setDisconnectedOnFailure = false)
    {
        _viewModel.IsBusy = true;
        _viewModel.StatusMessage = busyMessage;
        try
        {
            var result = await Task.Run(operation);
            onSuccess(result);
        }
        catch (Exception ex) when (ex is
            DeviceNotFoundException or
            IOException or
            InvalidOperationException or
            Win32Exception or
            UnauthorizedAccessException)
        {
            if (setDisconnectedOnFailure)
            {
                SetDisconnected();
            }

            ShowError("操作に失敗しました", ex);
        }
        finally
        {
            _viewModel.IsBusy = false;
        }
    }

    private void SetDisconnected()
    {
        _viewModel.IsConnected = false;
        _viewModel.ConnectionTitle = "フットスイッチが見つかりません";
        _viewModel.DeviceDetails = "VID 0426 / PID 3011 · USB接続を確認してください";
        _viewModel.StatusMessage = "デバイスを接続して「再読出し」を押してください";
    }

    private void ShowReconnectMessage(string title)
    {
        _viewModel.StatusMessage = $"{title}。USBを抜き差ししてください";
        MessageBox.Show(
            this,
            $"{title}。\n\n新しい設定を有効にするため、" +
            "フットスイッチを一度抜いてから再接続してください。",
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void ShowError(string title, Exception exception)
    {
        _viewModel.StatusMessage = exception.Message;
        MessageBox.Show(
            this,
            exception.Message,
            title,
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    private static string PedalName(int pedal) =>
        pedal == 1 ? "左ペダル" : "右ペダル";

    private sealed record DeviceReadResult(
        ScytheFootswitch.Core.Hid.HidDeviceInfo Info,
        IReadOnlyList<PedalAssignment> Assignments);
}
