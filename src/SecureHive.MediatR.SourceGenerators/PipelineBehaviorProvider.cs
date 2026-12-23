using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class PipelineBehaviorProvider
{
    public static IncrementalValueProvider<PipelineBehaviorCollection> Collect(IncrementalGeneratorInitializationContext context)
        => context.CompilationProvider.Select(static (compilation, _) => Collect(compilation));

    private static PipelineBehaviorCollection Collect(Compilation compilation)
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
            .SelectMany(typeSymbol => CreateAttributedBehaviors(compilation, typeSymbol))
            .ToArray();

        var attributedBehaviorKeys = new HashSet<string>(
            attributedBehaviors.Select(static behavior => $"{behavior.RequestType}|{behavior.BehaviorType}"),
            StringComparer.Ordinal);

        var requestsIgnoringGlobalBehaviors = new HashSet<string>(
            typeSymbols.SelectMany(GetRequestsIgnoringGlobalBehaviors),
            StringComparer.Ordinal);

        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var globalBehaviors = GlobalPipelineBehaviorProvider.Collect(
                compilation,
                typeSymbols.Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default),
                diagnostics)
            .SelectMany(behavior => requests
                .Select(request => (Request: request, Substitutions: FindApplicableSubstitutions(behavior.BehaviorType, request)))
                .Where(static match => match.Substitutions is not null)
                .Select(match => new PipelineBehaviorType(
                    match.Request.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                    GetBehaviorTypeName(behavior.BehaviorType),
                    CloseBehaviorType(behavior.BehaviorType, match.Substitutions!).ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat),
                    behavior.Order,
                    match.Request.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat))))
            .Where(behavior => !requestsIgnoringGlobalBehaviors.Contains(behavior.RequestType)
                && !attributedBehaviorKeys.Contains($"{behavior.RequestType}|{behavior.BehaviorType}"));

        var behaviors = attributedBehaviors
            .Concat(globalBehaviors)
            .GroupBy(static behavior => $"{behavior.RequestType}|{behavior.BehaviorType}|{behavior.Order}", StringComparer.Ordinal)
            .Select(static group => group.First())
            .OrderBy(static behavior => behavior.RequestType, StringComparer.Ordinal)
            .ThenBy(static behavior => behavior.Order)
            .ThenBy(static behavior => behavior.BehaviorType, StringComparer.Ordinal)
            .ToImmutableArray();

        return new(behaviors, diagnostics.ToImmutable());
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

    private static IEnumerable<PipelineBehaviorType> CreateAttributedBehaviors(Compilation compilation, INamedTypeSymbol typeSymbol)
    {
        var targets = RequestSymbolHelpers.GetHandlerPipelineTargets(typeSymbol).ToArray();
        if (targets.Length == 0)
        {
            return [];
        }

        var builder = ImmutableArray.CreateBuilder<PipelineBehaviorType>();

        foreach (var attribute in typeSymbol.GetAttributes().Where(attribute => attribute.AttributeClass?.ToDisplayString() == GeneratorConstants.PipelineBehaviorAttributeName))
        {
            var behaviorType = GetBehaviorType(attribute);
            if (behaviorType is null)
            {
                continue;
            }

            var behaviorName = GetBehaviorTypeName(behaviorType);
            var order = GetBehaviorOrder(attribute);
            var applied = false;
            foreach (var target in targets)
            {
                var closedType = GetAttributedBehaviorType(behaviorType, target);
                var interfaceRequest = closedType is null ? null : GetCompatibleInterfaceRequest(compilation, closedType, target);
                if (closedType is null || interfaceRequest is null)
                {
                    continue;
                }

                builder.Add(new(
                    target.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                    behaviorName,
                    closedType.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat),
                    order,
                    interfaceRequest.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat)));
                applied = true;
            }

            if (!applied)
            {
                // Preserve direct calls for behaviors that use the static method without implementing the interface.
                var target = targets[0];
                var closedType = GetAttributedBehaviorType(behaviorType, target) ?? behaviorType;
                builder.Add(new(
                    target.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                    behaviorName,
                    closedType.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat),
                    order,
                    interfaceRequestType: null));
            }
        }

        return builder.ToImmutable();
    }

    private static ITypeSymbol? GetCompatibleInterfaceRequest(Compilation compilation, INamedTypeSymbol behaviorType, PipelineTarget target)
    {
        return behaviorType.AllInterfaces
            .Where(IsPipelineBehaviorInterface)
            .Where(candidate => target.HasResponse
                ? candidate.TypeArguments.Length == 2 && SymbolEqualityComparer.Default.Equals(candidate.TypeArguments[1], target.ResponseType)
                : candidate.TypeArguments.Length == 1)
            .Select(static candidate => candidate.TypeArguments[0])
            .Where(candidate => compilation.ClassifyCommonConversion(target.RequestType, candidate).IsImplicit)
            .OrderByDescending(candidate => SymbolEqualityComparer.Default.Equals(candidate, target.RequestType))
            .FirstOrDefault();
    }

    private static IEnumerable<string> GetRequestsIgnoringGlobalBehaviors(INamedTypeSymbol typeSymbol)
    {
        var ignoresGlobalBehaviors = typeSymbol.GetAttributes()
            .Any(static attribute => attribute.AttributeClass?.ToDisplayString() == GeneratorConstants.IgnoreGlobalPipelineBehaviorAttributeName);

        return ignoresGlobalBehaviors
            ? RequestSymbolHelpers.GetRequestHandlerInterfaces(typeSymbol)
                .Select(static handlerInterface => handlerInterface.TypeArguments[0].ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat))
            : [];
    }

    public static bool IsPipelineBehaviorType(INamedTypeSymbol typeSymbol)
        => typeSymbol.AllInterfaces.Any(IsPipelineBehaviorInterface);

    private static IReadOnlyDictionary<ITypeSymbol, ITypeSymbol>? FindApplicableSubstitutions(INamedTypeSymbol behaviorType, PipelineTarget request)
    {
        return behaviorType.AllInterfaces
            .Where(IsPipelineBehaviorInterface)
            .Select(behaviorInterface => InferSubstitutions(behaviorType, behaviorInterface, request))
            .FirstOrDefault(substitutions => substitutions is not null
                && GetOpenTypeParameters(behaviorType).All(typeParameter =>
                    TypeParameterConstraintsMatch(typeParameter, substitutions[typeParameter], substitutions)));
    }

    /// <summary>
    /// Infers the behavior's type arguments by matching its pipeline interface against the request and response types.
    /// </summary>
    private static IReadOnlyDictionary<ITypeSymbol, ITypeSymbol>? InferSubstitutions(
        INamedTypeSymbol behaviorType,
        INamedTypeSymbol behaviorInterface,
        PipelineTarget request)
    {
        if (request.HasResponse != (behaviorInterface.TypeArguments.Length == 2))
        {
            return null;
        }

        var substitutions = new Dictionary<ITypeSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);

        if (!TryInfer(behaviorInterface.TypeArguments[0], request.RequestType, substitutions))
        {
            return null;
        }

        if (request.HasResponse
            && (request.ResponseType is null || !TryInfer(behaviorInterface.TypeArguments[1], request.ResponseType, substitutions)))
        {
            return null;
        }

        return GetOpenTypeParameters(behaviorType).All(substitutions.ContainsKey) ? substitutions : null;
    }

    private static bool TryInfer(ITypeSymbol pattern, ITypeSymbol candidate, Dictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (pattern is ITypeParameterSymbol)
        {
            if (substitutions.TryGetValue(pattern, out var existing))
            {
                return SymbolEqualityComparer.Default.Equals(existing, candidate);
            }

            substitutions.Add(pattern, candidate);
            return true;
        }

        if (pattern is IArrayTypeSymbol patternArray && candidate is IArrayTypeSymbol candidateArray)
        {
            return patternArray.Rank == candidateArray.Rank
                && TryInfer(patternArray.ElementType, candidateArray.ElementType, substitutions);
        }

        if (pattern is INamedTypeSymbol { IsGenericType: true } patternType
            && candidate is INamedTypeSymbol { IsGenericType: true } candidateType)
        {
            return SymbolEqualityComparer.Default.Equals(patternType.OriginalDefinition, candidateType.OriginalDefinition)
                && (patternType.ContainingType is null || TryInfer(patternType.ContainingType, candidateType.ContainingType, substitutions))
                && patternType.TypeArguments
                    .Zip(candidateType.TypeArguments, static (patternArgument, candidateArgument) => (patternArgument, candidateArgument))
                    .All(pair => TryInfer(pair.patternArgument, pair.candidateArgument, substitutions));
        }

        return SymbolEqualityComparer.Default.Equals(pattern, candidate);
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
            // AllInterfaces does not include the candidate, which can be the constraint interface itself.
            return TypeMatchesConstraint(candidate, constraintType, substitutions)
                || candidate.AllInterfaces.Any(candidateInterface => TypeMatchesConstraint(candidateInterface, constraintType, substitutions));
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

    /// <summary>
    /// Gets the type parameters that still need arguments; an already closed generic behavior has none.
    /// </summary>
    private static ImmutableArray<ITypeParameterSymbol> GetOpenTypeParameters(INamedTypeSymbol behaviorType)
        => behaviorType.IsDefinition ? behaviorType.TypeParameters : [];

    private static string GetBehaviorTypeName(INamedTypeSymbol behaviorType)
    {
        return behaviorType.IsGenericType
            ? behaviorType.OriginalDefinition.ConstructUnboundGenericType().ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat)
            : behaviorType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat);
    }

    private static INamedTypeSymbol CloseBehaviorType(INamedTypeSymbol behaviorType, IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
        => behaviorType.IsDefinition && behaviorType.IsGenericType
            ? behaviorType.Construct([.. behaviorType.TypeParameters.Select(typeParameter => substitutions[typeParameter])])
            : behaviorType;

    private static INamedTypeSymbol? GetAttributedBehaviorType(INamedTypeSymbol behaviorType, PipelineTarget request)
    {
        if (!behaviorType.IsUnboundGenericType)
        {
            return behaviorType;
        }

        var definition = behaviorType.OriginalDefinition;
        var substitutions = FindApplicableSubstitutions(definition, request);
        return substitutions is null ? null : CloseBehaviorType(definition, substitutions);
    }

    private static INamedTypeSymbol? GetBehaviorType(AttributeData attribute)
    {
        if (attribute.ConstructorArguments.Length == 0)
        {
            return null;
        }

        return attribute.ConstructorArguments[0].Value as INamedTypeSymbol;
    }

    public static int GetBehaviorOrder(AttributeData attribute)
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
