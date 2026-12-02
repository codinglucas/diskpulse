using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using DiskPulse.Core;
using DiskPulse.Core.Smart;

namespace DiskPulse.Windows;

/// <summary>
/// Reads SMART data through WMI, which asks the storage driver for it. Read-only: unlike the
/// pass-through APIs, this never opens a drive for writing. Needs administrator rights.
/// </summary>
public sealed class WmiSmartSource : ISmartSource
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public IReadOnlyList<SmartReading> Read()
    {
        try
        {
            var blocks = ReadBlocks();
            var disks = new List<(SmartReading Reading, string PnpDeviceId)>();
            ForEach(@"\\.\root\cimv2", "SELECT Index, PNPDeviceID, Model, SerialNumber FROM Win32_DiskDrive", o =>
            {
                if (o["Index"] is not { } index || o["PNPDeviceID"] is not string { Length: > 0 } deviceId)
                    return;

                byte[]? block = SmartDiskIdentity.IsNvme(deviceId)
                    ? null
                    : blocks.FirstOrDefault(b => SmartDiskIdentity.IsInstanceOf(b.Instance, deviceId)).Data;
                disks.Add((new SmartReading(
                    Convert.ToInt32(index, CultureInfo.InvariantCulture),
                    SmartDiskIdentity.Key(o["Model"] as string, o["SerialNumber"] as string, deviceId),
                    SmartData.Parse(block)), deviceId));
            });
            return SmartDiskIdentity.WithUniqueKeys(disks.OrderBy(d => d.Reading.DiskNumber).ToList());
        }
        catch (Exception ex) when (ex is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new DiskMetricsException(ex.Message);
        }
    }

    private static List<(string Instance, byte[] Data)> ReadBlocks()
    {
        var blocks = new List<(string, byte[])>();
        try
        {
            ForEach(@"\\.\root\WMI", "SELECT InstanceName, VendorSpecific FROM MSStorageDriver_FailurePredictData", o =>
            {
                if (o["InstanceName"] is string name && o["VendorSpecific"] is byte[] data)
                    blocks.Add((name, data));
            });
        }
        catch (ManagementException ex) when (ex.ErrorCode is ManagementStatus.NotSupported
                                                 or ManagementStatus.NotFound or ManagementStatus.InvalidClass)
        {
            // No drive here supports it, e.g. a PC with only NVMe drives. Not an error.
        }
        return blocks;
    }

    private static void ForEach(string path, string wql, Action<ManagementBaseObject> action)
    {
        var options = new System.Management.EnumerationOptions { Timeout = Timeout };
        using var searcher = new ManagementObjectSearcher(new ManagementScope(path), new ObjectQuery(wql), options);
        using var results = searcher.Get();
        foreach (ManagementBaseObject item in results)
        {
            using (item)
                action(item);
        }
    }
}
