using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScytheFootswitch.Core.Hid;

namespace ScytheFootswitch.Core.Services;

public static class BackupStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static string Save(
        string path,
        HidDeviceInfo device,
        IReadOnlyList<PedalAssignment> assignments)
    {
        var fullPath = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(parent))
        {
            Directory.CreateDirectory(parent);
        }

        File.WriteAllText(
            fullPath,
            JsonSerializer.Serialize(CreateDocument(device, assignments), JsonOptions),
            new UTF8Encoding(false));
        return fullPath;
    }

    public static string SaveAutomatic(
        HidDeviceInfo device,
        IReadOnlyList<PedalAssignment> assignments)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ScytheFootswitch",
            "Backups");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(
            directory,
            $"auto-backup-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}.json");
        return Save(path, device, assignments);
    }

    public static BackupDocument Load(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var backup = JsonSerializer.Deserialize<BackupDocument>(
            File.ReadAllText(fullPath),
            JsonOptions)
            ?? throw new InvalidOperationException("バックアップJSONを読み取れませんでした。");
        Validate(backup);
        return backup;
    }

    public static void Validate(BackupDocument backup)
    {
        if (backup.FormatVersion != 1)
        {
            throw new InvalidOperationException($"未対応のバックアップ形式です: {backup.FormatVersion}");
        }

        if (backup.Device.VendorId != ScytheDeviceClient.VendorId ||
            backup.Device.ProductId != ScytheDeviceClient.ProductId)
        {
            throw new InvalidOperationException(
                $"バックアップのデバイスIDが異なります: " +
                $"{backup.Device.VendorId:X4}:{backup.Device.ProductId:X4}");
        }

        var pedals = backup.Assignments
            .Where(assignment => assignment.Pedal is 1 or 2)
            .Select(assignment => assignment.Pedal)
            .Distinct()
            .ToList();
        if (pedals.Count != ScytheDeviceClient.PedalCount)
        {
            throw new InvalidOperationException("バックアップに左右両ペダルの設定がありません。");
        }
    }

    private static BackupDocument CreateDocument(
        HidDeviceInfo device,
        IReadOnlyList<PedalAssignment> assignments) =>
        new()
        {
            FormatVersion = 1,
            CreatedAt = DateTimeOffset.Now,
            Device = new BackupDevice
            {
                VendorId = device.VendorId,
                ProductId = device.ProductId,
                VersionNumber = device.VersionNumber,
            },
            Assignments = [.. assignments],
        };
}
