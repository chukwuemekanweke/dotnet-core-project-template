using BackendProjectTemplate.Domain.Common.Entities;

namespace BackendProjectTemplate.Domain.FinancialDocuments.Entities;

public sealed class ReceiptLine : Entity
{
    public const int MaxDescriptionLength = 500;

    private ReceiptLine()
    {
    }

    private ReceiptLine(int sequence, string description, long amountMinorUnits)
    {
        var normalized = description.Trim();
        if (sequence <= 0 || amountMinorUnits <= 0 || string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxDescriptionLength)
        {
            throw new ArgumentException("A valid sequence, description, and positive minor-unit amount are required.");
        }

        Sequence = sequence;
        Description = normalized;
        AmountMinorUnits = amountMinorUnits;
    }

    public Guid ReceiptId { get; private set; }
    public int Sequence { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public long AmountMinorUnits { get; private set; }

    internal static ReceiptLine Create(int sequence, string description, long amountMinorUnits) =>
        new(sequence, description, amountMinorUnits);
}
