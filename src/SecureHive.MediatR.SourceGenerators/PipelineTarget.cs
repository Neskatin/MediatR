using Microsoft.CodeAnalysis;

namespace SecureHive.MediatR.SourceGenerators;

internal sealed class PipelineTarget
{
    public PipelineTarget(INamedTypeSymbol requestType, bool hasResponse, ITypeSymbol? responseType = null)
    {
        RequestType = requestType;
        HasResponse = hasResponse;
        ResponseType = responseType;
    }

    public INamedTypeSymbol RequestType { get; }

    public bool HasResponse { get; }

    public ITypeSymbol? ResponseType { get; }
}
