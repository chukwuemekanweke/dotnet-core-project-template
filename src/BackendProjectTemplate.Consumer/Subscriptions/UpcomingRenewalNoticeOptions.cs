namespace BackendProjectTemplate.Consumer.Subscriptions;

public sealed class UpcomingRenewalNoticeOptions
{
    public const string SectionName = "Subscriptions:UpcomingRenewalNotice";

    public static readonly TimeSpan DefaultLeadTime = TimeSpan.FromDays(3);

    private static readonly TimeSpan MaximumLeadTime = TimeSpan.FromDays(60);

    /// <summary>
    /// How long before an automatic renewal the heads-up email is sent. Three days unless a deployment overrides
    /// it; setting it to null (an empty value) disables the notice.
    /// </summary>
    public TimeSpan? LeadTime { get; set; } = DefaultLeadTime;

    public void Validate()
    {
        if (LeadTime is { } leadTime && (leadTime <= TimeSpan.Zero || leadTime > MaximumLeadTime))
        {
            throw new InvalidOperationException(
                $"{SectionName}:LeadTime must be a positive duration of at most {MaximumLeadTime.TotalDays} days.");
        }
    }

    /// <summary>
    /// When to send the notice for a renewal at <paramref name="renewsAtUtc"/>, or null if none is due. A notice is
    /// scheduled only when the whole lead time still lies ahead: if the period ends sooner than the lead time from
    /// <paramref name="nowUtc"/> (a period shorter than the lead time, or one fulfilled late), no notice is sent for
    /// that renewal rather than one that is late, immediate or in the past.
    /// </summary>
    public DateTimeOffset? GetNoticeTime(DateTimeOffset renewsAtUtc, DateTimeOffset nowUtc) =>
        LeadTime is { } leadTime && leadTime > TimeSpan.Zero && renewsAtUtc - leadTime > nowUtc
            ? renewsAtUtc - leadTime
            : null;
}
