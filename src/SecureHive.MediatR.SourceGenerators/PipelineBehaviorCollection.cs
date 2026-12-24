using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal sealed class PipelineBehaviorCollection
{
    public PipelineBehaviorCollection(ImmutableArray<PipelineBehaviorType> behaviors, ImmutableArray<Diagnostic> diagnostics)
    {
        Behaviors = behaviors;
        Diagnostics = diagnostics;
    }

    public ImmutableArray<PipelineBehaviorType> Behaviors { get; }

    public ImmutableArray<Diagnostic> Diagnostics { get; }
}
