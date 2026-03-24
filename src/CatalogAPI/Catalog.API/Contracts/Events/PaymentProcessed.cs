namespace Contracts.Events;
public sealed record PaymentProcessed(string OrderId, string Status, System.DateTime ProcessedAtUtc);