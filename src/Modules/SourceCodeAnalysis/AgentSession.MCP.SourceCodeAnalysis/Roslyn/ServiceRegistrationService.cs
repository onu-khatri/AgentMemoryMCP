using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Discovers ASP.NET Core DI registrations (AddScoped/AddTransient/AddSingleton) and
/// resolves an injected interface to candidate implementations via constructor injection.
/// </summary>
public sealed class ServiceRegistrationService(SolutionWorkspace workspace)
{
    private readonly SolutionWorkspace _workspace = workspace;

    public Task<ServiceRegistrationsDto> GetRegistrationsAsync(string? serviceFilter, CancellationToken ct) =>
        GetRegistrationsAsync(serviceFilter, implementationFilter: null, ct);

    public async Task<ServiceRegistrationsDto> GetRegistrationsAsync(
        string? serviceFilter, string? implementationFilter, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var registrations = new List<ServiceRegistrationDto>();
        var warnings = new List<string>();

        foreach (var document in solution.Projects.SelectMany(p => p.Documents))
        {
            ct.ThrowIfCancellationRequested();
            var root = await document.GetSyntaxRootAsync(ct);
            if (root is null)
                continue;
            var model = await document.GetSemanticModelAsync(ct);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = GetMethodName(invocation);
                if (methodName is not ("AddScoped" or "AddTransient" or "AddSingleton"
                    or "TryAddScoped" or "TryAddTransient" or "TryAddSingleton"
                    or "AddKeyedScoped" or "AddKeyedTransient" or "AddKeyedSingleton"
                    or "AddHttpClient"))
                    continue;
                if (!IsServiceCollectionReceiver(invocation, model))
                    continue;

                var lifetime = methodName switch
                {
                    "AddScoped" or "TryAddScoped" or "AddKeyedScoped" => "scoped",
                    "AddTransient" or "TryAddTransient" or "AddKeyedTransient" => "transient",
                    _ => "singleton"
                };

                var (serviceType, implementationType, kind) = ParseRegistration(invocation);

                if (!string.IsNullOrWhiteSpace(serviceFilter)
                    && !serviceType.Contains(serviceFilter, StringComparison.OrdinalIgnoreCase)
                    && !(implementationType?.Contains(serviceFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                    continue;
                if (!string.IsNullOrWhiteSpace(implementationFilter)
                    && !(implementationType?.Contains(implementationFilter, StringComparison.OrdinalIgnoreCase) ?? false))
                    continue;

                var span = invocation.GetLocation().GetMappedLineSpan();
                registrations.Add(new ServiceRegistrationDto(
                    serviceType, implementationType, lifetime,
                    document.FilePath ?? string.Empty,
                    span.StartLinePosition.Line + 1,
                    span.StartLinePosition.Character + 1,
                    kind,
                    kind == EvidenceKind.Inferred ? "registration via generic/conditional form" : null));
            }
        }

        return new ServiceRegistrationsDto(
            registrations.OrderBy(r => r.ServiceType, StringComparer.Ordinal).ToList(),
            warnings);
    }

    public async Task<ServiceResolutionDto> ResolveAsync(string serviceType, CancellationToken ct)
    {
        var solution = await _workspace.GetSolutionAsync(ct);
        var implementations = new List<ServiceImplementationDto>();
        var warnings = new List<string>();

        // Find the interface symbol (by name; symbols from different compilations are not reference-equal).
        var interfaceSymbol = await FindTypeSymbolAsync(solution, serviceType, ct);
        if (interfaceSymbol is null)
            return new ServiceResolutionDto(serviceType, [], [$"type '{serviceType}' not found in solution"]);

        // Find implementations (types that implement the interface) across all projects.
        foreach (var project in solution.Projects)
        {
            var compilation = await _workspace.GetCompilationAsync(project, ct);
            if (compilation is null)
                continue;

            foreach (var type in compilation.GetSymbolsWithName(_ => true, SymbolFilter.Type))
            {
                if (type is not INamedTypeSymbol named || named.TypeKind != TypeKind.Class)
                    continue;
                if (named.IsAbstract)
                    continue;
                var typeFile = named.Locations.FirstOrDefault(l => l.IsInSource)?.GetMappedLineSpan().Path;
                if (IsTestType(project.Name, typeFile))
                    continue;
                // Compare by interface display name (cross-compilation safe).
                if (!named.AllInterfaces.Any(i => i.ToDisplayString() == interfaceSymbol.ToDisplayString() || i.Name == interfaceSymbol.Name))
                    continue;

                var ctor = named.Constructors.FirstOrDefault(c => !c.IsStatic);
                var dependencies = ctor?.Parameters
                    .Select(p => p.Type.ToDisplayString())
                    .ToList() ?? [];

                var loc = named.Locations.FirstOrDefault(l => l.IsInSource);
                var span = loc?.GetMappedLineSpan();
                implementations.Add(new ServiceImplementationDto(
                    named.ToDisplayString(),
                    span?.Path ?? string.Empty,
                    (span?.StartLinePosition.Line ?? -1) + 1,
                    (span?.StartLinePosition.Character ?? -1) + 1,
                    EvidenceKind.ConfirmedStatic,
                    dependencies));
            }
        }

        if (implementations.Count == 0)
        {
            var registrations = await GetRegistrationsAsync(serviceType, implementationFilter: null, ct);
            foreach (var registration in registrations.Registrations.Where(r =>
                         !string.IsNullOrWhiteSpace(r.ImplementationType)
                         && (r.ServiceType.Contains(serviceType, StringComparison.OrdinalIgnoreCase)
                             || serviceType.Contains(r.ServiceType, StringComparison.OrdinalIgnoreCase))))
            {
                if (implementations.Any(i => i.ImplementationType == registration.ImplementationType))
                    continue;
                implementations.Add(new ServiceImplementationDto(
                    registration.ImplementationType!,
                    registration.File,
                    registration.Line,
                    registration.Column,
                    registration.Kind,
                    [],
                    "resolved from DI registration, not constructor scanning"));
            }
        }

        if (implementations.Count == 0)
            warnings.Add($"no concrete implementation of '{serviceType}' found");
        else if (implementations.Count > 1)
            warnings.Add($"{implementations.Count} candidate implementations found; runtime selection depends on DI registration");

        return new ServiceResolutionDto(serviceType, implementations, warnings);
    }

    private static bool IsTestType(string? project, string? file) =>
        project?.Contains("Test", StringComparison.OrdinalIgnoreCase) ?? false;

    private static bool IsServiceCollectionReceiver(InvocationExpressionSyntax invocation, SemanticModel? model)
    {
        if (model is null || invocation.Expression is not MemberAccessExpressionSyntax member)
            return true;
        var type = model.GetTypeInfo(member.Expression).Type as INamedTypeSymbol;
        if (type is null || type.TypeKind == TypeKind.Error)
            return true;
        return type.Name == "IServiceCollection"
               || type.AllInterfaces.Any(i => i.Name == "IServiceCollection")
               || type.Name.Contains("ServiceCollection", StringComparison.OrdinalIgnoreCase);
    }

    private static (string ServiceType, string? ImplementationType, EvidenceKind Kind) ParseRegistration(
        InvocationExpressionSyntax invocation)
    {
        // Generic form: AddScoped<TService, TImplementation>() — types are in the generic name's type argument list.
        if (invocation.Expression is MemberAccessExpressionSyntax { Name: GenericNameSyntax genericName }
            && genericName.TypeArgumentList.Arguments.Count > 0)
        {
            var genericArgs = genericName.TypeArgumentList.Arguments.Select(a => a.ToString()).ToList();
            if (genericArgs.Count >= 2)
                return (genericArgs[0], genericArgs[1], EvidenceKind.ConfirmedStatic);
            return (genericArgs[0], null, EvidenceKind.Inferred);
        }

        // Non-generic form: AddScoped(typeof(TService), typeof(TImplementation)) or AddScoped(typeof(TService), factory).
        var args = invocation.ArgumentList.Arguments;
        if (args.Count == 0)
            return ("unknown", null, EvidenceKind.Unresolved);

        var first = args[0].Expression;
        var firstType = ExtractTypeName(first);

        if (args.Count >= 2)
        {
            var secondType = ExtractTypeName(args[1].Expression);
            if (secondType is not null)
                return (firstType ?? "unknown", secondType, EvidenceKind.ConfirmedStatic);
        }

        if (firstType is not null)
            return (firstType, null, EvidenceKind.Inferred);

        return ("unknown", null, EvidenceKind.Unresolved);
    }

    private static string? ExtractTypeName(ExpressionSyntax expression) => expression switch
    {
        TypeOfExpressionSyntax typeOf => typeOf.Type.ToString(),
        GenericNameSyntax generic => generic.ToString(),
        IdentifierNameSyntax identifier => identifier.Identifier.Text,
        _ => expression.ToString()
    };

    private static string? GetMethodName(InvocationExpressionSyntax invocation) =>
        invocation.Expression switch
        {
            MemberAccessExpressionSyntax member => member.Name.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            _ => null
        };

    private static async Task<INamedTypeSymbol?> FindTypeSymbolAsync(Solution solution, string typeName, CancellationToken ct)
    {
        var simpleName = typeName.Contains('.') ? typeName[(typeName.LastIndexOf('.') + 1)..] : typeName;
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync(ct);
            if (compilation is null)
                continue;
            var match = compilation.GetSymbolsWithName(n => n == simpleName, SymbolFilter.Type)
                .OfType<INamedTypeSymbol>()
                .FirstOrDefault();
            if (match is not null)
                return match;

            foreach (var reference in compilation.References.OfType<PortableExecutableReference>())
            {
                if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol assembly)
                    continue;
                var referenced = FindType(assembly.GlobalNamespace, simpleName);
                if (referenced is not null)
                    return referenced;
            }
        }
        return null;
    }

    private static INamedTypeSymbol? FindType(INamespaceSymbol ns, string name)
    {
        foreach (var type in ns.GetTypeMembers(name))
            return type;
        foreach (var child in ns.GetNamespaceMembers())
        {
            var match = FindType(child, name);
            if (match is not null)
                return match;
        }
        return null;
    }
}
