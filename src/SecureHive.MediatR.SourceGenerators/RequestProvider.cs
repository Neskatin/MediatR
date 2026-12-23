using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class RequestProvider
{
    public static IncrementalValueProvider<(ImmutableArray<RequestType> Requests, ImmutableArray<Diagnostic> Diagnostics)> Collect(
        IncrementalGeneratorInitializationContext context)
    {
        return context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax,
                static (syntaxContext, _) => Create(syntaxContext))
            .Where(static result => result.Request is not null || result.Diagnostic is not null)
            .Collect()
            .Select(static (results, _) => (
                results.Select(static result => result.Request)
                    .OfType<RequestType>()
                    .GroupBy(static request => request.FullTypeName, StringComparer.Ordinal)
                    .Select(static group => group.First())
                    .OrderBy(static request => request.FullTypeName, StringComparer.Ordinal)
                    .ToImmutableArray(),
                results.Select(static result => result.Diagnostic)
                    .OfType<Diagnostic>()
                    .Distinct()
                    .ToImmutableArray()));
    }

    private static (RequestType? Request, Diagnostic? Diagnostic) Create(GeneratorSyntaxContext context)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node) is not INamedTypeSymbol typeSymbol
            || typeSymbol is { IsAbstract: true })
        {
            return default;
        }

        var responseType = RequestSymbolHelpers.GetRequestResponseType(typeSymbol);
        if (responseType is null && !RequestSymbolHelpers.ImplementsNonGenericRequest(typeSymbol))
        {
            return default;
        }

        var fullTypeName = typeSymbol.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
        var compilation = context.SemanticModel.Compilation;
        if (RequestSymbolHelpers.IsFileLocal(typeSymbol) || !compilation.IsSymbolAccessibleWithin(typeSymbol, compilation.Assembly))
        {
            return (null, Diagnostic.Create(GeneratorDiagnostics.InaccessibleRequest, typeSymbol.Locations.FirstOrDefault(), fullTypeName));
        }

        var typeParameters = RequestSymbolHelpers.GetTypeParameters(typeSymbol).ToArray();
        var parameterList = typeParameters.Length == 0
            ? string.Empty
            : $"<{string.Join(", ", typeParameters.Select(static parameter => parameter.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)))}>";

        return (new(
            parameterList,
            RequestSymbolHelpers.GetConstraints(typeParameters),
            RequestSymbolHelpers.CanDispatchPublicly(typeSymbol) ? "public" : "internal",
            fullTypeName,
            responseType), null);
    }
}
