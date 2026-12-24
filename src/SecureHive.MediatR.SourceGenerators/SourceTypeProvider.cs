using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal static class SourceTypeProvider
{
    /// <summary>
    /// Gets each concrete class and struct declared in the compilation once, including nested types.
    /// </summary>
    public static IEnumerable<INamedTypeSymbol> GetConcreteTypes(Compilation compilation, CancellationToken cancellationToken)
        => GetTypes(compilation.SourceModule.GlobalNamespace, cancellationToken)
            .Where(static typeSymbol => typeSymbol is { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct });

    private static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceOrTypeSymbol container, CancellationToken cancellationToken)
    {
        foreach (var member in container.GetMembers().OfType<INamespaceOrTypeSymbol>())
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (member is INamedTypeSymbol typeSymbol)
            {
                yield return typeSymbol;
            }

            foreach (var nestedType in GetTypes(member, cancellationToken))
            {
                yield return nestedType;
            }
        }
    }
}
