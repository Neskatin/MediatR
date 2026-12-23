using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal static class RequestSymbolHelpers
{
    public static PipelineTarget? GetPipelineTarget(INamedTypeSymbol typeSymbol)
    {
        var responseType = GetRequestResponseTypeSymbol(typeSymbol);
        if (responseType is not null)
        {
            return new(typeSymbol, hasResponse: true, responseType);
        }

        if (ImplementsNonGenericRequest(typeSymbol))
        {
            return new(typeSymbol, hasResponse: false);
        }

        var handlerInterface = GetRequestHandlerInterfaces(typeSymbol).FirstOrDefault();

        return handlerInterface?.TypeArguments[0] is INamedTypeSymbol requestType
            ? new PipelineTarget(
                requestType,
                handlerInterface.TypeArguments.Length == 2,
                handlerInterface.TypeArguments.Length == 2 ? handlerInterface.TypeArguments[1] : null)
            : null;
    }

    public static string? GetRequestResponseType(INamedTypeSymbol typeSymbol)
        => GetRequestResponseTypeSymbol(typeSymbol)?.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat);

    private static ITypeSymbol? GetRequestResponseTypeSymbol(INamedTypeSymbol typeSymbol)
    {
        var requestInterface = typeSymbol.AllInterfaces
            .FirstOrDefault(static candidate =>
                candidate.IsGenericType
                && candidate.ConstructedFrom.ContainingNamespace.ToDisplayString() == "SecureHive.MediatR"
                && candidate.ConstructedFrom.MetadataName == "IRequest`1");

        return requestInterface?.TypeArguments[0];
    }

    public static bool ImplementsNonGenericRequest(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.AllInterfaces.Any(static candidate =>
            !candidate.IsGenericType
            && candidate.ContainingNamespace.ToDisplayString() == "SecureHive.MediatR"
            && candidate.MetadataName == "IRequest");
    }

    public static string GetTypeParameters(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.TypeParameters.Length == 0
            ? string.Empty
            : $"<{string.Join(", ", typeSymbol.TypeParameters.Select(parameter => parameter.Name))}>";
    }

    public static string GetConstraints(INamedTypeSymbol typeSymbol)
    {
        var constraints = typeSymbol.TypeParameters
            .Select(parameter => parameter.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat))
            .Select(constraint => constraint.Contains(" where ", StringComparison.Ordinal) ? constraint.Substring(constraint.IndexOf(" where ", StringComparison.Ordinal)) : string.Empty)
            .Where(constraint => constraint.Length > 0);

        return string.Join(" ", constraints);
    }

    public static string GetAccessibility(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.DeclaredAccessibility switch
        {
            Accessibility.Public => "public",
            Accessibility.Internal => "internal",
            Accessibility.Private => "private",
            Accessibility.Protected => "protected",
            Accessibility.ProtectedAndInternal => "private protected",
            Accessibility.ProtectedOrInternal => "protected internal",
            _ => "internal"
        };
    }

    public static IEnumerable<INamedTypeSymbol> GetRequestHandlerInterfaces(INamedTypeSymbol typeSymbol)
        => typeSymbol.AllInterfaces.Where(IsRequestHandlerInterface);

    private static bool IsRequestHandlerInterface(INamedTypeSymbol typeSymbol)
    {
        if (!typeSymbol.IsGenericType)
        {
            return false;
        }

        var constructedFrom = typeSymbol.ConstructedFrom;

        return constructedFrom.ContainingNamespace.ToDisplayString() == "SecureHive.MediatR"
            && constructedFrom.MetadataName is "IRequestHandler`1" or "IRequestHandler`2";
    }
}
