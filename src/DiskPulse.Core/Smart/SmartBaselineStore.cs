using System.Text.Json;
using DiskPulse.Core.Settings;

namespace DiskPulse.Core.Smart;

/// <summary>Loads and saves the <see cref="SmartBaseline"/> as JSON. Loading never throws.</summary>
public sealed class SmartBaselineStore(string path)
{
    private const long MaxFileBytes = 1024 * 1024;

    private bool _canSave = true;

    public static string DefaultPath { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DiskPulse", "smart-baseline.json");

    public string Path { get; } = path;

    /// <summary>Where a damaged file is copied before a new baseline replaces it.</summary>
    public string InvalidCopyPath => System.IO.Path.ChangeExtension(Path, ".invalid.json");

    public SmartBaseline Load()
    {
        _canSave = true;
        try
        {
            var file = new FileInfo(Path);
            if (!file.Exists)
                return new SmartBaseline();
            if (file.Length > MaxFileBytes)
                throw new JsonException("Baseline file is too large.");

            SmartBaseline? baseline;
            using (var stream = file.OpenRead())
                baseline = JsonSerializer.Deserialize<SmartBaseline>(stream, SettingsJson.Options);
            baseline ??= new SmartBaseline();
            baseline.Normalize();
            return baseline;
        }
        catch (JsonException)
        {
            try
            {
                File.Copy(Path, InvalidCopyPath, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _canSave = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _canSave = false; // Possibly a good file that is locked right now; saving would replace its baseline.
        }
        return new SmartBaseline();
    }

    /// <summary>Writes atomically: a crash mid-save leaves the previous file intact.</summary>
    public void Save(SmartBaseline baseline)
    {
        if (!_canSave)
            return;

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        string temp = Path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(baseline, SettingsJson.Options));
        File.Move(temp, Path, overwrite: true);
    }
}
