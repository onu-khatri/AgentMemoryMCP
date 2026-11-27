using SampleApp.Domain;

namespace SampleApp.Application;

public partial class OrderRepository : IOrderRepository
{
    private readonly AppDbContext _dbContext;

    public OrderRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void Add(Order order)
    {
        _dbContext.Orders.Add(order);
    }

    public Task SaveChangesAsync()
    {
        return _dbContext.SaveChangesAsync();
    }

    public Task<Order?> FindAsync(int id)
    {
        return _dbContext.Orders.FindAsync(id).AsTask();
    }

    public void UpdateTotal(int id, decimal total)
    {
        _dbContext.Orders.Where(o => o.Id == id).ExecuteUpdate(s => s.SetProperty(o => o.Total, total));
    }

    public void Delete(int id)
    {
        _dbContext.Orders.Where(o => o.Id == id).ExecuteDelete();
    }
}