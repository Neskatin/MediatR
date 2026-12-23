using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class RequestProvider
{
    public static IncrementalValueProvider<ImmutableArray<RequestType>> Collect(IncrementalGeneratorInitializationContext context)
    {
        return context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax,
                static (syntaxContext, _) => Create(syntaxContext))
            .Where(static request => request is not null)
            .Collect()
            .Select(static (requests, _) => requests
                .Where(static request => request is not null)
                .Select(static request => request!)
                .GroupBy(static request => request.FullTypeName, StringComparer.Ordinal)
                .Select(static group => group.First())
                .OrderBy(static request => request.FullTypeName, StringComparer.Ordinal)
                .ToImmutableArray());
    }

    private static RequestType? Create(GeneratorSyntaxContext context)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node) is not INamedTypeSymbol typeSymbol
            || typeSymbol is { IsAbstract: true })
        {
            return null;
        }

        var responseType = RequestSymbolHelpers.GetRequestResponseType(typeSymbol);
        if (responseType is null && !RequestSymbolHelpers.ImplementsNonGenericRequest(typeSymbol))
        {
            return null;
        }

        return new(
            RequestSymbolHelpers.GetTypeParameters(typeSymbol),
            RequestSymbolHelpers.GetConstraints(typeSymbol),
            RequestSymbolHelpers.GetAccessibility(typeSymbol),
            typeSymbol.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
            responseType);
    }
}
