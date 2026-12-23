namespace SecureHive.MediatR.SourceGenerators;

internal sealed record PipelineBehaviorType
{
    public PipelineBehaviorType(string requestType, string behaviorType, string closedBehaviorType, int order, string? interfaceRequestType)
    {
        RequestType = requestType;
        BehaviorType = behaviorType;
        ClosedBehaviorType = closedBehaviorType;
        Order = order;
        InterfaceRequestType = interfaceRequestType;
    }

    public string RequestType { get; }

    public string BehaviorType { get; }

    public string ClosedBehaviorType { get; }

    public int Order { get; }

    public string? InterfaceRequestType { get; }
}
