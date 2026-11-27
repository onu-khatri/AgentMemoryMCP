using SampleApp.Domain;

namespace SampleApp.Application;

public class OrderService : IOrderService
{
    private readonly IPaymentGateway _paymentGateway;
    private readonly IOrderRepository _orderRepository;

    public OrderService(IPaymentGateway paymentGateway, IOrderRepository orderRepository)
    {
        _paymentGateway = paymentGateway;
        _orderRepository = orderRepository;
    }

    public async Task<Order> CreateAsync(string customerId, decimal total)
    {
        var order = new Order { CustomerId = customerId, Total = total };
        var valid = await _paymentGateway.ValidatePaymentAsync(order);
        if (!valid)
            throw new InvalidOperationException("Insufficient stock");
        _orderRepository.Add(order);
        await _orderRepository.SaveChangesAsync();
        return order;
    }

    public Task<Order?> GetAsync(int id)
    {
        return _orderRepository.FindAsync(id);
    }
}

public class PaymentGateway : IPaymentGateway
{
    public Task<bool> ValidatePaymentAsync(Order order)
    {
        return Task.FromResult(order.Total > 0);
    }
}