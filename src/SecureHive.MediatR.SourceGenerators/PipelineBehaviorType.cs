namespace SecureHive.MediatR.SourceGenerators;

internal sealed class PipelineBehaviorType
{
    public PipelineBehaviorType(string requestType, string behaviorType, int order)
    {
        RequestType = requestType;
        BehaviorType = behaviorType;
        Order = order;
    }

    public string RequestType { get; }

    public string BehaviorType { get; }

    public int Order { get; }
}
