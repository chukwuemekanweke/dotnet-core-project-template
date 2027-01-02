# Messaging, outbox and background jobs

[Contracts](../../src/BackendProjectTemplate.Contracts) holds shared commands and events. Keep a message ID stable across redelivery and preserve correlation and flow context. Use the command sender or event publisher so the outbox write commits alongside the domain change.

```mermaid
sequenceDiagram
    participant H as Handler
    participant DB as PostgreSQL
    participant J as Jobs
    participant B as RabbitMQ
    participant C as Consumer
    H->>DB: Save domain changes and outbox message
    J->>DB: Load due messages
    J->>B: Dispatch message
    J->>DB: Record dispatch or schedule retry
    B-->>C: Deliver message
    C->>DB: Check inbox by message ID and type
    alt New delivery
        C->>C: Run handler and business duplicate checks
        C->>DB: Save pending changes and inbox record
    else Already received
        C->>C: Skip handler
    end
```

[OutboxMessageProcessor](../../src/BackendProjectTemplate.Jobs/OutboxProcessing/OutboxMessageProcessor.cs) wakes on a signal or fallback timer. Scheduled commands wait until eligible. A failed dispatch uses exponential delay capped by the configured maximum. Publication and marking dispatch are separate, so delivery can repeat. [BaseMessageHandler](../../src/BackendProjectTemplate.Consumer/BaseMessageHandler.cs) skips an existing inbox entry. Different messages may still describe the same payment. Wallet and subscription handlers also check the payment transaction before applying effects.

## Operating the workers

Jobs runs hosted processors for payments, financial documents, KYC, export maintenance and IP enrichment as well as outbox polling and notification listening. Check [Jobs startup](../../src/BackendProjectTemplate.Jobs/Program.cs) and the Jobs appsettings sections for registration, batch limits and intervals. Consumer runs subscribers and temporary export cleanup. It generates export files while Jobs handles stale work and expiry.

If work stalls, inspect the outbox availability time and failures, then broker routing and worker readiness. Correlate a redelivery with the inbox and business record before retrying it. A broker acknowledgement alone does not prove the downstream workflow completed. See [payment fulfillment](payments.md) and [export lifecycle](asynchronous-exports.md).

[Documentation index](../../README.md#documentation)
