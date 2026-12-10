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
        long unitAmountMinorUnits,
        long discountMinorUnits,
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

        if (unitAmountMinorUnits <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unitAmountMinorUnits));
        }

        var subtotal = RoundToMinorUnits(checked(quantity * unitAmountMinorUnits));
        if (discountMinorUnits < 0 || discountMinorUnits > subtotal)
        {
            throw new ArgumentOutOfRangeException(nameof(discountMinorUnits));
        }

        ArgumentNullException.ThrowIfNull(tax);
        var taxableBase = checked(subtotal - discountMinorUnits);
        var taxAmount = RoundToMinorUnits(
            checked((decimal)taxableBase * tax.RateBasisPoints / TaxSnapshot.BasisPointsPerHundredPercent));

        Sequence = sequence;
        Description = normalizedDescription;
        Quantity = quantity;
        UnitAmountMinorUnits = unitAmountMinorUnits;
        DiscountMinorUnits = discountMinorUnits;
        Tax = tax;
        SubtotalMinorUnits = subtotal;
        TaxMinorUnits = taxAmount;
        TotalMinorUnits = checked(taxableBase + taxAmount);
    }

    public Guid InvoiceId { get; private set; }
    public int Sequence { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public long UnitAmountMinorUnits { get; private set; }
    public long DiscountMinorUnits { get; private set; }
    public TaxSnapshot Tax { get; private set; } = null!;
    public long SubtotalMinorUnits { get; private set; }
    public long TaxMinorUnits { get; private set; }
    public long TotalMinorUnits { get; private set; }

    internal static InvoiceLine Create(
        int sequence,
        string description,
        decimal quantity,
        long unitAmountMinorUnits,
        long discountMinorUnits,
        TaxSnapshot tax) =>
        new(sequence, description, quantity, unitAmountMinorUnits, discountMinorUnits, tax);

    private static long RoundToMinorUnits(decimal value) =>
        checked((long)decimal.Round(value, 0, MidpointRounding.ToEven));
}
