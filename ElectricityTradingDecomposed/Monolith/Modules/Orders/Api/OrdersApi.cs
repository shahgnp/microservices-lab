using System.ComponentModel.DataAnnotations;
using ElectricityTradingPlatform.Modules.Orders;
using Microsoft.AspNetCore.Mvc;

namespace ElectricityTradingPlatform.Modules.Orders.Api;

public static class OrdersApi
{
    public static IEndpointRouteBuilder MapOrdersApi(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/orders");

        group.MapGet("/", async (OrderService orders) =>
            TypedResults.Ok(await orders.GetSubmittedAsync()));

        group.MapPost("/", async (
            [FromBody] CreateOrderRequest request,
            OrderService orders,
            CancellationToken cancellationToken) =>
        {
            var order = await orders.SubmitOrderAsync(
                request.Trader ?? string.Empty,
                request.Commodity,
                request.Volume,
                request.Price,
                request.Side);

            if (order is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["order"] = new[] { "Order value exceeds the configured trading limit." }
                });
            }

            return Results.Created($"/orders/{order.Id}", order);
        });

        return routes;
    }

    public sealed class CreateOrderRequest
    {
        [Required]
        public string? Trader { get; set; }

        [Required]
        public string Commodity { get; set; } = string.Empty;

        [Range(0, double.MaxValue)]
        public decimal Volume { get; set; }

        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        public OrderSide Side { get; set; }
    }
}
