using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SecureHive.MediatR.SourceGenerators;

internal static class PipelineBehaviorProvider
{
    public static IncrementalValueProvider<PipelineBehaviorCollection> Collect(IncrementalGeneratorInitializationContext context)
        => context.CompilationProvider
            .Combine(GlobalPipelineBehaviorProvider.CollectRegistrations(context))
            .Select(static (source, cancellationToken) => Collect(source.Left, source.Right, cancellationToken));

    private static PipelineBehaviorCollection Collect(
        Compilation compilation,
        ImmutableArray<InvocationExpressionSyntax> registrations,
        CancellationToken cancellationToken)
    {
        var diagnostics = ImmutableArray.CreateBuilder<Diagnostic>();
        var typeSymbols = SourceTypeProvider.GetConcreteTypes(compilation, cancellationToken).ToArray();

        var requests = typeSymbols
            .Select(static typeSymbol => RequestSymbolHelpers.GetPipelineTarget(typeSymbol))
            .Where(static target => target is not null)
            .Select(static target => target!)
            .ToArray();

        var attributedBehaviors = typeSymbols
            .SelectMany(typeSymbol => CreateAttributedBehaviors(compilation, typeSymbol, diagnostics))
            .ToArray();

        var attributedBehaviorKeys = new HashSet<string>(
            attributedBehaviors.Select(static behavior => $"{behavior.RequestType}|{behavior.BehaviorType}"),
            StringComparer.Ordinal);

        var requestsIgnoringGlobalBehaviors = new HashSet<string>(
            typeSymbols.SelectMany(GetRequestsIgnoringGlobalBehaviors),
            StringComparer.Ordinal);

        var globalBehaviors = GlobalPipelineBehaviorProvider.Collect(compilation, typeSymbols, registrations, diagnostics)
            .SelectMany(behavior => requests
                .Select(request => CreateBehavior(compilation, behavior.BehaviorType, behavior.Order, request))
                .OfType<PipelineBehaviorType>())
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

    private static IEnumerable<PipelineBehaviorType> CreateAttributedBehaviors(
        Compilation compilation,
        INamedTypeSymbol typeSymbol,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        if (!RequestSymbolHelpers.GetRequestHandlerInterfaces(typeSymbol).Any())
        {
            return [];
        }

        var targets = RequestSymbolHelpers.GetHandlerPipelineTargets(typeSymbol).ToArray();
        var builder = ImmutableArray.CreateBuilder<PipelineBehaviorType>();

        foreach (var attribute in typeSymbol.GetAttributes().Where(attribute => attribute.AttributeClass?.ToDisplayString() == GeneratorConstants.PipelineBehaviorAttributeName))
        {
            var behaviorType = GetBehaviorType(attribute);
            if (behaviorType is null)
            {
                continue;
            }

            var order = GetBehaviorOrder(attribute);
            var behaviorDefinition = behaviorType.IsUnboundGenericType ? behaviorType.OriginalDefinition : behaviorType;
            if (!RequestSymbolHelpers.IsAccessible(behaviorDefinition, compilation))
            {
                ReportInvalidBehavior(diagnostics, attribute, behaviorDefinition, typeSymbol, "it is not accessible from generated code");
                continue;
            }

            var applied = targets
                .Select(target => CreateBehavior(compilation, behaviorDefinition, order, target))
                .OfType<PipelineBehaviorType>()
                .ToArray();

            if (applied.Length > 0)
            {
                builder.AddRange(applied);
            }
            else if (targets.Length == 0)
            {
                ReportInvalidBehavior(diagnostics, attribute, behaviorDefinition, typeSymbol, "the handler does not cover every use of its request type");
            }
            else if (behaviorType.IsUnboundGenericType || IsPipelineBehaviorType(behaviorType))
            {
                ReportInvalidBehavior(diagnostics, attribute, behaviorDefinition, typeSymbol, "it does not fit any request of the handler");
            }
            else
            {
                // Preserve direct calls for behaviors that use the static method without implementing the interface.
                builder.Add(new(
                    targets[0].RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                    GetBehaviorTypeName(behaviorType),
                    behaviorType.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat),
                    order,
                    interfaceRequestType: null));
            }
        }

        return builder.ToImmutable();
    }

