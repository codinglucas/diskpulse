using System.Text;
using DiskPulse.App.Resources;
using DiskPulse.Core.Smart;

namespace DiskPulse.App;

/// <summary>What one overlay row shows about its drive's health data.</summary>
/// <param name="Summary">The panel line, for the expanded view; null hides it.</param>
/// <param name="Alert">Values that went up; shown in compact view too. Empty when there are none.</param>
/// <param name="Detail">Plain-language explanation for the tooltip.</param>
public sealed record HealthText(string? Summary, string Alert, string Detail)
{
    public static HealthText None { get; } = new(null, "", "");
}

internal static class SmartText
{
    public static HealthText For(SmartStatus status, bool expanded)
    {
        string summary = status.Attributes.Count == 0
            ? Strings.Get("Smart_NotReported")
            : string.Join(" · ", status.Attributes.Select(Value));

        var increased = status.Attributes.Where(a => a.IsIncreased).ToList();
        var detail = new StringBuilder();
        foreach (var attribute in increased)
        {
            detail.AppendLine(Change(attribute, attribute.Baseline));
            detail.AppendLine(Strings.Get($"Smart_{attribute.Id}_Detail"));
            detail.AppendLine();
        }
        if (increased.Count > 0)
            detail.AppendLine(Strings.Get("Smart_AcceptHint")).AppendLine();

        return new HealthText(
            expanded ? summary : null,
            string.Join(" · ", increased.Select(a => Change(a, a.Baseline))),
            detail.ToString());
    }

    public static string Change(SmartAttributeStatus attribute, long from) =>
        Strings.Format("Smart_Change", Name(attribute.Id), from, attribute.Value);

    private static string Name(SmartAttributeId id) => Strings.Get($"Smart_{id}");

    private static string Value(SmartAttributeStatus attribute) =>
        Strings.Format("Smart_Value", Name(attribute.Id), attribute.Value);
}
