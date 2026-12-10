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

        ArgumentNullException.ThrowIfNull(description);
        var normalizedDescription = description.Trim();
        if (string.IsNullOrWhiteSpace(normalizedDescription) || normalizedDescription.Length > MaxDescriptionLength)
        {
            throw new ArgumentException($"Description is required and must not exceed {MaxDescriptionLength} characters.", nameof(description));
        }

        if (quantity <= 0 ||
            quantity > FinancialDocumentMoney.MaximumQuantity ||
            decimal.Round(quantity, FinancialDocumentMoney.QuantityScale) != quantity)
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantity),
                $"Quantity must be positive, at most {FinancialDocumentMoney.MaximumQuantity}, with at most {FinancialDocumentMoney.QuantityScale} decimal places.");
        }

        if (!FinancialDocumentMoney.HasSupportedScale(FinancialDocumentMoney.EnsureWithinRange(unitAmount, nameof(unitAmount)), currencyMinorUnitExponent))
        {
            throw new ArgumentOutOfRangeException(nameof(unitAmount), "Unit amount exceeds the currency precision.");
        }

        var subtotal = FinancialDocumentMoney.EnsureWithinRange(
            FinancialDocumentMoney.Round(FinancialDocumentMoney.Multiply(quantity, unitAmount, nameof(quantity)), currencyMinorUnitExponent),
            nameof(quantity));
        if (FinancialDocumentMoney.EnsureWithinRange(discount, nameof(discount)) > subtotal ||
            !FinancialDocumentMoney.HasSupportedScale(discount, currencyMinorUnitExponent))
        {
            throw new ArgumentOutOfRangeException(nameof(discount), "Discount must not exceed the line subtotal or the currency precision.");
        }

        ArgumentNullException.ThrowIfNull(tax);
        var taxableBase = subtotal - discount;
        var taxAmount = FinancialDocumentMoney.EnsureWithinRange(
            FinancialDocumentMoney.Round(
                FinancialDocumentMoney.Multiply(taxableBase, tax.PercentageRate, nameof(tax)) / 100m,
                currencyMinorUnitExponent),
            nameof(tax));

        Sequence = sequence;
        Description = normalizedDescription;
        Quantity = quantity;
        UnitAmount = unitAmount;
        Discount = discount;
        Tax = tax;
        Subtotal = subtotal;
        TaxAmount = taxAmount;
        Total = FinancialDocumentMoney.Add(taxableBase, taxAmount, nameof(unitAmount));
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

    /// <summary>Always <c>Subtotal - Discount + TaxAmount</c>; each component is already rounded to the currency.</summary>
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
