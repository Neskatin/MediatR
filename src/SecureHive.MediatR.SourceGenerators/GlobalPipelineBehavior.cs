using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal sealed class GlobalPipelineBehavior
{
    public GlobalPipelineBehavior(INamedTypeSymbol behaviorType, int order)
    {
        BehaviorType = behaviorType;
        Order = order;
    }

    public INamedTypeSymbol BehaviorType { get; }

    public int Order { get; }
}
