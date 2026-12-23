using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class PipelineBehaviorProvider
{
    public static IncrementalValueProvider<ImmutableArray<PipelineBehaviorType>> Collect(IncrementalGeneratorInitializationContext context)
        => context.CompilationProvider.Select(static (compilation, _) => Collect(compilation));

    private static ImmutableArray<PipelineBehaviorType> Collect(Compilation compilation)
    {
        var typeSymbols = GetSourceTypes(compilation)
            .Where(static typeSymbol => typeSymbol is { IsAbstract: false, TypeKind: TypeKind.Class or TypeKind.Struct })
            .ToArray();

        var requests = typeSymbols
            .Select(static typeSymbol => RequestSymbolHelpers.GetPipelineTarget(typeSymbol))
            .Where(static target => target is not null)
            .Select(static target => target!)
            .GroupBy(static target => target.RequestType, SymbolEqualityComparer.Default)
            .Select(static group => group.First())
            .ToArray();

        var attributedBehaviors = typeSymbols
            .SelectMany(CreateAttributedBehaviors)
            .ToArray();

        var attributedBehaviorKeys = new HashSet<string>(
            attributedBehaviors.Select(static behavior => $"{behavior.RequestType}|{behavior.BehaviorType}"),
            StringComparer.Ordinal);

        var discoveredBehaviors = typeSymbols
            .Where(static typeSymbol => IsAccessibleFromGeneratedCode(typeSymbol) && IsPipelineBehaviorType(typeSymbol))
            .SelectMany(behaviorType => requests
                .Where(request => IsApplicable(behaviorType, request))
                .Select(request => new PipelineBehaviorType(
                    request.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                    GetBehaviorTypeName(behaviorType),
                    order: 0)))
            .Where(behavior => !attributedBehaviorKeys.Contains($"{behavior.RequestType}|{behavior.BehaviorType}"));

        return attributedBehaviors
            .Concat(discoveredBehaviors)
            .GroupBy(static behavior => $"{behavior.RequestType}|{behavior.BehaviorType}|{behavior.Order}", StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static behavior => behavior.RequestType, StringComparer.Ordinal)
            .ThenBy(static behavior => behavior.Order)
            .ThenBy(static behavior => behavior.BehaviorType, StringComparer.Ordinal)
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

    private static IEnumerable<PipelineBehaviorType> CreateAttributedBehaviors(INamedTypeSymbol typeSymbol)
    {
        if (!RequestSymbolHelpers.GetRequestHandlerInterfaces(typeSymbol).Any())
        {
            return [];
        }

        var target = RequestSymbolHelpers.GetPipelineTarget(typeSymbol);

        if (target is null)
        {
            return [];
        }

        var builder = ImmutableArray.CreateBuilder<PipelineBehaviorType>();

        foreach (var attribute in typeSymbol.GetAttributes().Where(attribute => attribute.AttributeClass?.ToDisplayString() == GeneratorConstants.PipelineBehaviorAttributeName))
        {
            var behaviorType = GetBehaviorType(attribute);
            if (behaviorType is not null)
            {
                builder.Add(new(target.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat), behaviorType, GetBehaviorOrder(attribute)));
            }
        }

        return builder.ToImmutable();
    }

    private static bool IsPipelineBehaviorType(INamedTypeSymbol typeSymbol)
        => typeSymbol.AllInterfaces.Any(IsPipelineBehaviorInterface);

    private static bool IsAccessibleFromGeneratedCode(INamedTypeSymbol typeSymbol)
    {
        for (var current = typeSymbol; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Internal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsApplicable(INamedTypeSymbol behaviorType, PipelineTarget request)
    {
        foreach (var behaviorInterface in behaviorType.AllInterfaces.Where(IsPipelineBehaviorInterface))
        {
            if (request.HasResponse != (behaviorInterface.TypeArguments.Length == 2))
            {
                continue;
            }

            var substitutions = new Dictionary<ITypeSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);
            AddTypeParameterSubstitution(substitutions, behaviorInterface.TypeArguments[0], request.RequestType);

            if (request is { HasResponse: true, ResponseType: not null })
            {
                AddTypeParameterSubstitution(substitutions, behaviorInterface.TypeArguments[1], request.ResponseType);
            }

            if (!TypeArgumentMatches(behaviorInterface.TypeArguments[0], request.RequestType, substitutions))
            {
                continue;
            }

            if (request.HasResponse
                && (request.ResponseType is null || !TypeArgumentMatches(behaviorInterface.TypeArguments[1], request.ResponseType, substitutions)))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static void AddTypeParameterSubstitution(Dictionary<ITypeSymbol, ITypeSymbol> substitutions, ITypeSymbol behaviorArgument, ITypeSymbol candidateType)
    {
        if (behaviorArgument is ITypeParameterSymbol)
        {
            substitutions[behaviorArgument] = candidateType;
        }
    }

    private static bool TypeArgumentMatches(ITypeSymbol behaviorArgument, ITypeSymbol candidateType, IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        return behaviorArgument is ITypeParameterSymbol typeParameter
            ? TypeParameterConstraintsMatch(typeParameter, candidateType, substitutions)
            : SymbolEqualityComparer.Default.Equals(behaviorArgument, candidateType);
    }

    private static bool TypeParameterConstraintsMatch(
        ITypeParameterSymbol typeParameter,
        ITypeSymbol candidate,
        IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (typeParameter.HasReferenceTypeConstraint && !candidate.IsReferenceType)
        {
            return false;
        }

        if (typeParameter.HasValueTypeConstraint && !candidate.IsValueType)
        {
            return false;
        }

        if (typeParameter.HasConstructorConstraint && !HasPublicParameterlessConstructor(candidate))
        {
            return false;
        }

        return typeParameter.ConstraintTypes.All(constraintType => SatisfiesConstraint(candidate, constraintType, substitutions));
    }

    private static bool SatisfiesConstraint(
        ITypeSymbol candidate,
        ITypeSymbol constraintType,
        IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (constraintType.TypeKind == TypeKind.Interface)
        {
            return candidate.AllInterfaces.Any(candidateInterface => TypeMatchesConstraint(candidateInterface, constraintType, substitutions));
        }

        for (var current = candidate; current is not null; current = current.BaseType)
        {
            if (TypeMatchesConstraint(current, constraintType, substitutions))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TypeMatchesConstraint(
        ITypeSymbol candidateType,
        ITypeSymbol constraintType,
        IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (constraintType is ITypeParameterSymbol constraintTypeParameter
            && substitutions.TryGetValue(constraintTypeParameter, out var substitutedType))
        {
            return SymbolEqualityComparer.Default.Equals(candidateType, substitutedType);
        }

        if (candidateType is INamedTypeSymbol candidateNamedType
            && constraintType is INamedTypeSymbol constraintNamedType
            && candidateNamedType.IsGenericType
            && constraintNamedType.IsGenericType)
        {
            if (!SymbolEqualityComparer.Default.Equals(candidateNamedType.ConstructedFrom, constraintNamedType.ConstructedFrom)
                || candidateNamedType.TypeArguments.Length != constraintNamedType.TypeArguments.Length)
            {
                return false;
            }

            for (var index = 0; index < candidateNamedType.TypeArguments.Length; index++)
            {
                if (!TypeMatchesConstraint(candidateNamedType.TypeArguments[index], constraintNamedType.TypeArguments[index], substitutions))
                {
                    return false;
                }
            }

            return true;
        }

        return SymbolEqualityComparer.Default.Equals(candidateType, constraintType);
    }

    private static bool HasPublicParameterlessConstructor(ITypeSymbol typeSymbol)
    {
        return typeSymbol is INamedTypeSymbol namedTypeSymbol
            && namedTypeSymbol.InstanceConstructors.Any(static constructor => constructor.Parameters.Length == 0 && constructor.DeclaredAccessibility == Accessibility.Public);
    }

    private static bool IsPipelineBehaviorInterface(INamedTypeSymbol typeSymbol)
    {
        if (!typeSymbol.IsGenericType)
        {
            return false;
        }

        var constructedFrom = typeSymbol.ConstructedFrom;
        return constructedFrom.ContainingNamespace.ToDisplayString() == "SecureHive.MediatR"
            && constructedFrom.MetadataName is "IPipelineBehavior`1" or "IPipelineBehavior`2";
    }

    private static string GetBehaviorTypeName(INamedTypeSymbol behaviorType)
    {
        return behaviorType.IsGenericType
            ? behaviorType.ConstructUnboundGenericType().ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)
            : behaviorType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
    }

    private static string? GetBehaviorType(AttributeData attribute)
    {
        if (attribute.ConstructorArguments.Length == 0)
        {
            return null;
        }

        return attribute.ConstructorArguments[0].Value is ITypeSymbol behaviorType
            ? behaviorType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)
            : null;
    }

    private static int GetBehaviorOrder(AttributeData attribute)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument is { Key: "Order", Value.Value: int order })
            {
                return order;
            }
        }

        return 0;
    }
}
