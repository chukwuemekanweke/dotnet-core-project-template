using BackendProjectTemplate.Contracts.Payments;
using BackendProjectTemplate.Domain.Common.Money;
using FluentValidation;

namespace BackendProjectTemplate.WebAPI.Features.Payments.InitiatePayment;

public sealed class InitiatePaymentValidator : AbstractValidator<InitiatePaymentRequest>
{
    public InitiatePaymentValidator()
    {
        // Amount is an actual currency amount (NGN 1,500.50 is 1500.50). The selected currency's own precision is
        // checked once the currency is resolved; here only the bounds shared by every supported currency apply.
        RuleFor(request => request.Amount)
            .GreaterThan(0)
            .LessThanOrEqualTo(MonetaryAmount.MaximumValue)
            .Must(amount => CurrencyPrecision.HasSupportedPrecision(amount, CurrencyPrecision.MaximumDecimalPlaces))
            .WithMessage($"Amount cannot have more than {CurrencyPrecision.MaximumDecimalPlaces} decimal places.");

        RuleFor(request => request.CurrencyId)
            .NotEmpty();

        RuleFor(request => request.PaymentProviderId)
            .NotEmpty();

        RuleFor(request => request.PaymentIntent)
            .NotEmpty()
            .Must(paymentIntent => Enum.TryParse<PaymentIntent>(paymentIntent, true, out var parsed) && parsed == PaymentIntent.WalletTopUp)
            .WithMessage("PaymentIntent must be WalletTopUp. Use the subscription purchase endpoint for subscriptions.");
    }
}
