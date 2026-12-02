using DiskPulse.Core.Smart;

namespace DiskPulse.Core.Tests;

public sealed class SmartTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "DiskPulseTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static byte[] Block(params string[] hexEntries)
    {
        var block = new byte[512];
        block[0] = 0x10;
        for (int i = 0; i < hexEntries.Length; i++)
            Convert.FromHexString(hexEntries[i]).CopyTo(block, 2 + (i * 12));
        return block;
    }

    private static SmartReading Reading(long pending, string key = "Model|SERIAL", int disk = 0) =>
        new(disk, key, new Dictionary<SmartAttributeId, long> { [SmartAttributeId.PendingSectors] = pending });

    [Theory]
    [InlineData("000000000000", 0)]
    [InlineData("0A0000000000", 10)]
    [InlineData("000100000000", 256)]
    [InlineData("D20400000000", 1234)]
    [InlineData("FFFFFFFFFFFF", 281474976710655)]
    public void ParseRaw_ConvertsHexToDecimal(string hex, long expected) =>
        Assert.Equal(expected, SmartData.ParseRaw(Convert.FromHexString(hex)));

    [Fact]
    public void ParseRaw_RejectsWrongLength() =>
        Assert.Throws<ArgumentException>(() => SmartData.ParseRaw(new byte[5]));

    [Fact]
    public void Parse_FindsWatchedAttributes_AndIgnoresOthers()
    {
        var values = SmartData.Parse(Block(
            "010F00646401020304050600", // 01: not watched.
            "053300646408000000000000",
            "C51200646403000000000000",
            "C61000646400000000000000",
            "C73E00C8C800010000000000"));

        Assert.Equal(4, values.Count);
        Assert.Equal(8, values[SmartAttributeId.ReallocatedSectors]);
        Assert.Equal(3, values[SmartAttributeId.PendingSectors]);
        Assert.Equal(0, values[SmartAttributeId.UncorrectableSectors]);
        Assert.Equal(256, values[SmartAttributeId.CrcErrors]);
    }

    [Fact]
    public void Parse_ReadsTheLastSlot()
    {
        var block = new byte[512];
        Convert.FromHexString("C53200646407000000000000").CopyTo(block, 2 + (29 * 12));

        Assert.Equal(7, SmartData.Parse(block)[SmartAttributeId.PendingSectors]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(361)]
    [InlineData(512)]
    public void Parse_ShortOrEmptyBlock_GivesNothing(int length) =>
        Assert.Empty(SmartData.Parse(new byte[length]));

    [Theory]
    [InlineData(@"IDE\DiskWDC\5&1&0&0.0.0_0", true)]
    [InlineData(@"ide\diskwdc\5&1&0&0.0.0_0", true)]
    [InlineData(@"IDE\DiskWDC\5&1&0&0.0.0", true)]
    [InlineData(@"IDE\DiskWDC\5&1&0&0.0.01_0", false)]
    [InlineData(@"IDE\DiskWDC\5&1&0&0.0.0_x", false)]
    [InlineData(@"IDE\Other\5&1&0&0.0.0_0", false)]
    public void InstanceName_MatchesItsDeviceOnly(string instance, bool expected) =>
        Assert.Equal(expected, SmartDiskIdentity.IsInstanceOf(instance, @"IDE\DiskWDC\5&1&0&0.0.0"));

    [Fact]
    public void Identity_UsesSerial_OrTheDeviceIdWithoutOne()
    {
        Assert.Equal("WDC|ABC", SmartDiskIdentity.Key(" WDC ", "  ABC ", "X"));
        Assert.Equal(@"USB\X", SmartDiskIdentity.Key("WDC", "  ", @"usb\x"));
        Assert.True(SmartDiskIdentity.IsNvme(@"SCSI\Disk&Ven_NVMe&Prod_Samsung\5&1"));
        Assert.False(SmartDiskIdentity.IsNvme(@"SCSI\Disk&Ven_ATA&Prod_WDC\5&1"));
    }

    [Fact]
    public void FirstReading_SetsTheBaseline_WithoutAlert()
    {
        var status = new SmartBaseline().Apply(Reading(5));

        Assert.False(status.HasIncrease);
        Assert.False(status.Attributes[0].IsNewIncrease);
    }

    [Fact]
    public void Increase_IsAnnouncedOnce_AndStaysUntilAccepted()
    {
        var baseline = new SmartBaseline();
        baseline.Apply(Reading(1));

        var first = Assert.Single(baseline.Apply(Reading(3)).Attributes);
        var second = Assert.Single(baseline.Apply(Reading(3)).Attributes);
        baseline.AcceptCurrent("Model|SERIAL");
        var accepted = Assert.Single(baseline.Apply(Reading(3)).Attributes);

        Assert.True(first is { IsIncreased: true, IsNewIncrease: true, Baseline: 1, Value: 3 });
        Assert.True(second is { IsIncreased: true, IsNewIncrease: false });
        Assert.False(accepted.IsIncreased);
    }

    [Fact]
    public void ValueThatDropsAndRisesAgain_IsAnnouncedAgain()
    {
        var baseline = new SmartBaseline();
        baseline.Apply(Reading(4));
        baseline.Apply(Reading(0));

        Assert.True(baseline.Apply(Reading(2)).Attributes[0] is { IsNewIncrease: true, Previous: 0 });
    }

    [Fact]
    public void DrivesSharingAKey_AreToldApartByDevice()
    {
        var readings = SmartDiskIdentity.WithUniqueKeys([
            (Reading(1, key: "Same", disk: 0), @"dev\a"),
            (Reading(2, key: "Same", disk: 1), @"dev\b"),
            (Reading(3, key: "Other", disk: 2), @"dev\c"),
        ]);

        Assert.Equal([@"Same|DEV\A", @"Same|DEV\B", "Other"], readings.Select(r => r.DiskKey));
    }

    [Fact]
    public void Baseline_FollowsTheDrive_NotTheDiskNumber()
    {
        var baseline = new SmartBaseline();
        baseline.Apply(Reading(0, key: "A", disk: 1));

        Assert.False(baseline.Apply(Reading(9, key: "B", disk: 1)).HasIncrease);
        Assert.True(baseline.Apply(Reading(1, key: "A", disk: 2)).HasIncrease);
    }

    [Fact]
    public void DriveWithoutAttributes_IsNotStored()
    {
        var baseline = new SmartBaseline();

        baseline.Apply(new SmartReading(0, "nvme", new Dictionary<SmartAttributeId, long>()));

        Assert.Empty(baseline.Disks);
    }

    [Fact]
    public void Store_RoundTrips()
    {
        var store = new SmartBaselineStore(Path.Combine(_directory, "smart-baseline.json"));
        var baseline = store.Load();
        baseline.Apply(Reading(1));
        store.Save(baseline);

        Assert.True(store.Load().Apply(Reading(2)).Attributes[0] is { Baseline: 1, IsNewIncrease: true });
    }

    [Theory]
    [InlineData("{ oops")]
    [InlineData("[]")]
    public void Store_DamagedFile_StartsOver_AndKeepsACopy(string content)
    {
        Directory.CreateDirectory(_directory);
        var store = new SmartBaselineStore(Path.Combine(_directory, "smart-baseline.json"));
        File.WriteAllText(store.Path, content);

        Assert.Empty(store.Load().Disks);
        Assert.Equal(content, File.ReadAllText(store.InvalidCopyPath));
    }

    [Fact]
    public void Store_NullEntries_AreDropped()
    {
        Directory.CreateDirectory(_directory);
        var store = new SmartBaselineStore(Path.Combine(_directory, "smart-baseline.json"));
        File.WriteAllText(store.Path, """{ "disks": { "A": null, "B": { "PendingSectors": null } } }""");

        Assert.True(store.Load().Apply(Reading(1, key: "B")).Attributes.Count == 1);
    }
}
