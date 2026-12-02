using DiskPulse.Core;
using DiskPulse.Core.Smart;
using DiskPulse.Windows;

namespace DiskPulse.App;

/// <summary>
/// Reads SMART data in the background, now and every few minutes. Separate from
/// <see cref="MetricsService"/> so a slow drive or WMI never delays the live metrics.
/// </summary>
public sealed class SmartService(Action<IReadOnlyList<SmartReading>> onReadings, Action<string> onError) : IDisposable
{
    /// <summary>These values change rarely, and every read is a command sent to the drive.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0);
    private Task? _loop;

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    /// <summary>Reads again soon, for example after a drive was plugged in.</summary>
    public void Refresh() => _wake.Release();

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _loop?.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        var source = new WmiSmartSource();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var readings = source.Read();
                    cancellationToken.ThrowIfCancellationRequested();
                    onReadings(readings);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    onError(ex.Message);
                }

                await _wake.WaitAsync(Interval, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
