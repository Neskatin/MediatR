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

        return null;
    }

    /// <summary>
    /// Gets the requests of a handler as they are declared, so they match the generated dispatch methods.
    /// </summary>
    /// <remarks>
    /// Dispatch is generated once per request declaration. A handler for a closed generic request, e.g. <c>Request&lt;int&gt;</c>,
    /// covers only part of it and has no target.
    /// </remarks>
    public static IEnumerable<PipelineTarget> GetHandlerPipelineTargets(INamedTypeSymbol typeSymbol)
        => GetRequestHandlerInterfaces(typeSymbol)
            .Select(static handlerInterface => handlerInterface.TypeArguments[0])
            .OfType<INamedTypeSymbol>()
            .Where(CoversRequestDeclaration)
            .Select(static requestType => GetPipelineTarget(requestType.OriginalDefinition))
            .OfType<PipelineTarget>();

    private static bool CoversRequestDeclaration(INamedTypeSymbol requestType)
    {
        var typeArguments = GetTypeArguments(requestType).ToArray();

        return typeArguments.All(static typeArgument => typeArgument is ITypeParameterSymbol)
            && typeArguments.Distinct(SymbolEqualityComparer.Default).Count() == typeArguments.Length;
    }

    private static IEnumerable<ITypeSymbol> GetTypeArguments(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.ContainingType is { } containingType
            ? GetTypeArguments(containingType).Concat(typeSymbol.TypeArguments)
            : typeSymbol.TypeArguments;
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

    public static IEnumerable<ITypeParameterSymbol> GetTypeParameters(INamedTypeSymbol typeSymbol)
    {
        return typeSymbol.ContainingType is { } containingType
            ? GetTypeParameters(containingType).Concat(typeSymbol.TypeParameters)
            : typeSymbol.TypeParameters;
    }

    public static string GetConstraints(IEnumerable<ITypeParameterSymbol> typeParameters)
    {
        var clauses = new List<string>();
        foreach (var parameter in typeParameters)
        {
            var constraints = GetConstraintTypes(parameter).ToArray();
            if (constraints.Length > 0)
            {
                var name = parameter.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
                clauses.Add($"where {name} : {string.Join(", ", constraints)}");
            }
        }

        return string.Join(" ", clauses);
    }

    private static IEnumerable<string> GetConstraintTypes(ITypeParameterSymbol parameter)
    {
        if (parameter.HasUnmanagedTypeConstraint)
        {
            yield return "unmanaged";
        }
        else if (parameter.HasValueTypeConstraint)
        {
            yield return "struct";
        }
        else if (parameter.HasReferenceTypeConstraint)
        {
            yield return parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class";
        }
        else if (parameter.HasNotNullConstraint)
        {
            yield return "notnull";
        }

        for (var index = 0; index < parameter.ConstraintTypes.Length; index++)
        {
            yield return parameter.ConstraintTypes[index]
                .WithNullableAnnotation(parameter.ConstraintNullableAnnotations[index])
                .ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat);
        }

        if (parameter.HasConstructorConstraint)
        {
            yield return "new()";
        }

        if (parameter.AllowsRefLikeType)
        {
            yield return "allows ref struct";
        }
    }

    /// <summary>
    /// Determines whether generated code can access both the request and its response type.
    /// </summary>
    public static bool CanDispatch(INamedTypeSymbol requestType, Compilation compilation)
        => IsAccessible(requestType, compilation)
            && (GetRequestResponseTypeSymbol(requestType) is not { } responseType || IsAccessible(responseType, compilation));

    /// <summary>
    /// Determines whether generated code can access a type, including its containing types and type arguments.
    /// </summary>
    public static bool IsAccessible(ITypeSymbol typeSymbol, Compilation compilation)
    {
        return typeSymbol switch
        {
            IArrayTypeSymbol arrayType => IsAccessible(arrayType.ElementType, compilation),
            INamedTypeSymbol namedType => !IsFileLocal(namedType)
                && compilation.IsSymbolAccessibleWithin(namedType.OriginalDefinition, compilation.Assembly)
                && (namedType.ContainingType is not { } containingType || IsAccessible(containingType, compilation))
                && namedType.TypeArguments.All(typeArgument => IsAccessible(typeArgument, compilation)),
            _ => true
        };
    }

    private static bool IsFileLocal(INamedTypeSymbol typeSymbol)
        => typeSymbol.IsFileLocal
            || (typeSymbol.ContainingType is { } containingType && IsFileLocal(containingType));

    /// <summary>
    /// Determines whether a public dispatch method can expose both the request and its response type.
    /// </summary>
    public static bool CanDispatchPublicly(INamedTypeSymbol requestType)
        => IsPublic(requestType)
            && (GetRequestResponseTypeSymbol(requestType) is not { } responseType || IsPublic(responseType));

    private static bool IsPublic(ITypeSymbol typeSymbol)
    {
        return typeSymbol switch
        {
            IArrayTypeSymbol arrayType => IsPublic(arrayType.ElementType),
            INamedTypeSymbol namedType => namedType.DeclaredAccessibility == Accessibility.Public
                && (namedType.ContainingType is not { } containingType || IsPublic(containingType))
                && namedType.TypeArguments.All(IsPublic),
            // Type parameters and dynamic have no accessibility of their own.
            _ => true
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
