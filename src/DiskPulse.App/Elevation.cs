using System.ComponentModel;
using System.Diagnostics;

namespace DiskPulse.App;

/// <summary>Restarting DiskPulse as administrator, which Windows confirms with the user.</summary>
internal static class Elevation
{
    /// <summary>Tells the new copy to wait for the old one to close instead of exiting.</summary>
    public const string RestartedArgument = "--restarted";

    private const int ErrorCancelled = 1223; // The user said no to the prompt.

    public static bool IsElevated => Environment.IsPrivilegedProcess;

    /// <summary>True when an elevated copy is starting and this one should exit. Throws when Windows could not start it.</summary>
    public static bool TryRestartElevated()
    {
        if (Environment.ProcessPath is not { } exe)
            return false;

        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, RestartedArgument) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
    }
}
