using SampleApp.Domain;

namespace SampleApp.Api;

public static class MinimalApiEndpoints
{
    public static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/api/products/{id}", (int id, IOrderService service) => service.GetAsync(id));
    }
}