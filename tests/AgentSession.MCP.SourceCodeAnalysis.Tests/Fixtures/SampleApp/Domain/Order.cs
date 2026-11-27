namespace SampleApp.Domain;

public class Order
{
    public int Id { get; set; }
    public string CustomerId { get; set; } = string.Empty;
    public decimal Total { get; set; }
}

public interface IOrderService
{
    Task<Order> CreateAsync(string customerId, decimal total);
    Task<Order?> GetAsync(int id);
}

public interface IPaymentGateway
{
    Task<bool> ValidatePaymentAsync(Order order);
}

public interface IOrderRepository
{
    void Add(Order order);
    Task SaveChangesAsync();
    Task<Order?> FindAsync(int id);
}

public interface INotificationService
{
    Task NotifyAsync(Order order);
}

public interface IClock
{
    DateTimeOffset UtcNow { get; }
}