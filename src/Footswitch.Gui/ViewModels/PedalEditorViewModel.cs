using ScytheFootswitch.Core;
using ScytheFootswitch.Core.Protocol;

namespace ScytheFootswitch.Gui.ViewModels;

internal sealed class PedalEditorViewModel : ObservableObject
{
    private bool _suppressDirty;
    private bool _isKeyboard = true;
    private string _selectedKey = "space";
    private MouseChoice _selectedMouse;
    private bool _ctrl;
    private bool _shift;
    private bool _alt;
    private bool _win;
    private string _currentDisplay = "未読出し";
    private bool _isDirty;
    private PedalAssignment? _loadedAssignment;

    public PedalEditorViewModel(int pedalNumber, string sideName, string description)
    {
        PedalNumber = pedalNumber;
        SideName = sideName;
        Description = description;
        _selectedMouse = MouseOptions[0];
    }

    public int PedalNumber { get; }
    public string SideName { get; }
    public string Description { get; }
    public IReadOnlyList<string> KeyOptions { get; } = KeyMap.CanonicalNames;

    public IReadOnlyList<MouseChoice> MouseOptions { get; } =
    [
        new("左クリック", MouseButton.Left),
        new("右クリック", MouseButton.Right),
        new("中央クリック", MouseButton.Middle),
        new("ダブルクリック", MouseButton.Double),
    ];

    public bool IsKeyboard
    {
        get => _isKeyboard;
        set
        {
            if (SetProperty(ref _isKeyboard, value))
            {
                OnPropertyChanged(nameof(IsMouse));
                MarkDirty();
            }
        }
    }

    public bool IsMouse
    {
        get => !_isKeyboard;
        set
        {
            if (value)
            {
                IsKeyboard = false;
            }
        }
    }

    public string SelectedKey
    {
        get => _selectedKey;
        set
        {
            if (SetProperty(ref _selectedKey, value))
            {
                MarkDirty();
            }
        }
    }

    public MouseChoice SelectedMouse
    {
        get => _selectedMouse;
        set
        {
            if (SetProperty(ref _selectedMouse, value))
            {
                MarkDirty();
            }
        }
    }

    public bool Ctrl
    {
        get => _ctrl;
        set
        {
            if (SetProperty(ref _ctrl, value))
            {
                MarkDirty();
            }
        }
    }

    public bool Shift
    {
        get => _shift;
        set
        {
            if (SetProperty(ref _shift, value))
            {
                MarkDirty();
            }
        }
    }

    public bool Alt
    {
        get => _alt;
        set
        {
            if (SetProperty(ref _alt, value))
            {
                MarkDirty();
            }
        }
    }

    public bool Win
    {
        get => _win;
        set
        {
            if (SetProperty(ref _win, value))
            {
                MarkDirty();
            }
        }
    }

    public string CurrentDisplay
    {
        get => _currentDisplay;
        private set => SetProperty(ref _currentDisplay, value);
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (SetProperty(ref _isDirty, value))
            {
                OnPropertyChanged(nameof(StateLabel));
            }
        }
    }

    public string StateLabel => IsDirty ? "変更あり" : "同期済み";

    public void Load(PedalAssignment assignment)
    {
        _suppressDirty = true;
        try
        {
            _loadedAssignment = assignment;
            CurrentDisplay = FormatDisplayName(assignment);
            if (assignment.Kind == AssignmentKind.Mouse && assignment.MouseButton is not null)
            {
                IsKeyboard = false;
                SelectedMouse = MouseOptions.First(option => option.Value == assignment.MouseButton);
            }
            else if (assignment.Kind == AssignmentKind.Keyboard)
            {
                IsKeyboard = true;
                var firstKey = assignment.KeyCodes.FirstOrDefault();
                var name = KeyMap.GetName(firstKey);
                SelectedKey = KeyOptions.Contains(name) ? name : "space";
                Ctrl = (assignment.ModifierMask & 0x01) != 0;
                Shift = (assignment.ModifierMask & 0x02) != 0;
                Alt = (assignment.ModifierMask & 0x04) != 0;
                Win = (assignment.ModifierMask & 0x08) != 0;
            }
            else
            {
                IsKeyboard = true;
                SelectedKey = "space";
                Ctrl = false;
                Shift = false;
                Alt = false;
                Win = false;
            }
        }
        finally
        {
            _suppressDirty = false;
            IsDirty = false;
        }
    }

    public PedalAssignment BuildAssignment()
    {
        if (!IsDirty && _loadedAssignment is not null)
        {
            return _loadedAssignment;
        }

        if (IsMouse)
        {
            return PedalAssignment.CreateMouse(PedalNumber, SelectedMouse.Value);
        }

        var modifiers = new List<string>();
        if (Ctrl)
        {
            modifiers.Add("ctrl");
        }

        if (Shift)
        {
            modifiers.Add("shift");
        }

        if (Alt)
        {
            modifiers.Add("alt");
        }

        if (Win)
        {
            modifiers.Add("win");
        }

        return PedalAssignment.CreateKeyboard(
            PedalNumber,
            ModifierCodec.ParseMany(modifiers),
            [KeyMap.Parse(SelectedKey)]);
    }

    private void MarkDirty()
    {
        if (!_suppressDirty)
        {
            IsDirty = true;
        }
    }

    private static string FormatDisplayName(PedalAssignment assignment)
    {
        if (assignment.Kind == AssignmentKind.Mouse && assignment.MouseButton is not null)
        {
            return assignment.MouseButton.Value switch
            {
                MouseButton.Left => "左クリック",
                MouseButton.Right => "右クリック",
                MouseButton.Middle => "中央クリック",
                MouseButton.Double => "ダブルクリック",
                _ => assignment.DisplayName,
            };
        }

        if (assignment.Kind != AssignmentKind.Keyboard)
        {
            return "未設定";
        }

        var names = new List<string>();
        if ((assignment.ModifierMask & 0x01) != 0)
        {
            names.Add("Ctrl");
        }

        if ((assignment.ModifierMask & 0x02) != 0)
        {
            names.Add("Shift");
        }

        if ((assignment.ModifierMask & 0x04) != 0)
        {
            names.Add("Alt");
        }

        if ((assignment.ModifierMask & 0x08) != 0)
        {
            names.Add("Win");
        }

        names.AddRange(assignment.KeyCodes.Select(FormatKeyName));
        return string.Join(" + ", names);
    }

    private static string FormatKeyName(byte keyCode)
    {
        var name = KeyMap.GetName(keyCode);
        if (name.Length == 1 || name.StartsWith('f'))
        {
            return name.ToUpperInvariant();
        }

        return name switch
        {
            "enter" => "Enter",
            "esc" => "Esc",
            "tab" => "Tab",
            "space" => "Space",
            "backspace" => "Backspace",
            _ => name,
        };
    }
}

internal sealed record MouseChoice(string Label, MouseButton Value);
