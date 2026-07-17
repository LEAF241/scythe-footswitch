using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScytheFootswitch.Core;
using ScytheFootswitch.Core.Hid;
using ScytheFootswitch.Core.Protocol;
using ScytheFootswitch.Core.Services;

namespace ScytheFootswitch.Cli;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        try
        {
            if (args.Length == 0 || IsHelp(args[0]))
            {
                PrintHelp();
                return 0;
            }

            var command = args[0].ToLowerInvariant();
            var options = CommandLineOptions.Parse(args[1..]);

            return command switch
            {
                "list" => ListDevices(),
                "read" => ReadAssignments(options),
                "backup" => BackupAssignments(options),
                "set" => SetAssignment(options),
                "restore" => RestoreAssignments(options),
                "keys" => ListKeys(),
                _ => UsageError($"不明なコマンドです: {args[0]}"),
            };
        }
        catch (DeviceNotFoundException ex)
        {
            WriteError(ex.Message);
            return 3;
        }
        catch (ArgumentException ex)
        {
            WriteError(ex.Message);
            return 2;
        }
        catch (Win32Exception ex)
        {
            WriteError($"Windows HID APIエラー: {ex.Message} (0x{ex.NativeErrorCode:X8})");
            return 4;
        }
        catch (IOException ex)
        {
            WriteError($"I/Oエラー: {ex.Message}");
            return 4;
        }
        catch (InvalidOperationException ex)
        {
            WriteError(ex.Message);
            return 4;
        }
    }

    private static int ListDevices()
    {
        var devices = ScytheDeviceClient.EnumerateInterfaces();
        if (devices.Count == 0)
        {
            throw new DeviceNotFoundException(DeviceNotFoundMessage());
        }

        var selected = HidDeviceSelector.SelectConfigurationDevice(devices);
        Console.WriteLine($"Scythe USB Foot Switch HID: {devices.Count}個");
        Console.WriteLine();

        foreach (var device in devices)
        {
            var marker = string.Equals(device.Path, selected?.Path, StringComparison.OrdinalIgnoreCase)
                ? " [設定用]"
                : string.Empty;
            Console.WriteLine($"{device.InterfaceName}{marker}");
            Console.WriteLine($"  Path       : {device.Path}");
            Console.WriteLine($"  Usage      : Page=0x{device.UsagePage:X4}, Usage=0x{device.Usage:X4}");
            Console.WriteLine(
                $"  Reports    : Input={device.InputReportByteLength}, " +
                $"Output={device.OutputReportByteLength}, Feature={device.FeatureReportByteLength}");
            Console.WriteLine();
        }

        return selected is null ? 4 : 0;
    }

    private static int ReadAssignments(CommandLineOptions options)
    {
        options.RequireNoPositionals("read");
        using var device = ScytheDeviceClient.Open();
        var assignments = device.ReadAssignments();

        if (options.HasFlag("json"))
        {
            Console.WriteLine(JsonSerializer.Serialize(assignments, JsonOptions));
        }
        else
        {
            PrintDevice(device.Info);
            PrintAssignments(assignments);
        }

        return 0;
    }

    private static int BackupAssignments(CommandLineOptions options)
    {
        var outputPath = options.RequireSinglePositional("backup <出力JSON>");
        using var device = ScytheDeviceClient.Open();
        var path = BackupStore.Save(outputPath, device.Info, device.ReadAssignments());
        Console.WriteLine($"バックアップを保存しました: {path}");
        return 0;
    }

    private static int SetAssignment(CommandLineOptions options)
    {
        options.RequireNoPositionals("set");
        var pedal = options.GetRequiredInt("pedal", min: 1, max: 2);
        var keyNames = options.GetValues("key");
        var mouseName = options.GetOptionalValue("mouse");
        var modifierNames = options.GetValues("modifier")
            .SelectMany(value => value.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToList();

        if (keyNames.Count == 0 && mouseName is null)
        {
            throw new ArgumentException("setには --key または --mouse が必要です。");
        }

        if (keyNames.Count > 0 && mouseName is not null)
        {
            throw new ArgumentException("--keyと--mouseは同時に指定できません。");
        }

        if (mouseName is not null && modifierNames.Count > 0)
        {
            throw new ArgumentException("--mouseと--modifierは同時に指定できません。");
        }

        var assignment = mouseName is not null
            ? PedalAssignment.CreateMouse(pedal, MouseButtonCodec.Parse(mouseName))
            : PedalAssignment.CreateKeyboard(
                pedal,
                ModifierCodec.ParseMany(modifierNames),
                KeyMap.ParseMany(keyNames));

        Console.WriteLine($"変更内容: {PedalName(pedal)} = {assignment.DisplayName}");
        if (!options.HasFlag("apply"))
        {
            Console.WriteLine("ドライランです。実際に変更するには --apply を追加してください。");
            return 0;
        }

        using var device = ScytheDeviceClient.Open();
        var before = device.ReadAssignments();
        var automaticBackup = BackupStore.SaveAutomatic(device.Info, before);
        Console.WriteLine("書込み前の設定:");
        PrintAssignments(before);
        Console.WriteLine($"自動バックアップ: {automaticBackup}");

        var updated = before
            .Select(current => current.Pedal == pedal ? assignment : current)
            .ToList();
        device.WriteAssignments(updated);
        Console.WriteLine("書込みが完了しました。フットスイッチを一度抜き、再接続してください。");
        return 0;
    }

    private static int RestoreAssignments(CommandLineOptions options)
    {
        var inputPath = options.RequireSinglePositional("restore <バックアップJSON>");
        var fullPath = Path.GetFullPath(inputPath);
        var backup = BackupStore.Load(fullPath);
        var assignments = backup.Assignments
            .Where(assignment => assignment.Pedal is 1 or 2)
            .OrderBy(assignment => assignment.Pedal)
            .ToList();

        Console.WriteLine($"復元元: {fullPath}");
        PrintAssignments(assignments);
        if (!options.HasFlag("apply"))
        {
            Console.WriteLine("ドライランです。実際に復元するには --apply を追加してください。");
            return 0;
        }

        using var device = ScytheDeviceClient.Open();
        var current = device.ReadAssignments();
        var automaticBackup = BackupStore.SaveAutomatic(device.Info, current);
        Console.WriteLine($"復元前の自動バックアップ: {automaticBackup}");
        device.WriteAssignments(assignments);
        Console.WriteLine("復元が完了しました。フットスイッチを一度抜き、再接続してください。");
        return 0;
    }

    private static int ListKeys()
    {
        Console.WriteLine("対応キー名:");
        foreach (var group in KeyMap.CanonicalNames.Chunk(8))
        {
            Console.WriteLine($"  {string.Join(", ", group)}");
        }

        Console.WriteLine();
        Console.WriteLine("修飾キー: ctrl, shift, alt, win, rctrl, rshift, ralt, rwin");
        Console.WriteLine("マウス: left, right, middle, double");
        return 0;
    }

    private static void PrintDevice(HidDeviceInfo device)
    {
        Console.WriteLine($"Device: VID_{device.VendorId:X4}&PID_{device.ProductId:X4} {device.InterfaceName}");
        Console.WriteLine(
            $"Feature report: {device.FeatureReportByteLength} bytes, " +
            $"Usage Page=0x{device.UsagePage:X4}, Usage=0x{device.Usage:X4}");
    }

    private static void PrintAssignments(IEnumerable<PedalAssignment> assignments)
    {
        foreach (var assignment in assignments)
        {
            Console.WriteLine($"{PedalName(assignment.Pedal)}: {assignment.DisplayName}");
            if (!string.IsNullOrWhiteSpace(assignment.RawReport))
            {
                Console.WriteLine($"  Raw: {assignment.RawReport}");
            }
        }
    }

    private static string PedalName(int pedal) =>
        pedal switch
        {
            1 => "左ペダル",
            2 => "右ペダル",
            _ => $"ペダル{pedal}",
        };

    private static bool IsHelp(string value) =>
        value is "-h" or "--help" or "help" or "/?";

    private static int UsageError(string message)
    {
        WriteError(message);
        Console.Error.WriteLine("使用方法は footswitchctl --help で確認できます。");
        return 2;
    }

    private static void WriteError(string message)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = ConsoleColor.Red;
        Console.Error.WriteLine($"エラー: {message}");
        Console.ForegroundColor = previous;
    }

    private static string DeviceNotFoundMessage() =>
        "Scythe USB Foot Switch (VID_0426&PID_3011) が見つかりません。";

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            footswitchctl - Scythe USB 2FOOT SWITCH 設定CLI

            使用方法:
              footswitchctl list
              footswitchctl read [--json]
              footswitchctl backup <出力JSON>
              footswitchctl set --pedal <1|2> --key <キー> [--key <キー> ...]
                                [--modifier <修飾キー>] [--apply]
              footswitchctl set --pedal <1|2> --mouse <left|right|middle|double> [--apply]
              footswitchctl restore <バックアップJSON> [--apply]
              footswitchctl keys

            ペダル番号:
              1 = 左ペダル
              2 = 右ペダル

            安全性:
              set/restoreは、--applyを付けない限りドライランです。
              書込み前に現在の左右両設定を自動バックアップします。

            例:
              footswitchctl read
              footswitchctl backup settings.json
              footswitchctl set --pedal 1 --mouse left --apply
              footswitchctl set --pedal 2 --modifier ctrl --key s --apply
            """);
    }
}
