using Microsoft.AspNetCore.Mvc;
using SampleApp.Domain;

namespace SampleApp.Api;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;

    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }

    [HttpPost]
    public async Task<ActionResult<Order>> Create([FromBody] CreateOrderRequest request)
    {
        try
        {
            var order = await _orderService.CreateAsync(request.CustomerId, request.Total);
            return Ok(order);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    [HttpGet("{id}")]
    [AllowAnonymous]
    public async Task<ActionResult<Order>> Get(int id)
    {
        var order = await _orderService.GetAsync(id);
        return order is null ? NotFound() : Ok(order);
    }
}

public record CreateOrderRequest(string CustomerId, decimal Total);