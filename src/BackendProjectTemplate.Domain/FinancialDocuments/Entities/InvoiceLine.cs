using BackendProjectTemplate.Domain.Common.Entities;
using BackendProjectTemplate.Domain.FinancialDocuments.ValueObjects;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class InvoiceLine : Entity
{
    public const int MaxDescriptionLength = 500;

    private InvoiceLine()
    {
    }

    private InvoiceLine(
        int sequence,
        string description,
        decimal quantity,
        decimal unitAmount,
        decimal discount,
        byte currencyMinorUnitExponent,
        TaxSnapshot tax)
    {
        if (sequence <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence));
        }

        var normalizedDescription = description.Trim();
        if (string.IsNullOrWhiteSpace(normalizedDescription) || normalizedDescription.Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description is required and must not exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        if (quantity <= 0 || decimal.Round(quantity, 6) != quantity)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive with at most six decimal places.");
        }

        if (unitAmount < 0 || !FinancialDocumentMoney.HasSupportedScale(unitAmount, currencyMinorUnitExponent))
        {
            throw new ArgumentOutOfRangeException(
                nameof(unitAmount),
                "Unit amount cannot be negative or exceed the currency precision.");
        }

        var subtotal = FinancialDocumentMoney.Round(checked(quantity * unitAmount), currencyMinorUnitExponent);
        if (discount < 0 ||
            !FinancialDocumentMoney.HasSupportedScale(discount, currencyMinorUnitExponent) ||
            discount > subtotal)
        {
            throw new ArgumentOutOfRangeException(nameof(discount));
        }

        ArgumentNullException.ThrowIfNull(tax);
        var taxableBase = checked(subtotal - discount);
        var taxAmount = FinancialDocumentMoney.Round(
            checked(taxableBase * tax.PercentageRate / 100m),
            currencyMinorUnitExponent);

        Sequence = sequence;
        Description = normalizedDescription;
        Quantity = quantity;
        UnitAmount = unitAmount;
        Discount = discount;
        Tax = tax;
        Subtotal = subtotal;
        TaxAmount = taxAmount;
        Total = FinancialDocumentMoney.Round(checked(taxableBase + taxAmount), currencyMinorUnitExponent);
    }

    public Guid InvoiceId { get; private set; }
    public int Sequence { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public decimal UnitAmount { get; private set; }
    public decimal Discount { get; private set; }
    public TaxSnapshot Tax { get; private set; } = null!;
    public decimal Subtotal { get; private set; }
    public decimal TaxAmount { get; private set; }
    public decimal Total { get; private set; }

    internal static InvoiceLine Create(
        int sequence,
        string description,
        decimal quantity,
        decimal unitAmount,
        decimal discount,
        byte currencyMinorUnitExponent,
        TaxSnapshot tax) =>
        new(sequence, description, quantity, unitAmount, discount, currencyMinorUnitExponent, tax);
}
