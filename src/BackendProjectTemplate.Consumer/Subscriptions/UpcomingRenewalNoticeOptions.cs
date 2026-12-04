namespace BackendProjectTemplate.Consumer.Subscriptions;

public sealed class UpcomingRenewalNoticeOptions
{
    public const string SectionName = "Subscriptions:UpcomingRenewalNotice";

    private static readonly TimeSpan MaximumLeadTime = TimeSpan.FromDays(60);

    /// <summary>
    /// How long before an automatic renewal the heads-up email is sent. Unset by default: the lead time (and any
    /// per-market legal requirement) is a product decision, so no notice is scheduled until one is configured.
    /// </summary>
    public TimeSpan? LeadTime { get; set; }

    public void Validate()
    {
        if (LeadTime is { } leadTime && (leadTime <= TimeSpan.Zero || leadTime > MaximumLeadTime))
        {
            throw new InvalidOperationException(
                $"{SectionName}:LeadTime must be a positive duration of at most {MaximumLeadTime.TotalDays} days.");
        }
    }

    /// <summary>When to send the notice for a renewal at <paramref name="renewsAtUtc"/>, or null if none is due.</summary>
    public DateTimeOffset? GetNoticeTime(DateTimeOffset renewsAtUtc, DateTimeOffset nowUtc) =>
        LeadTime is { } leadTime && leadTime > TimeSpan.Zero && renewsAtUtc - leadTime > nowUtc
            ? renewsAtUtc - leadTime
            : null;
}
