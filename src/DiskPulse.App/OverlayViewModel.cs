using System.Collections.ObjectModel;
using System.Windows.Media;
using DiskPulse.App.Resources;
using DiskPulse.Core;
using DiskPulse.Core.History;
using DiskPulse.Core.Smart;

namespace DiskPulse.App;

/// <param name="history">Recent readings, already including the snapshot passed to <see cref="Update"/>.</param>
/// <param name="canReadHealth">Whether DiskPulse runs as administrator, which SMART data needs.</param>
public sealed class OverlayViewModel(OverlayOptions options, SampleHistory history, bool canReadHealth) : ObservableObject
{
    public static readonly TimeSpan SparklineWindow = TimeSpan.FromSeconds(60);

    private string? _message = Strings.Get("Waiting");
    private Brush _messageBrush = HealthBrushes.Muted;
    private MetricsSnapshot? _last;
    private IReadOnlyDictionary<int, SmartStatus>? _health;
    private bool _healthFailed;

    public ObservableCollection<DiskRowViewModel> Disks { get; } = new();

    public OverlayOptions Options { get; private set; } = options;

    /// <summary>Shown instead of, or above, the disk list: waiting, no disks, or an error.</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            if (SetField(ref _message, value))
                OnPropertyChanged(nameof(HasMessage));
        }
    }

    /// <summary>"Run as admin for health data", in place of the health panel.</summary>
    public bool ShowAdminPrompt => !canReadHealth && Options.Expanded;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public Brush MessageBrush { get => _messageBrush; private set => SetField(ref _messageBrush, value); }

    public void Update(MetricsSnapshot snapshot)
    {
        _last = snapshot;
        var readings = snapshot.Readings;
        Message = readings.Count == 0 ? Strings.Get("NoDisks") : null;
        MessageBrush = HealthBrushes.Muted;

        // Rebuild rows only when disks come or go; otherwise update in place.
        if (!readings.Select(r => r.Sample.DiskNumber).SequenceEqual(Disks.Select(d => d.DiskNumber)))
        {
            Disks.Clear();
            foreach (var reading in readings)
                Disks.Add(new DiskRowViewModel(reading.Sample.DiskNumber));
        }

        for (int i = 0; i < readings.Count; i++)
            Disks[i].Update(readings[i], snapshot.Thresholds, Options, Options.Expanded ? BuildSparkline(readings[i], snapshot.Thresholds) : null,
                HealthFor(readings[i].Sample.DiskNumber));
    }

    /// <summary>New SMART results by disk number, or null while they are being read again.</summary>
    public void SetHealth(IReadOnlyDictionary<int, SmartStatus>? health)
    {
        _health = health;
        _healthFailed = false;
        Refresh();
    }

    public void SetHealthFailed()
    {
        _healthFailed = true;
        Refresh();
    }

    private HealthText HealthFor(int diskNumber)
    {
        if (!canReadHealth)
            return HealthText.None;
        if (_health is not null && _health.TryGetValue(diskNumber, out var status))
            return SmartText.For(status, Options.Expanded);
        if (!Options.Expanded)
            return HealthText.None;

        string key = _healthFailed ? "Smart_Failed" : _health is null ? "Smart_Reading" : "Smart_NotReported";
        return HealthText.None with { Summary = Strings.Get(key) };
    }

    private void Refresh()
    {
        if (_last is not null && Message is null)
            Update(_last);
    }

    private SparklineData BuildSparkline(DiskReading reading, DiskThresholds thresholds) =>
        SparklineBuilder.Build(
            history.ForDisk(reading.Sample.DiskNumber, SparklineWindow).Select(r => (r.Sample.Timestamp, r.Sample.ResponseMs)),
            reading.Sample.Timestamp,
            SparklineWindow,
            thresholds.SlowResponseMs,
            DiskHealthEvaluator.MaxSampleGap);

    /// <summary>Applies new display options (or a new language) at once, without waiting for the next tick.</summary>
    public void SetOptions(OverlayOptions options)
    {
        Options = options;
        OnPropertyChanged(nameof(ShowAdminPrompt));
        if (_last is not null && Message is null)
            Update(_last);
        else if (_last is null)
            Message = Strings.Get("Waiting");
    }

    public void ShowError(string message)
    {
        Disks.Clear();
        Message = message;
        MessageBrush = HealthBrushes.Critical;
    }
}
