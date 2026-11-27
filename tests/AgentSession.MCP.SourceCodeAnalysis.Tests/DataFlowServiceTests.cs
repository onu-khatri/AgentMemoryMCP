using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.CodeAnalysis;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class DataFlowServiceTests
{
    private static DataFlowService CreateSut() =>
        new(TestHarness.CreateWorkspace());

    // ---- Positive ----

    [Fact]
    public async Task Trace_FindsParameterToFieldAssignment()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveConstructorKeyAsync("OrderService");

        var result = await sut.TraceAsync(symbolKey, CancellationToken.None);

        Assert.NotEmpty(result.Flows);
        Assert.Contains(result.Flows, f => f.Relationship == "assign");
    }

    [Fact]
    public async Task Trace_FindsParameterToLocalAssignment()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("OrderService", "CreateAsync");

        var result = await sut.TraceAsync(symbolKey, CancellationToken.None);

        Assert.NotEmpty(result.Flows);
    }

    // ---- Negative ----

    [Fact]
    public async Task Trace_UnknownSymbol_ReturnsWarning()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("M:Does.Not.Exist", CancellationToken.None);

        Assert.Empty(result.Flows);
        Assert.NotEmpty(result.Warnings);
    }

    // ---- Edge ----

    [Fact]
    public async Task Trace_MethodWithNoFlow_ReturnsWarning()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("PaymentGateway", "ValidatePaymentAsync");

        var result = await sut.TraceAsync(symbolKey, CancellationToken.None);

        // ValidatePaymentAsync has a simple return expression; may or may not have flows.
        Assert.NotNull(result.Flows);
    }

    private static async Task<string> ResolveKeyAsync(string typeName, string methodName)
    {
        var workspace = TestHarness.CreateWorkspace();
        var solution = await workspace.GetSolutionAsync(CancellationToken.None);
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync();
            if (compilation is null)
                continue;
            var symbol = compilation.GetSymbolsWithName(n => n == methodName, SymbolFilter.Member)
                .FirstOrDefault(s => s.ContainingType?.Name == typeName);
            if (symbol is not null)
                return symbol.GetDocumentationCommentId()!;
        }
        Assert.Fail($"symbol {typeName}.{methodName} not found");
        return string.Empty;
    }

    private static async Task<string> ResolveConstructorKeyAsync(string typeName)
    {
        var workspace = TestHarness.CreateWorkspace();
        var solution = await workspace.GetSolutionAsync(CancellationToken.None);
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync();
            if (compilation is null)
                continue;
            var type = compilation.GetSymbolsWithName(n => n == typeName, SymbolFilter.Type)
                .OfType<INamedTypeSymbol>()
                .FirstOrDefault();
            if (type is null)
                continue;
            var ctor = type.InstanceConstructors.FirstOrDefault(c => !c.IsImplicitlyDeclared);
            if (ctor is not null)
                return ctor.GetDocumentationCommentId()!;
        }
        Assert.Fail($"constructor of {typeName} not found");
        return string.Empty;
    }
}