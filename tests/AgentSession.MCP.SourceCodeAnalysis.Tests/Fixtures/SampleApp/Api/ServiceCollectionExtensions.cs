using Microsoft.Extensions.DependencyInjection;
using SampleApp.Domain;

namespace SampleApp.Api;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSampleAppServices(this IServiceCollection services)
    {
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentGateway, PaymentGateway>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddTransient<INotificationService, NotificationService>();
        services.AddSingleton<IClock, SystemClock>();
        return services;
    }
}