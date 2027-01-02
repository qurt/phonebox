namespace PhoneBox.Agent;

public sealed partial class BatteryMonitor
{
    internal const string VaderName = "Flydigi Vader 5 Pro";
    internal const string VaderKey = "flydigi:2401";

    // Windows prefixes the 32-byte heartbeat with a zero report ID.
    internal static DeviceBattery? ParseVader(ReadOnlySpan<byte> report)
    {
        if (report.Length != 33 || report is not [0, 0x5a, 0xa5, 1, 1, 0, 130, 1 or 2, ..]) return null;
        int level = report[12] & 15, state = report[12] >> 4;
        if (level > 5 || state > 2) return null;
        return new DeviceBattery(VaderName, state == 2 ? 100 : level * 20, "controller", state == 1)
            { SourceKey = VaderKey };
    }

#if WINDOWS
    private static async Task<DeviceBattery?> ReadVader(CancellationToken ct)
    {
        var selector = global::Windows.Devices.HumanInterfaceDevice.HidDevice.GetDeviceSelector(0xffa0, 1, 0x37d7, 0x2401);
        var devices = await global::Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(selector).AsTask(ct);
        if (devices.Count != 1) return null;
        using var handle = CreateFileW(devices[0].Id, 0xc0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        if (handle.IsInvalid || !TryGetHidCaps(handle, out var caps)
            || caps.InputReportByteLength != 33 || caps.OutputReportByteLength != 33) return null;
        var request = new byte[33];
        request[1] = 0x5a;
        request[2] = 0xa5;
        request[3] = 1;
        request[4] = 2;
        HidD_FlushQueue(handle);
        if (!WritePaOverlapped(handle, request, 200)) return null;
        var (reply, _) = ReadPaOverlapped(handle, 33, 500);
        return ParseVader(reply);
    }
#endif
}
