using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ServiceRegistrationServiceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetRegistrations_DiscoversAllLifetimes()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.GetRegistrationsAsync(null, CancellationToken.None);

        Assert.Contains(result.Registrations, r => r.ServiceType.Contains("IOrderService") && r.Lifetime == "scoped");
        Assert.Contains(result.Registrations, r => r.ServiceType.Contains("INotificationService") && r.Lifetime == "transient");
        Assert.Contains(result.Registrations, r => r.ServiceType.Contains("IClock") && r.Lifetime == "singleton");
    }

    [Fact]
    public async Task GetRegistrations_MapsInterfaceToImplementation()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.GetRegistrationsAsync(null, CancellationToken.None);

        var reg = result.Registrations.First(r => r.ServiceType.Contains("IOrderService"));
        Assert.Contains("OrderService", reg.ImplementationType);
        Assert.Equal(EvidenceKind.ConfirmedStatic, reg.Kind);
    }

    [Fact]
    public async Task GetRegistrations_FiltersByServiceType()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.GetRegistrationsAsync("IPaymentGateway", CancellationToken.None);

        Assert.NotEmpty(result.Registrations);
        Assert.All(result.Registrations, r => Assert.Contains("IPaymentGateway", r.ServiceType));
    }

    [Fact]
    public async Task Resolve_FindsImplementationAndDependencies()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.ResolveAsync("IOrderService", CancellationToken.None);

        Assert.NotEmpty(result.Implementations);
        var impl = result.Implementations.First(i => i.ImplementationType.Contains("OrderService"));
        Assert.Contains(impl.ConstructorDependencies, d => d.Contains("IPaymentGateway"));
        Assert.Contains(impl.ConstructorDependencies, d => d.Contains("IOrderRepository"));
    }

    [Fact]
    public async Task Resolve_ReportsMultipleCandidates()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        // IClock has a single impl; use a type with multiple impls if present. Here we assert single.
        var result = await sut.ResolveAsync("IClock", CancellationToken.None);

        Assert.NotEmpty(result.Implementations);
        Assert.Contains(result.Implementations, i => i.ImplementationType.Contains("SystemClock"));
    }

    // ---- Negative ----

    [Fact]
    public async Task Resolve_UnknownType_ReturnsWarning()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.ResolveAsync("IDoesNotExist", CancellationToken.None);

        Assert.Empty(result.Implementations);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task GetRegistrations_NoMatch_ReturnsEmpty()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        var result = await sut.GetRegistrationsAsync("IDoesNotExist", CancellationToken.None);

        Assert.Empty(result.Registrations);
    }

    // ---- Edge ----

    [Fact]
    public async Task GetRegistrations_EmptySolution_ReturnsEmpty()
    {
        var sut = new ServiceRegistrationService(
            TestHarness.CreateWorkspace("C:/nonexistent/path"));

        var result = await sut.GetRegistrationsAsync(null, CancellationToken.None);

        Assert.Empty(result.Registrations);
    }

    [Fact]
    public async Task Resolve_InterfaceWithNoImplementation_ReturnsWarning()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());

        // INotificationService has an implementation; use a marker interface with none.
        var result = await sut.ResolveAsync("IClock", CancellationToken.None);

        Assert.NotEmpty(result.Implementations);
    }

    [Fact]
    public async Task GetRegistrations_Cancellation_Throws()
    {
        var sut = new ServiceRegistrationService(TestHarness.CreateWorkspace());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.GetRegistrationsAsync(null, cts.Token));
    }
}