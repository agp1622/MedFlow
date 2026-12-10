namespace MedFlow.Infrastructure.Maintenance;

public class MaintenanceSettings
{
    public const string SectionName = "Maintenance";
    public const int DefaultIntervalMinutes = 60;

    public int IntervalMinutes { get; set; } = DefaultIntervalMinutes;

    /// <summary>Out-of-range values fall back to the default instead of failing the app.</summary>
    public int EffectiveIntervalMinutes => IntervalMinutes is >= 1 and <= 1440 ? IntervalMinutes : DefaultIntervalMinutes;
}
