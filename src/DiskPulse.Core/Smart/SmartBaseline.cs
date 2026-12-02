namespace DiskPulse.Core.Smart;

/// <summary>Stored values of one attribute.</summary>
public sealed class SmartBaselineValue
{
    /// <summary>Value when first seen, or when the user last marked changes as seen.</summary>
    public long Baseline { get; set; }

    /// <summary>Value at the last reading, so each increase is announced once.</summary>
    public long Latest { get; set; }
}

/// <param name="Previous">Value at the reading before this one.</param>
public sealed record SmartAttributeStatus(SmartAttributeId Id, long Value, long Baseline, long Previous)
{
    /// <summary>Above the baseline; stays so until the user marks it as seen.</summary>
    public bool IsIncreased => Value > Baseline;

    /// <summary>Went up since the previous reading, so it is worth a notification.</summary>
    public bool IsNewIncrease => Value > Previous;
}

public sealed record SmartStatus(int DiskNumber, string DiskKey, IReadOnlyList<SmartAttributeStatus> Attributes)
{
    public bool HasIncrease => Attributes.Any(a => a.IsIncreased);
}

/// <summary>Remembers each drive's first SMART values and reports what has gone up since.</summary>
public sealed class SmartBaseline
{
    /// <summary>Drive key, then attribute, then values. Public for JSON.</summary>
    public Dictionary<string, Dictionary<SmartAttributeId, SmartBaselineValue>> Disks { get; set; } = new();

    /// <summary>Compares a reading with the baseline and records it. A drive or attribute seen for the first time sets its baseline.</summary>
    public SmartStatus Apply(SmartReading reading)
    {
        var attributes = new List<SmartAttributeStatus>(reading.Values.Count);
        if (reading.Values.Count > 0)
        {
            if (!Disks.TryGetValue(reading.DiskKey, out var stored))
                Disks[reading.DiskKey] = stored = new();

            foreach (var (id, value) in reading.Values)
            {
                if (!stored.TryGetValue(id, out var known))
                    stored[id] = known = new SmartBaselineValue { Baseline = value, Latest = value };

                attributes.Add(new SmartAttributeStatus(id, value, known.Baseline, known.Latest));
                known.Latest = value;
            }
        }
        return new SmartStatus(reading.DiskNumber, reading.DiskKey, attributes);
    }

    /// <summary>Makes a drive's latest values its new baseline.</summary>
    public void AcceptCurrent(string diskKey)
    {
        if (!Disks.TryGetValue(diskKey, out var stored))
            return;
        foreach (var value in stored.Values)
            value.Baseline = value.Latest;
    }

    /// <summary>Drops entries a hand edit or damage may have left null.</summary>
    internal void Normalize()
    {
        Disks = (Disks ?? new())
            .Where(d => d.Value is not null)
            .ToDictionary(d => d.Key, d => d.Value.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value));
    }
}
