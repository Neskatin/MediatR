using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class HandlerDiagnosticsProvider
{
    public static IncrementalValueProvider<ImmutableArray<Diagnostic>> Collect(IncrementalGeneratorInitializationContext context)
        => context.CompilationProvider.Select(static (compilation, _) => Collect(compilation));

    private static ImmutableArray<Diagnostic> Collect(Compilation compilation)
    {
        var handlers = GetSourceTypes(compilation)
            .Where(static typeSymbol => typeSymbol is { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct })
            .GroupBy(static typeSymbol => typeSymbol, SymbolEqualityComparer.Default)
            .Select(static group => group.First())
            .SelectMany(static typeSymbol => RequestSymbolHelpers.GetRequestHandlerInterfaces(typeSymbol)
                .Select(handlerInterface => new HandlerRegistration(typeSymbol, handlerInterface)))
            .ToArray();

        return handlers
            .GroupBy(static handler => GetHandlerKey(handler.HandlerInterface), StringComparer.Ordinal)
            .Where(static group => group.Count() > 1)
            .Select(static group =>
            {
                var registrations = group
                    .OrderBy(static handler => handler.Implementation.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat), StringComparer.Ordinal)
                    .ToArray();

                var requestType = registrations[0].HandlerInterface.TypeArguments[0].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
                var handlerTypes = string.Join(", ", registrations.Select(static handler => handler.Implementation.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)));

                return Diagnostic.Create(
                    GeneratorDiagnostics.MultipleHandlersForRequest,
                    registrations[0].Implementation.Locations.FirstOrDefault(),
                    requestType,
                    handlerTypes);
            })
            .ToImmutableArray();
    }

    private static IEnumerable<INamedTypeSymbol> GetSourceTypes(Compilation compilation)
    {
        foreach (var syntaxTree in compilation.SyntaxTrees)
        {
            var semanticModel = compilation.GetSemanticModel(syntaxTree);
            var typeDeclarations = syntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>();

            foreach (var typeDeclaration in typeDeclarations)
            {
                if (semanticModel.GetDeclaredSymbol(typeDeclaration) is INamedTypeSymbol typeSymbol)
                {
                    yield return typeSymbol;
                }
            }
        }
    }

    private static string GetHandlerKey(INamedTypeSymbol handlerInterface)
    {
        var requestType = handlerInterface.TypeArguments[0].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
        var responseType = handlerInterface.TypeArguments.Length == 2
            ? handlerInterface.TypeArguments[1].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)
            : string.Empty;

        return $"{requestType}|{responseType}";
    }

    private sealed class HandlerRegistration
    {
        public HandlerRegistration(INamedTypeSymbol implementation, INamedTypeSymbol handlerInterface)
        {
            Implementation = implementation;
            HandlerInterface = handlerInterface;
        }

        public INamedTypeSymbol Implementation { get; }

        public INamedTypeSymbol HandlerInterface { get; }
    }
}
