using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ScytheFootswitch.Core.Hid;

internal static class HidEnumerator
{
    public static IReadOnlyList<HidDeviceInfo> Enumerate()
    {
        HidNative.HidD_GetHidGuid(out var hidGuid);
        var deviceInfoSet = HidNative.SetupDiGetClassDevsW(
            ref hidGuid,
            IntPtr.Zero,
            IntPtr.Zero,
            HidNative.DigcfPresent | HidNative.DigcfDeviceInterface);

        if (deviceInfoSet == new IntPtr(-1))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var devices = new List<HidDeviceInfo>();
            for (uint index = 0; ; index++)
            {
                var interfaceData = new HidNative.SpDeviceInterfaceData
                {
                    Size = Marshal.SizeOf<HidNative.SpDeviceInterfaceData>(),
                };

                if (!HidNative.SetupDiEnumDeviceInterfaces(
                        deviceInfoSet,
                        IntPtr.Zero,
                        ref hidGuid,
                        index,
                        ref interfaceData))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == HidNative.ErrorNoMoreItems)
                    {
                        break;
                    }

                    throw new Win32Exception(error);
                }

                var path = GetDevicePath(deviceInfoSet, ref interfaceData);
                var info = TryReadDeviceInfo(path);
                if (info is not null)
                {
                    devices.Add(info);
                }
            }

            return devices;
        }
        finally
        {
            _ = HidNative.SetupDiDestroyDeviceInfoList(deviceInfoSet);
        }
    }

    private static string GetDevicePath(
        IntPtr deviceInfoSet,
        ref HidNative.SpDeviceInterfaceData interfaceData)
    {
        _ = HidNative.SetupDiGetDeviceInterfaceDetailW(
            deviceInfoSet,
            ref interfaceData,
            IntPtr.Zero,
            0,
            out var requiredSize,
            IntPtr.Zero);

        if (requiredSize == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        var detailBuffer = Marshal.AllocHGlobal(checked((int)requiredSize));
        try
        {
            // cbSize is 8 on 64-bit Windows and 6 on 32-bit Windows.
            Marshal.WriteInt32(detailBuffer, IntPtr.Size == 8 ? 8 : 6);
            if (!HidNative.SetupDiGetDeviceInterfaceDetailW(
                    deviceInfoSet,
                    ref interfaceData,
                    detailBuffer,
                    requiredSize,
                    out _,
                    IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            return Marshal.PtrToStringUni(IntPtr.Add(detailBuffer, sizeof(int)))
                ?? throw new InvalidOperationException("HIDデバイスパスを取得できませんでした。");
        }
        finally
        {
            Marshal.FreeHGlobal(detailBuffer);
        }
    }

    private static HidDeviceInfo? TryReadDeviceInfo(string path)
    {
        using var handle = OpenHandle(path, desiredAccess: 0);
        if (handle.IsInvalid)
        {
            // Keyboard/mouse collections can be held exclusively by Windows.
            return TryReadIdsFromPath(path);
        }

        var attributes = new HidNative.HiddAttributes
        {
            Size = Marshal.SizeOf<HidNative.HiddAttributes>(),
        };

        if (!HidNative.HidD_GetAttributes(handle, ref attributes))
        {
            return null;
        }

        var caps = ReadCaps(handle);
        return new HidDeviceInfo
        {
            Path = path,
            VendorId = attributes.VendorId,
            ProductId = attributes.ProductId,
            VersionNumber = attributes.VersionNumber,
            UsagePage = caps.UsagePage,
            Usage = caps.Usage,
            InputReportByteLength = caps.InputReportByteLength,
            OutputReportByteLength = caps.OutputReportByteLength,
            FeatureReportByteLength = caps.FeatureReportByteLength,
            Manufacturer = ReadString(handle, HidNative.HidD_GetManufacturerString),
            Product = ReadString(handle, HidNative.HidD_GetProductString),
        };
    }

    private static HidDeviceInfo? TryReadIdsFromPath(string path)
    {
        const string vidMarker = "vid_";
        const string pidMarker = "pid_";
        var vidIndex = path.IndexOf(vidMarker, StringComparison.OrdinalIgnoreCase);
        var pidIndex = path.IndexOf(pidMarker, StringComparison.OrdinalIgnoreCase);
        if (vidIndex < 0 || pidIndex < 0 ||
            !ushort.TryParse(
                path.AsSpan(vidIndex + vidMarker.Length, 4),
                System.Globalization.NumberStyles.HexNumber,
                null,
                out var vendorId) ||
            !ushort.TryParse(
                path.AsSpan(pidIndex + pidMarker.Length, 4),
                System.Globalization.NumberStyles.HexNumber,
                null,
                out var productId))
        {
            return null;
        }

        return new HidDeviceInfo
        {
            Path = path,
            VendorId = vendorId,
            ProductId = productId,
            VersionNumber = 0,
            UsagePage = 0,
            Usage = 0,
            InputReportByteLength = 0,
            OutputReportByteLength = 0,
            FeatureReportByteLength = 0,
        };
    }

    private static HidNative.HidpCaps ReadCaps(SafeFileHandle handle)
    {
        if (!HidNative.HidD_GetPreparsedData(handle, out var preparsedData))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        try
        {
            var status = HidNative.HidP_GetCaps(preparsedData, out var caps);
            if (status != HidNative.HidpStatusSuccess)
            {
                throw new InvalidOperationException($"HidP_GetCapsに失敗しました: 0x{status:X8}");
            }

            return caps;
        }
        finally
        {
            _ = HidNative.HidD_FreePreparsedData(preparsedData);
        }
    }

    private static string? ReadString(
        SafeFileHandle handle,
        Func<SafeFileHandle, byte[], int, bool> getter)
    {
        var buffer = new byte[512];
        if (!getter(handle, buffer, buffer.Length))
        {
            return null;
        }

        return Encoding.Unicode.GetString(buffer).TrimEnd('\0');
    }

    internal static SafeFileHandle OpenHandle(string path, uint desiredAccess) =>
        HidNative.CreateFileW(
            path,
            desiredAccess,
            FileShare.ReadWrite,
            IntPtr.Zero,
            FileMode.Open,
            0,
            IntPtr.Zero);
}
