namespace Catalog.API.DTOs;

/// <summary>
/// TC3 message shape coming from Azure Service Bus (payments topic).
/// It matches what the Azure Functions publish and what the Gateway proxies to this service.
/// </summary>
public sealed record PaymentProcessedMessage(
    string OrderId,
    string UserId,
    string GameId,
    decimal Amount,
    string Status,
    DateTime ProcessedAtUtc
);
