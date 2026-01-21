using Catalog.API.Persistence;
using Contracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;

namespace Catalog.API.Consumers;

public class PaymentProcessedEventConsumer : IConsumer<PaymentProcessedEvent>
{
    private readonly CatalogDbContext _db;
    private readonly ILogger<PaymentProcessedEventConsumer> _logger;

    public PaymentProcessedEventConsumer(CatalogDbContext db, ILogger<PaymentProcessedEventConsumer> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<PaymentProcessedEvent> context)
    {
        var msg = context.Message;
        if (msg.Status != PaymentStatus.Approved)
        {
            _logger.LogWarning("Payment rejected for OrderId={OrderId}", msg.OrderId);
            return;
        }

        // add to library if not exists
        var exists = await _db.Library.AnyAsync(x => x.UserId == msg.UserId && x.GameId == msg.GameId);
        if (!exists)
        {
            _db.Library.Add(new UserLibraryItem { UserId = msg.UserId, GameId = msg.GameId });
            await _db.SaveChangesAsync();
        }

        _logger.LogInformation("Added GameId={GameId} to UserId={UserId} library", msg.GameId, msg.UserId);
    }
}
