using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;

public sealed class AdminSubscriptionAnalyticsRenewalRecordsValidator
    : AdminSubscriptionAnalyticsValidatorBase<AdminSubscriptionAnalyticsRenewalRecordsRequest>
{
    public AdminSubscriptionAnalyticsRenewalRecordsValidator(
        IOptions<SubscriptionAnalyticsOptions> options,
        TimeProvider timeProvider) : base(options.Value, timeProvider)
    {
        RuleFor(request => request.Outcome)
            .Must(StrictEnumParser.IsValid<SubscriptionAnalyticsRenewalOutcome>)
            .WithMessage("Outcome must be Successful or Failed.");
        RuleFor(request => request.Limit).InclusiveBetween(1, 100);
        RuleFor(request => request.Cursor)
            .Must(CursorRules.IsDecodable)
            .When(request => !string.IsNullOrWhiteSpace(request.Cursor))
            .WithMessage("Cursor is invalid.");
    }
}
