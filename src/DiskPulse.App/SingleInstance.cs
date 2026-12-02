namespace DiskPulse.App;

/// <summary>
/// Lets only one DiskPulse run per Windows session. A second copy would fight the first over the
/// hotkey and add a second tray icon.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string Name = @"Local\DiskPulse.SingleInstance";
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly Mutex _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>Null when another copy is still running after <paramref name="wait"/>.</summary>
    public static SingleInstance? TryAcquire(TimeSpan wait)
    {
        long deadline = Environment.TickCount64 + (long)wait.TotalMilliseconds;
        while (true)
        {
            if (TryOnce() is { } instance)
                return instance;
            if (Environment.TickCount64 >= deadline)
                return null;
            Thread.Sleep(RetryDelay);
        }
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private static SingleInstance? TryOnce()
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(initiallyOwned: false, Name);
        }
        catch (UnauthorizedAccessException)
        {
            return null; // Held by a copy running as administrator, which this one may not open.
        }

        try
        {
            if (mutex.WaitOne(0))
                return new SingleInstance(mutex);
        }
        catch (AbandonedMutexException)
        {
            return new SingleInstance(mutex); // The previous copy crashed; the lock is ours now.
        }

        mutex.Dispose();
        return null;
    }
}
