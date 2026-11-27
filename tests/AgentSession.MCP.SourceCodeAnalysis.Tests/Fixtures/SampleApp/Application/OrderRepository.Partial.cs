using SampleApp.Domain;

namespace SampleApp.Application;

public partial class OrderRepository
{
    // Overload of FindAsync demonstrating method overloads.
    public Task<Order?> FindAsync(string customerId)
    {
        return _dbContext.Orders.FirstOrDefaultAsync(o => o.CustomerId == customerId);
    }
}