namespace DiskPulse.Core.Smart;

/// <summary>SMART values of one disk.</summary>
/// <param name="DiskKey">Identifies the drive itself; disk numbers can be reused by another drive.</param>
/// <param name="Values">Empty when the drive does not report the watched attributes (NVMe, many USB adapters).</param>
public sealed record SmartReading(int DiskNumber, string DiskKey, IReadOnlyDictionary<SmartAttributeId, long> Values);

public interface ISmartSource
{
    /// <summary>One reading per disk. Needs administrator rights. Throws <see cref="DiskMetricsException"/> when it cannot read.</summary>
    IReadOnlyList<SmartReading> Read();
}

/// <summary>Matches what different Windows APIs say about the same drive.</summary>
public static class SmartDiskIdentity
{
    /// <summary>Model and serial number, or the device path for the rare drive without a serial.</summary>
    public static string Key(string? model, string? serial, string pnpDeviceId) =>
        string.IsNullOrWhiteSpace(serial)
            ? pnpDeviceId.Trim().ToUpperInvariant()
            : $"{model?.Trim()}|{serial.Trim()}";

    /// <summary>Adds the device path to keys that several drives share (cheap drives with a copied serial).</summary>
    public static IReadOnlyList<SmartReading> WithUniqueKeys(IReadOnlyList<(SmartReading Reading, string PnpDeviceId)> disks)
    {
        var shared = disks.GroupBy(d => d.Reading.DiskKey).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        return disks
            .Select(d => shared.Contains(d.Reading.DiskKey)
                ? d.Reading with { DiskKey = $"{d.Reading.DiskKey}|{d.PnpDeviceId.ToUpperInvariant()}" }
                : d.Reading)
            .ToList();
    }

    /// <summary>SMART instance names are the device ID followed by an index, e.g. <c>..._0</c>.</summary>
    public static bool IsInstanceOf(string instanceName, string pnpDeviceId)
    {
        if (pnpDeviceId.Length == 0 || !instanceName.StartsWith(pnpDeviceId, StringComparison.OrdinalIgnoreCase))
            return false;

        var suffix = instanceName.AsSpan(pnpDeviceId.Length);
        return suffix.Length == 0 || (suffix.Length > 1 && suffix[0] == '_' && suffix[1..].IndexOfAnyExceptInRange('0', '9') < 0);
    }

    /// <summary>NVMe drives have no ATA attributes, and whatever Windows returns for them must not be read as such.</summary>
    public static bool IsNvme(string pnpDeviceId) => pnpDeviceId.Contains("VEN_NVME", StringComparison.OrdinalIgnoreCase);
}
