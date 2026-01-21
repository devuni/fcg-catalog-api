using Catalog.API.Consumers;
using Catalog.API.DTOs;
using Catalog.API.Persistence;
using Contracts.Events;
using MassTransit;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<CatalogDbContext>(opt =>
{
    var cs = builder.Configuration.GetConnectionString("Default") ?? builder.Configuration["ConnectionStrings:Default"];
    opt.UseSqlite(cs);
});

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

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
    db.Database.EnsureCreated();
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok" }));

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
app.MapPost("/api/v1/library/purchase", async (PurchaseRequest req, CatalogDbContext db, IPublishEndpoint publish) =>
{
    var game = await db.Games.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.GameId);
    if (game is null) return Results.NotFound(new { message = "Game not found" });

    var orderId = Guid.NewGuid();
    await publish.Publish(new OrderPlacedEvent(orderId, req.UserId, req.GameId, game.Price));

    return Results.Accepted($"/api/v1/orders/{orderId}", new { orderId, req.UserId, req.GameId, price = game.Price });
});

// Library list
app.MapGet("/api/v1/library/{userId:guid}", async (Guid userId, CatalogDbContext db) =>
{
    var items = await db.Library.AsNoTracking().Where(x => x.UserId == userId).ToListAsync();
    return Results.Ok(items);
});

app.Run();
