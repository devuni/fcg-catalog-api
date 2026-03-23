using Catalog.API.Consumers;
using Azure.Messaging.ServiceBus;
using Catalog.API.DTOs;
using Catalog.API.Persistence;
using Contracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

// Optional: when running TC3 in Azure, publish orders to Service Bus (topic: orders)
// Set env var ServiceBusConnection with the namespace connection string.
ServiceBusClient? sbClient = null;
var sbConn = builder.Configuration["ServiceBusConnection"];
if (!string.IsNullOrWhiteSpace(sbConn))
{
    sbClient = new ServiceBusClient(sbConn);
}


builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var enableRabbitMq = builder.Configuration.GetValue<bool>("Messaging:EnableRabbitMQ", true);

builder.Services.AddDbContext<CatalogDbContext>(opt =>
{
    var cs = builder.Configuration.GetConnectionString("Default") ?? builder.Configuration["ConnectionStrings:Default"];
    opt.UseSqlite(cs);
});

if (enableRabbitMq)
{
    builder.Services.AddMassTransit(x =>
    {
        x.AddConsumer<PaymentProcessedEventConsumer>();

        x.UsingRabbitMq((context, cfg) =>
        {
            var host = builder.Configuration["RabbitMQ:Host"] ?? "rabbitmq";
            cfg.Host(host, "/", h =>
            {
                h.Username("guest");
                h.Password("guest");
            });

            cfg.ReceiveEndpoint("payment-processed-queue", e =>
            {
                e.ConfigureConsumer<PaymentProcessedEventConsumer>(context);
            });
        });
    });
}


var app = builder.Build();

app.Lifetime.ApplicationStopping.Register(() =>
{
    if (sbClient is not null)
        sbClient.DisposeAsync().AsTask().GetAwaiter().GetResult();
});

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    db.Database.EnsureCreated();
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok" }));

app.MapGet("/api/v1/audit", async (int? take, CatalogDbContext db) =>
{
    var n = take is > 0 and <= 200 ? take.Value : 50;
    var logs = await db.AuditLogs.AsNoTracking()
        .OrderByDescending(x => x.OccurredAtUtc)
        .Take(n)
        .ToListAsync();
    return Results.Ok(logs);
});


// Games CRUD
app.MapPost("/api/v1/games", async (CreateGameRequest req, CatalogDbContext db) =>
{
    var game = new Game { Title = req.Title, Price = req.Price };
    db.Games.Add(game);
    await db.SaveChangesAsync();
    return Results.Created($"/api/v1/games/{game.Id}", game);
});

app.MapGet("/api/v1/games", async (CatalogDbContext db) =>
    Results.Ok(await db.Games.AsNoTracking().ToListAsync()));

app.MapGet("/api/v1/games/{id:guid}", async (Guid id, CatalogDbContext db) =>
{
    var game = await db.Games.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
    return game is null ? Results.NotFound() : Results.Ok(game);
});

app.MapPut("/api/v1/games/{id:guid}", async (Guid id, CreateGameRequest req, CatalogDbContext db) =>
{
    var game = await db.Games.FirstOrDefaultAsync(x => x.Id == id);
    if (game is null) return Results.NotFound();
    game.Title = req.Title;
    game.Price = req.Price;
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapDelete("/api/v1/games/{id:guid}", async (Guid id, CatalogDbContext db) =>
{
    var game = await db.Games.FirstOrDefaultAsync(x => x.Id == id);
    if (game is null) return Results.NotFound();
    db.Games.Remove(game);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

// Start purchase -> publish OrderPlacedEvent
app.MapPost("/api/v1/library/purchase",
async (PurchaseRequest req, CatalogDbContext db, IServiceProvider sp, ILogger<Program> logger) =>
{
    var game = await db.Games.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.GameId);
    if (game is null) return Results.NotFound(new { message = "Game not found" });

    var orderId = Guid.NewGuid();

    if (sbClient is not null)
    {
        var sender = sbClient.CreateSender("orders");

        var body = JsonSerializer.Serialize(new
        {
            orderId = orderId.ToString(),
            userId = req.UserId.ToString(),
            gameId = req.GameId.ToString(),
            amount = game.Price
        });

        var msg = new ServiceBusMessage(BinaryData.FromString(body))
        {
            ContentType = "application/json",
            Subject = "order.placed",
            MessageId = $"order-{orderId}",
            CorrelationId = orderId.ToString()
        };

        await sender.SendMessageAsync(msg);

        logger.LogInformation("Published order.placed to Service Bus. OrderId={OrderId}", orderId);

        return Results.Accepted($"/api/v1/orders/{orderId}",
            new { orderId, req.UserId, req.GameId, price = game.Price });
    }

    var publish = sp.GetService<IPublishEndpoint>();
    if (publish is null)
        return Results.Problem("Messaging not configured.", statusCode: 500);

    await publish.Publish(new OrderPlacedEvent(orderId, req.UserId, req.GameId, game.Price));

    return Results.Accepted($"/api/v1/orders/{orderId}",
        new { orderId, req.UserId, req.GameId, price = game.Price });
});
// Library list
app.MapGet("/api/v1/library/{userId:guid}", async (Guid userId, CatalogDbContext db) =>
{
    var items = await db.Library.AsNoTracking().Where(x => x.UserId == userId).ToListAsync();
    return Results.Ok(items);
});

app.MapPost("/api/v1/payments/processed", async (Catalog.API.DTOs.PaymentProcessedMessage evt, CatalogDbContext db, ILogger<Program> logger) =>
{
    logger.LogInformation(
        "Payment processed received: OrderId={OrderId} UserId={UserId} GameId={GameId} Status={Status} Amount={Amount}",
        evt.OrderId, evt.UserId, evt.GameId, evt.Status, evt.Amount);

    // Audit log (event sourcing equivalente)
    db.AuditLogs.Add(new AuditLog
    {
        EventType = "payment.processed",
        EntityType = "order",
        EntityId = evt.OrderId,
        PayloadJson = JsonSerializer.Serialize(evt),
        OccurredAtUtc = DateTime.UtcNow
    });

    if (string.Equals(evt.Status, "APPROVED", StringComparison.OrdinalIgnoreCase))
    {
        if (Guid.TryParse(evt.UserId, out var userId) && Guid.TryParse(evt.GameId, out var gameId))
        {
            var exists = await db.Library.AnyAsync(x => x.UserId == userId && x.GameId == gameId);
            if (!exists)
                db.Library.Add(new UserLibraryItem { UserId = userId, GameId = gameId });
        }
    }

    await db.SaveChangesAsync();
    return Results.Ok(new { ok = true });
});

app.Run();
