using System.ComponentModel.DataAnnotations;
using ElectricityTradingPlatform.Modules.Orders;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace ElectricityTradingPlatform.Pages.Orders;

public class CreateModel : PageModel
{
    private readonly OrderService _orders;
    private readonly ILogger<CreateModel> _logger;

    public CreateModel(OrderService orders, ILogger<CreateModel> logger)
    {
        _orders = orders;
        _logger = logger;
    }

    [BindProperty]
    public OrderForm Form { get; set; } = new();

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var order = await _orders.SubmitOrderAsync(
            Form.Trader ?? string.Empty,
            Form.Commodity,
            Form.Volume,
            Form.Price,
            Form.Side);

        if (order is null)
        {
            ModelState.AddModelError(string.Empty,
                "Order value exceeds the configured trading limit.");
            return Page();
        }

        _logger.LogInformation("Order {OrderId} submitted by {Trader}", order.Id, order.Trader);
        return RedirectToPage("/Orders/Details", new { id = order.Id });
    }

    public sealed class OrderForm
    {
        [Required]
        public string? Trader { get; set; }

        [Required]
        public string Commodity { get; set; } = string.Empty;

        [Range(0.1, double.MaxValue)]
        public decimal Volume { get; set; }

        [Range(0.01, double.MaxValue)]
        public decimal Price { get; set; }

        public OrderSide Side { get; set; }
    }
}
