using System.Buffers.Binary;

namespace DiskPulse.Core.Smart;

/// <summary>The SMART attributes DiskPulse watches. Values are the attribute IDs.</summary>
public enum SmartAttributeId : byte
{
    /// <summary>05: bad sectors the drive has replaced with spares.</summary>
    ReallocatedSectors = 0x05,

    /// <summary>C5: unstable sectors waiting to be re-checked or replaced.</summary>
    PendingSectors = 0xC5,

    /// <summary>C6: sectors the drive could not read or correct.</summary>
    UncorrectableSectors = 0xC6,

    /// <summary>C7: errors on the link between the drive and the computer, usually the cable.</summary>
    CrcErrors = 0xC7,
}

/// <summary>Parses the 512-byte SMART data block an ATA drive returns.</summary>
public static class SmartData
{
    private const int FirstEntry = 2; // After the 2-byte structure version.
    private const int EntrySize = 12;
    private const int EntryCount = 30;
    private const int RawOffset = 5; // Within an entry: ID, flags (2), current, worst, then RAW (6).
    private const int RawLength = 6;

    /// <summary>
    /// The watched attributes present in the block. Empty when the block is too short or the drive
    /// reports none of them.
    /// </summary>
    public static IReadOnlyDictionary<SmartAttributeId, long> Parse(ReadOnlySpan<byte> block)
    {
        var values = new SortedDictionary<SmartAttributeId, long>();
        if (block.Length < FirstEntry + (EntryCount * EntrySize))
            return values;

        for (int i = 0; i < EntryCount; i++)
        {
            var entry = block.Slice(FirstEntry + (i * EntrySize), EntrySize);
            var id = (SmartAttributeId)entry[0];
            if (Enum.IsDefined(id))
                values.TryAdd(id, ParseRaw(entry.Slice(RawOffset, RawLength)));
        }
        return values;
    }

    /// <summary>The 6-byte RAW value as a decimal number. The lowest byte comes first.</summary>
    public static long ParseRaw(ReadOnlySpan<byte> raw)
    {
        if (raw.Length != RawLength)
            throw new ArgumentException("A SMART RAW value is 6 bytes.", nameof(raw));

        Span<byte> padded = stackalloc byte[8];
        padded.Clear();
        raw.CopyTo(padded);
        return BinaryPrimitives.ReadInt64LittleEndian(padded);
    }
}
