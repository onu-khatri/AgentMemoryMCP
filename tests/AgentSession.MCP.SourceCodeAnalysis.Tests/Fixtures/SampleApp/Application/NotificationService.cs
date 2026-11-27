using SampleApp.Domain;

namespace SampleApp.Application;

public class NotificationService : INotificationService
{
    public Task NotifyAsync(Order order)
    {
        return Task.CompletedTask;
    }
}

public class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}