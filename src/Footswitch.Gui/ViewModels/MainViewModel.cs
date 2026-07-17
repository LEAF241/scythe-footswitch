namespace ScytheFootswitch.Gui.ViewModels;

internal sealed class MainViewModel : ObservableObject
{
    private bool _isConnected;
    private bool _isBusy;
    private string _connectionTitle = "デバイスを確認しています";
    private string _deviceDetails = "VID 0426 / PID 3011";
    private string _statusMessage = "フットスイッチを接続してください";
    private string _lastBackupPath = "変更前の設定は自動的にバックアップされます";

    public MainViewModel()
    {
        LeftPedal = new PedalEditorViewModel(1, "左ペダル", "足元の左側スイッチ");
        RightPedal = new PedalEditorViewModel(2, "右ペダル", "足元の右側スイッチ");
    }

    public PedalEditorViewModel LeftPedal { get; }
    public PedalEditorViewModel RightPedal { get; }

    public bool IsConnected
    {
        get => _isConnected;
        set
        {
            if (SetProperty(ref _isConnected, value))
            {
                OnPropertyChanged(nameof(CanInteract));
                OnPropertyChanged(nameof(StatusColor));
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(CanInteract));
                OnPropertyChanged(nameof(CanRefresh));
            }
        }
    }

    public bool CanInteract => IsConnected && !IsBusy;
    public bool CanRefresh => !IsBusy;
    public string StatusColor => IsConnected ? "#55D6C2" : "#FF8995";

    public string ConnectionTitle
    {
        get => _connectionTitle;
        set => SetProperty(ref _connectionTitle, value);
    }

    public string DeviceDetails
    {
        get => _deviceDetails;
        set => SetProperty(ref _deviceDetails, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public string LastBackupPath
    {
        get => _lastBackupPath;
        set => SetProperty(ref _lastBackupPath, value);
    }
}
