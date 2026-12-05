using BackendProjectTemplate.Application.Subscriptions.Analytics;
using BackendProjectTemplate.Domain.Subscriptions;
using BackendProjectTemplate.Domain.Subscriptions.ReadModels;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace BackendProjectTemplate.WebAPI.Features.Subscriptions.AdminSubscriptions.Analytics;

public sealed class AdminSubscriptionAnalyticsSubscriptionsValidator
    : AdminSubscriptionAnalyticsValidatorBase<AdminSubscriptionAnalyticsSubscriptionsRequest>
{
    public AdminSubscriptionAnalyticsSubscriptionsValidator(
        IOptions<SubscriptionAnalyticsOptions> options,
        TimeProvider timeProvider) : base(options.Value, timeProvider)
    {
        RuleFor(request => request.Metric)
            .Must(StrictEnumParser.IsValid<SubscriptionAnalyticsMetric>)
            .WithMessage("Metric must be Active, New, Churned, PastDue, CancelAtPeriodEnd or Status.");
        RuleFor(request => request.Status)
            .Must(StrictEnumParser.IsValid<SubscriptionStatus>)
            .When(IsStatusMetric)
            .WithMessage("Status must be Pending, Scheduled, Active, Cancelled or Expired when Metric is Status.");
        RuleFor(request => request.Status)
            .Empty()
            .When(request => !IsStatusMetric(request))
            .WithMessage("Status is only accepted when Metric is Status.");
        RuleFor(request => request.Limit).InclusiveBetween(1, 100);
        RuleFor(request => request.Cursor)
            .Must(CursorRules.IsDecodable)
            .When(request => !string.IsNullOrWhiteSpace(request.Cursor))
            .WithMessage("Cursor is invalid.");
    }

    private static bool IsStatusMetric(AdminSubscriptionAnalyticsSubscriptionsRequest request) =>
        StrictEnumParser.ParseOptional<SubscriptionAnalyticsMetric>(request.Metric) == SubscriptionAnalyticsMetric.Status;
}
