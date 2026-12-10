namespace BackendProjectTemplate.Contracts;

public static class MessageIdValidator
{
    public static Guid EnsureVersion7(Guid messageId, string? parameterName = null)
    {
        if (messageId.Version != 7)
        {
            throw new ArgumentException("MessageId must be a UUIDv7.", parameterName ?? nameof(messageId));
        }

        return messageId;
    }
}
