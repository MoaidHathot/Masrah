using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

// Read metadata rather than loading the packages into the web client. Includes generated
// members, nested types, extension methods, overloads, optional arguments and enum values.
var packages = File.ReadAllLines("tools/package-ids.txt");
var libraries = packages.Where(id => id is not ("Masrah.DevTools" or "Masrah.Playground" or "Masrah.Pulse" or "Masrah.Templates" or "Masrah.Analyzers"));
var assemblies = libraries.ToDictionary(id => id, id => MetadataReference.CreateFromFile(
    Path.GetFullPath($"src/{id}/bin/Release/net10.0/{id}.dll")));
var runtime = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
var compilation = CSharpCompilation.Create("Docs", references: assemblies.Values.Cast<MetadataReference>()
    .Concat(runtime.Select(path => MetadataReference.CreateFromFile(path))));
var format = new SymbolDisplayFormat(
    typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
    genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
    memberOptions: SymbolDisplayMemberOptions.IncludeParameters | SymbolDisplayMemberOptions.IncludeType |
        SymbolDisplayMemberOptions.IncludeModifiers | SymbolDisplayMemberOptions.IncludeContainingType,
    parameterOptions: SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeType |
        SymbolDisplayParameterOptions.IncludeDefaultValue | SymbolDisplayParameterOptions.IncludeParamsRefOut,
    miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);
var entries = new List<string[]>();
foreach (var (package, reference) in assemblies)
{
    var assembly = (IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(reference)!;
    Visit(assembly.GlobalNamespace, package);
}
void Visit(INamespaceOrTypeSymbol parent, string package)
{
    foreach (var member in parent.GetMembers())
    {
        if (member is INamespaceSymbol ns) { Visit(ns, package); continue; }
        if (member.DeclaredAccessibility != Accessibility.Public || member.Name.StartsWith('<')) continue;
        if (member is IMethodSymbol { AssociatedSymbol: not null } or IFieldSymbol { IsImplicitlyDeclared:true }) continue;
        entries.Add([package, member.ContainingNamespace.ToDisplayString(), member.ToDisplayString(format)]);
        if (member is INamedTypeSymbol type) Visit(type, package);
    }
}
if (entries.Count < 500) throw new InvalidOperationException("Incomplete reference assemblies");
File.WriteAllText(args[0], JsonSerializer.Serialize(new { packages, entries = entries.OrderBy(e => e[2], StringComparer.Ordinal) }));
Console.WriteLine($"Indexed {entries.Count} public symbols from {assemblies.Count} libraries.");
