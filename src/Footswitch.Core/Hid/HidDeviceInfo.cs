namespace ScytheFootswitch.Core.Hid;

public sealed record HidDeviceInfo
{
    public required string Path { get; init; }
    public required ushort VendorId { get; init; }
    public required ushort ProductId { get; init; }
    public required ushort VersionNumber { get; init; }
    public required ushort UsagePage { get; init; }
    public required ushort Usage { get; init; }
    public required ushort InputReportByteLength { get; init; }
    public required ushort OutputReportByteLength { get; init; }
    public required ushort FeatureReportByteLength { get; init; }
    public string? Manufacturer { get; init; }
    public string? Product { get; init; }

    public string InterfaceName
    {
        get
        {
            if (Path.Contains("&mi_01", StringComparison.OrdinalIgnoreCase))
            {
                return "MI_01";
            }

            if (Path.Contains("&mi_00", StringComparison.OrdinalIgnoreCase))
            {
                if (Path.Contains("&col01", StringComparison.OrdinalIgnoreCase))
                {
                    return "MI_00/COL01 (Keyboard)";
                }

                if (Path.Contains("&col02", StringComparison.OrdinalIgnoreCase))
                {
                    return "MI_00/COL02 (Mouse)";
                }

                return "MI_00";
            }

            return "HID";
        }
    }
}

public static class HidDeviceSelector
{
    public static HidDeviceInfo? SelectConfigurationDevice(IEnumerable<HidDeviceInfo> devices) =>
        RankConfigurationDevices(devices).FirstOrDefault();

    public static IEnumerable<HidDeviceInfo> RankConfigurationDevices(IEnumerable<HidDeviceInfo> devices) =>
        devices
            .Where(device => device.FeatureReportByteLength >= ScytheFeatureReportLength)
            .OrderByDescending(device => device.FeatureReportByteLength == ScytheFeatureReportLength)
            .ThenByDescending(device =>
                device.Path.Contains("&mi_01", StringComparison.OrdinalIgnoreCase))
            .ThenBy(device => device.Path, StringComparer.OrdinalIgnoreCase);

    private const int ScytheFeatureReportLength = 8;
}
