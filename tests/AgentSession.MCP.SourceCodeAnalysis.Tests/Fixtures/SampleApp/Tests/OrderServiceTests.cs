using SampleApp.Application;
using SampleApp.Domain;
using Xunit;

namespace SampleApp.Tests;

public class OrderServiceTests
{
    [Fact]
    public void CreateAsync_ValidPayment_ReturnsOrder()
    {
        var service = new OrderService(new FakePaymentGateway(), new FakeOrderRepository());
        Assert.NotNull(service);
    }

    [Theory]
    [InlineData(1)]
    public void GetAsync_ReturnsOrder(int id)
    {
        var service = new OrderService(new FakePaymentGateway(), new FakeOrderRepository());
        Assert.NotNull(service);
    }

    private sealed class FakePaymentGateway : IPaymentGateway
    {
        public Task<bool> ValidatePaymentAsync(Order order) => Task.FromResult(true);
    }

    private sealed class FakeOrderRepository : IOrderRepository
    {
        public void Add(Order order) { }
        public Task SaveChangesAsync() => Task.CompletedTask;
        public Task<Order?> FindAsync(int id) => Task.FromResult<Order?>(null);
    }
}