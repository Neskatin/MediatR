using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace SecureHive.MediatR.SourceGenerators;

/// <summary>
/// Finds behaviors that are marked or registered as global.
/// </summary>
internal static class GlobalPipelineBehaviorProvider
{
    /// <summary>
    /// Finds calls that look like global registrations by syntax; <see cref="Collect"/> verifies them.
    /// </summary>
    public static IncrementalValueProvider<ImmutableArray<InvocationExpressionSyntax>> CollectRegistrations(IncrementalGeneratorInitializationContext context)
    {
        return context.SyntaxProvider.CreateSyntaxProvider(
                static (node, _) => node is InvocationExpressionSyntax invocation
                    && GetMethodName(invocation) == GeneratorConstants.GlobalRegistrationMethodName,
                static (syntaxContext, _) => (InvocationExpressionSyntax)syntaxContext.Node)
            .Collect();
    }

    /// <summary>
    /// Collects each global behavior once. A service collection registration takes precedence over the attribute.
    /// </summary>
    public static ImmutableArray<GlobalPipelineBehavior> Collect(
        Compilation compilation,
        IEnumerable<INamedTypeSymbol> sourceTypes,
        ImmutableArray<InvocationExpressionSyntax> registrations,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        var candidates = GetRegisteredBehaviors(compilation, registrations, diagnostics)
            .Concat(GetMarkedBehaviors(compilation, sourceTypes, diagnostics));

        return candidates
            .GroupBy(static behavior => behavior.BehaviorType, SymbolEqualityComparer.Default)
            .Select(static group => group.First())
            .ToImmutableArray();
    }

    private static IEnumerable<GlobalPipelineBehavior> GetMarkedBehaviors(
        Compilation compilation,
        IEnumerable<INamedTypeSymbol> sourceTypes,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        foreach (var sourceType in sourceTypes)
        {
            var attribute = sourceType.GetAttributes()
                .FirstOrDefault(static candidate => candidate.AttributeClass?.ToDisplayString() == GeneratorConstants.GlobalPipelineBehaviorAttributeName);

            if (attribute is not null
                && IsUsable(compilation, sourceType, sourceType.Locations.FirstOrDefault(), diagnostics))
            {
                yield return new(sourceType, PipelineBehaviorProvider.GetBehaviorOrder(attribute));
            }
        }
    }

    private static IEnumerable<GlobalPipelineBehavior> GetRegisteredBehaviors(
        Compilation compilation,
        ImmutableArray<InvocationExpressionSyntax> registrations,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        foreach (var invocation in registrations)
        {
            if (compilation.GetSemanticModel(invocation.SyntaxTree).GetOperation(invocation) is not IInvocationOperation operation
                || operation.TargetMethod.ContainingType.ToDisplayString() != GeneratorConstants.ServiceCollectionExtensionsName)
            {
                continue;
            }

            if (GetArgument(operation, "behaviorType") is not ITypeOfOperation { TypeOperand: INamedTypeSymbol typeOperand }
                || GetArgument(operation, "order")?.ConstantValue is not { HasValue: true, Value: int order })
            {
                Report(diagnostics, invocation.GetLocation(), invocation.ToString(), "the behavior must be a typeof expression and the order a constant");
                continue;
            }

            var behaviorType = typeOperand.IsUnboundGenericType ? typeOperand.OriginalDefinition : typeOperand;

            if (IsUsable(compilation, behaviorType, invocation.GetLocation(), diagnostics))
            {
                yield return new(behaviorType, order);
            }
        }
    }

    private static bool IsUsable(
        Compilation compilation,
        INamedTypeSymbol behaviorType,
        Location? location,
        ImmutableArray<Diagnostic>.Builder diagnostics)
    {
        if (!PipelineBehaviorProvider.IsPipelineBehaviorType(behaviorType))
        {
            Report(diagnostics, location, behaviorType.ToDisplayString(), "it does not implement IPipelineBehavior");
            return false;
        }

        if (!compilation.IsSymbolAccessibleWithin(behaviorType, compilation.Assembly))
        {
            Report(diagnostics, location, behaviorType.ToDisplayString(), "it is not accessible from generated code");
            return false;
        }

        return true;
    }

    private static string? GetMethodName(InvocationExpressionSyntax invocation)
    {
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
            IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
            _ => null
        };
    }

    private static IOperation? GetArgument(IInvocationOperation invocation, string parameterName)
        => invocation.Arguments.FirstOrDefault(argument => argument.Parameter?.Name == parameterName)?.Value;

    private static void Report(ImmutableArray<Diagnostic>.Builder diagnostics, Location? location, string behavior, string reason)
        => diagnostics.Add(Diagnostic.Create(GeneratorDiagnostics.InvalidGlobalBehavior, location, behavior, reason));
}
