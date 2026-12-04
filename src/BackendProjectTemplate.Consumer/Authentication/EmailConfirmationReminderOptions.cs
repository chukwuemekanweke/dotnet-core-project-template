namespace BackendProjectTemplate.Consumer.Authentication;

public sealed class EmailConfirmationReminderOptions
{
    public const string SectionName = "Authentication:EmailConfirmationReminders";

    private static readonly TimeSpan MaximumOffset = TimeSpan.FromDays(30);

    /// <summary>
    /// Offsets from sign-up at which unconfirmed users are reminded. Empty by default: the reminder count and
    /// timing are a product decision, so no reminders are sent until a schedule is configured.
    /// </summary>
    public TimeSpan[] Schedule { get; set; } = [];

    public void Validate()
    {
        var previous = TimeSpan.Zero;
        foreach (var offset in Schedule)
        {
            if (offset <= previous || offset > MaximumOffset)
            {
                throw new InvalidOperationException(
                    $"{SectionName}:Schedule must contain strictly increasing positive offsets of at most {MaximumOffset.TotalDays} days.");
            }

            previous = offset;
        }
    }
}