    private static void ReportInvalidBehavior(
        ImmutableArray<Diagnostic>.Builder diagnostics,
        AttributeData attribute,
        INamedTypeSymbol behaviorType,
        INamedTypeSymbol handlerType,
        string reason)
    {
        diagnostics.Add(Diagnostic.Create(
            GeneratorDiagnostics.InvalidHandlerBehavior,
            attribute.ApplicationSyntaxReference is { } syntax
                ? Location.Create(syntax.SyntaxTree, syntax.Span)
                : handlerType.Locations.FirstOrDefault(),
            behaviorType.ToDisplayString(),
            handlerType.ToDisplayString(),
            reason));
    }

    /// <summary>
    /// Creates the behavior for a request, or returns <see langword="null"/> if the behavior does not fit it.
    /// </summary>
    private static PipelineBehaviorType? CreateBehavior(Compilation compilation, INamedTypeSymbol behaviorType, int order, PipelineTarget target)
    {
        var isOpenGeneric = behaviorType.IsGenericType && behaviorType.IsDefinition;
        var substitutions = isOpenGeneric ? FindApplicableSubstitutions(compilation, behaviorType, target) : null;
        if (isOpenGeneric && substitutions is null)
        {
            return null;
        }

        var closedType = substitutions is null ? behaviorType : CloseBehaviorType(behaviorType, substitutions);
        var interfaceRequest = GetCompatibleInterfaceRequest(compilation, closedType, target);

        return interfaceRequest is null
            ? null
            : new(
                target.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat),
                GetBehaviorTypeName(behaviorType),
                closedType.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat),
                order,
                interfaceRequest.ToDisplayString(GeneratorConstants.NullableFullyQualifiedTypeFormat));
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
            ? RequestSymbolHelpers.GetHandlerPipelineTargets(typeSymbol)
                .Select(static target => target.RequestType.ToDisplayString(GeneratorConstants.FullyQualifiedTypeFormat))
            : [];
    }

    public static bool IsPipelineBehaviorType(INamedTypeSymbol typeSymbol)
        => typeSymbol.AllInterfaces.Any(IsPipelineBehaviorInterface);

    private static IReadOnlyDictionary<ITypeSymbol, ITypeSymbol>? FindApplicableSubstitutions(
        Compilation compilation,
        INamedTypeSymbol behaviorType,
        PipelineTarget request)
    {
        return behaviorType.AllInterfaces
            .Where(IsPipelineBehaviorInterface)
            .Select(behaviorInterface => InferSubstitutions(behaviorType, behaviorInterface, request))
            .FirstOrDefault(substitutions => substitutions is not null
                && GetOpenTypeParameters(behaviorType).All(typeParameter =>
                    TypeParameterConstraintsMatch(compilation, typeParameter, substitutions[typeParameter], substitutions)));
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

        foreach (var requestType in GetInferenceCandidates(behaviorInterface.TypeArguments[0], request.RequestType))
        {
            var substitutions = new Dictionary<ITypeSymbol, ITypeSymbol>(SymbolEqualityComparer.Default);

            if (TryInfer(behaviorInterface.TypeArguments[0], requestType, substitutions)
                && (!request.HasResponse
                    || (request.ResponseType is not null && TryInfer(behaviorInterface.TypeArguments[1], request.ResponseType, substitutions)))
                && GetOpenTypeParameters(behaviorType).All(substitutions.ContainsKey))
            {
                return substitutions;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the types to match against the behavior's request type. A behavior can also target a base type or interface of the request.
    /// </summary>
    private static IEnumerable<ITypeSymbol> GetInferenceCandidates(ITypeSymbol pattern, INamedTypeSymbol requestType)
    {
        yield return requestType;

        if (pattern is ITypeParameterSymbol)
        {
            yield break;
        }

        for (var baseType = requestType.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            yield return baseType;
        }

        foreach (var interfaceType in requestType.AllInterfaces)
        {
            yield return interfaceType;
        }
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
        Compilation compilation,
        ITypeParameterSymbol typeParameter,
        ITypeSymbol candidate,
        IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (typeParameter.HasReferenceTypeConstraint
            && (!candidate.IsReferenceType
                || (typeParameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.NotAnnotated && CanBeNull(candidate))))
        {
            return false;
        }

        if (typeParameter.HasValueTypeConstraint && (!candidate.IsValueType || IsNullableValueType(candidate)))
        {
            return false;
        }

        if (typeParameter.HasUnmanagedTypeConstraint && !candidate.IsUnmanagedType)
        {
            return false;
        }

        if (typeParameter.HasNotNullConstraint && CanBeNull(candidate))
        {
            return false;
        }

        if (typeParameter.HasConstructorConstraint && !HasPublicParameterlessConstructor(candidate))
        {
            return false;
        }

        return typeParameter.ConstraintTypes.All(constraintType => SatisfiesConstraint(compilation, candidate, Substitute(compilation, constraintType, substitutions)));
    }

    private static bool IsNullableValueType(ITypeSymbol typeSymbol)
        => typeSymbol.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    /// <summary>
    /// Determines whether the compiler treats a type as possibly null, which violates non-nullable constraints.
    /// </summary>
    private static bool CanBeNull(ITypeSymbol typeSymbol)
    {
        if (typeSymbol.NullableAnnotation == NullableAnnotation.Annotated || IsNullableValueType(typeSymbol))
        {
            return true;
        }

        return typeSymbol is ITypeParameterSymbol typeParameter
            && !typeParameter.HasNotNullConstraint
            && !typeParameter.HasValueTypeConstraint
            && !(typeParameter.HasReferenceTypeConstraint
                && typeParameter.ReferenceTypeConstraintNullableAnnotation != NullableAnnotation.Annotated)
            && typeParameter.ConstraintNullableAnnotations.All(static annotation => annotation == NullableAnnotation.Annotated);
    }

    /// <summary>
    /// Determines whether a type satisfies a constraint type. Only identity, reference, and boxing conversions count.
    /// </summary>
    private static bool SatisfiesConstraint(Compilation compilation, ITypeSymbol candidate, ITypeSymbol constraintType)
    {
        var conversion = compilation.ClassifyConversion(candidate, constraintType);

        if (conversion.IsBoxing)
        {
            // Nullable value types box to the interfaces of their underlying type but do not satisfy them as constraints.
            return !IsNullableValueType(candidate) || constraintType.TypeKind != TypeKind.Interface;
        }

        return conversion.IsIdentity || (conversion.IsImplicit && conversion.IsReference);
    }

    /// <summary>
    /// Replaces the behavior's type parameters in a constraint type with the inferred type arguments.
    /// </summary>
    private static ITypeSymbol Substitute(Compilation compilation, ITypeSymbol typeSymbol, IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
    {
        if (substitutions.TryGetValue(typeSymbol, out var substitutedType))
        {
            return substitutedType;
        }

        // A nested type can use type parameters through its containing type, e.g. Outer<T>.IInner.
        if (typeSymbol is INamedTypeSymbol { ContainingType.IsGenericType: true } nestedType
            && Substitute(compilation, nestedType.ContainingType, substitutions) is INamedTypeSymbol containingType)
        {
            var nestedDefinition = containingType.GetTypeMembers(nestedType.Name, nestedType.Arity).Single();
            return nestedType.Arity == 0
                ? nestedDefinition
                : nestedDefinition.Construct(SubstituteTypeArguments(compilation, nestedType, substitutions));
        }

        return typeSymbol switch
        {
            INamedTypeSymbol { IsGenericType: true } namedType
                => namedType.OriginalDefinition.Construct(SubstituteTypeArguments(compilation, namedType, substitutions)),
            IArrayTypeSymbol arrayType => compilation.CreateArrayTypeSymbol(Substitute(compilation, arrayType.ElementType, substitutions), arrayType.Rank),
            _ => typeSymbol
        };
    }

    private static ITypeSymbol[] SubstituteTypeArguments(
        Compilation compilation,
        INamedTypeSymbol typeSymbol,
        IReadOnlyDictionary<ITypeSymbol, ITypeSymbol> substitutions)
        => [.. typeSymbol.TypeArguments.Select(typeArgument => Substitute(compilation, typeArgument, substitutions))];

    private static bool HasPublicParameterlessConstructor(ITypeSymbol typeSymbol)
    {
        if (typeSymbol is ITypeParameterSymbol typeParameter)
        {
            // Value types always have a public parameterless constructor.
            return typeParameter.HasConstructorConstraint || typeParameter.IsValueType;
        }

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
