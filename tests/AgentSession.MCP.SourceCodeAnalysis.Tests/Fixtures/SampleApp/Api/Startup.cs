using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SampleApp.Api;

public static class Startup
{
    public static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var timeout = configuration.GetSection("Payments:Timeout").Value;
        var connectionString = configuration.GetConnectionString("Default");
        services.AddSampleAppServices();
    }

    public static void Configure(IApplicationBuilder app)
    {
        app.UseExceptionHandler("/error");
    }
}