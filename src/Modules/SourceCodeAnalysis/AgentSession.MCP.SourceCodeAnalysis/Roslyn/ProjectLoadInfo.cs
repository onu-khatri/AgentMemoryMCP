using System.Xml.Linq;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

public sealed record PackageReferenceInfo(string Id, string? Version);

public sealed record ProjectReferenceInfo(string Path);

public sealed record CompileItemInfo(string? Include, string? Remove, string? Link);

/// <summary>
/// Normalized, offline project metadata. Parsed from the csproj/props files only; no MSBuild
/// evaluation, restore, build, or target execution.
/// </summary>
public sealed record ProjectLoadInfo(
    string ProjectPath,
    string ProjectDirectory,
    string Name,
    string AssemblyName,
    string? RootNamespace,
    string? Sdk,
    string? TargetFramework,
    IReadOnlyList<string> TargetFrameworks,
    string OutputType,
    bool ImplicitUsings,
    string? Nullable,
    string? LangVersion,
    IReadOnlyList<string> DefineConstants,
    IReadOnlyList<ProjectReferenceInfo> ProjectReferences,
    IReadOnlyList<PackageReferenceInfo> PackageReferences,
    IReadOnlyList<string> FrameworkReferences,
    IReadOnlyList<string> ReferencePaths,
    IReadOnlyList<CompileItemInfo> CompileItems,
    IReadOnlyList<string> UsingIncludes,
    IReadOnlyList<string> UsingRemoves,
    string ProjectAssetsPath,
    bool HasProjectAssets,
    bool IsTestProject,
    IReadOnlyList<string> Warnings)
{
    public static ProjectLoadInfo Load(
        string projectPath,
        IReadOnlyDictionary<string, string>? centralPackageVersions = null)
    {
        var fullPath = Path.GetFullPath(projectPath);
        var dir = Path.GetDirectoryName(fullPath)!;
        var warnings = new List<string>();
        XDocument document;
        try
        {
            document = XDocument.Load(fullPath, LoadOptions.PreserveWhitespace);
        }
        catch (Exception ex)
        {
            return CreateBroken(fullPath, dir, $"{Path.GetFileName(fullPath)} could not be parsed: {ex.Message}");
        }

        var root = document.Root;
        if (root is null)
            return CreateBroken(fullPath, dir, $"{Path.GetFileName(fullPath)} has no root element");

        var sdkAttr = root.Attribute("Sdk")?.Value;
        var sdkElement = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Sdk")?.Attribute("Name")?.Value;
        var sdk = sdkAttr ?? sdkElement;
        var properties = root.Elements().Where(e => e.Name.LocalName == "PropertyGroup")
            .SelectMany(g => g.Elements())
            .GroupBy(e => e.Name.LocalName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last().Value.Trim(), StringComparer.OrdinalIgnoreCase);

        string? Property(string name) => properties.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;

        var targetFrameworks = (Property("TargetFrameworks") ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var targetFramework = Property("TargetFramework");
        if (targetFramework is null && targetFrameworks.Count > 0)
            targetFramework = targetFrameworks[0];
        if (targetFrameworks.Count == 0 && targetFramework is not null)
            targetFrameworks.Add(targetFramework);
        if (targetFrameworks.Count > 1)
            warnings.Add($"{Path.GetFileName(fullPath)} targets {targetFrameworks.Count} frameworks; using {targetFramework}");

        var name = Path.GetFileNameWithoutExtension(fullPath);
        var assemblyName = Property("AssemblyName") ?? name;
        var rootNamespace = Property("RootNamespace") ?? name;
        var outputType = Property("OutputType") ?? "Library";
        var implicitUsings = IsEnabled(Property("ImplicitUsings"));
        var nullable = Property("Nullable");
        var langVersion = Property("LangVersion");
        var defines = SplitList(Property("DefineConstants"));

        var projectRefs = root.Descendants()
            .Where(e => e.Name.LocalName == "ProjectReference")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => new ProjectReferenceInfo(Path.GetFullPath(Path.Combine(dir, v!))))
            .ToList();

        var packageRefs = new List<PackageReferenceInfo>();
        foreach (var reference in root.Descendants().Where(e => e.Name.LocalName == "PackageReference"))
        {
            var id = reference.Attribute("Include")?.Value;
            if (string.IsNullOrWhiteSpace(id))
                continue;
            var version = reference.Attribute("Version")?.Value
                          ?? reference.Elements().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value;
            if (string.IsNullOrWhiteSpace(version)
                && centralPackageVersions is not null
                && centralPackageVersions.TryGetValue(id, out var centralVersion))
                version = centralVersion;
            packageRefs.Add(new PackageReferenceInfo(id, version));
        }

        var frameworkRefs = root.Descendants()
            .Where(e => e.Name.LocalName == "FrameworkReference")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => v!)
            .ToList();

        var referencePaths = new List<string>();
        foreach (var reference in root.Descendants().Where(e => e.Name.LocalName == "Reference"))
        {
            var hint = reference.Elements().FirstOrDefault(e => e.Name.LocalName == "HintPath")?.Value;
            var include = reference.Attribute("Include")?.Value;
            if (!string.IsNullOrWhiteSpace(hint))
                referencePaths.Add(Path.GetFullPath(Path.Combine(dir, hint)));
            else if (!string.IsNullOrWhiteSpace(include) && Path.IsPathRooted(include))
                referencePaths.Add(Path.GetFullPath(include));
        }

        var compileItems = root.Descendants()
            .Where(e => e.Name.LocalName == "Compile")
            .Select(e => new CompileItemInfo(
                e.Attribute("Include")?.Value,
                e.Attribute("Remove")?.Value,
                e.Attribute("Link")?.Value))
            .ToList();

        var usingIncludes = root.Descendants()
            .Where(e => e.Name.LocalName == "Using" && e.Attribute("Include") is not null)
            .Select(e => e.Attribute("Include")!.Value)
            .ToList();
        var usingRemoves = root.Descendants()
            .Where(e => e.Name.LocalName == "Using" && e.Attribute("Remove") is not null)
            .Select(e => e.Attribute("Remove")!.Value)
            .ToList();

        var assetsPath = Path.Combine(dir, "obj", "project.assets.json");
        var isTest = packageRefs.Any(p => p.Id.Equals("Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase)
                                         || p.Id.Equals("xunit", StringComparison.OrdinalIgnoreCase)
                                         || p.Id.Equals("nunit", StringComparison.OrdinalIgnoreCase)
                                         || p.Id.Equals("MSTest.TestFramework", StringComparison.OrdinalIgnoreCase));

        return new ProjectLoadInfo(
            fullPath, dir, name, assemblyName, rootNamespace, sdk, targetFramework, targetFrameworks,
            outputType, implicitUsings, nullable, langVersion, defines, projectRefs, packageRefs,
            frameworkRefs, referencePaths, compileItems, usingIncludes, usingRemoves, assetsPath,
            File.Exists(assetsPath), isTest, warnings);
    }

    public static IReadOnlyDictionary<string, string> LoadCentralPackageVersions(string solutionRoot)
    {
        var props = Path.Combine(solutionRoot, "Directory.Packages.props");
        if (!File.Exists(props))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var doc = XDocument.Load(props, LoadOptions.PreserveWhitespace);
            return doc.Descendants()
                .Where(e => e.Name.LocalName == "PackageVersion" && e.Attribute("Include") is not null)
                .GroupBy(e => e.Attribute("Include")!.Value, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    g => g.Key,
                    g => g.Last().Attribute("Version")?.Value
                         ?? g.Last().Elements().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value
                         ?? string.Empty,
                    StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static ProjectLoadInfo CreateBroken(string path, string dir, string warning) =>
        new(path, dir, Path.GetFileNameWithoutExtension(path), Path.GetFileNameWithoutExtension(path), null,
            null, null, [], "Library", false, null, null, [], [], [], [], [], [], [], [],
            Path.Combine(dir, "obj", "project.assets.json"), false, false, [warning]);

    private static bool IsEnabled(string? value) =>
        value is not null && (value.Equals("enable", StringComparison.OrdinalIgnoreCase)
                              || value.Equals("true", StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<string> SplitList(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
