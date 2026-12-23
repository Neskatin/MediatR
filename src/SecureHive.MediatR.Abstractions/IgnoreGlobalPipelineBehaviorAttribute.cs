namespace SecureHive.MediatR;

/// <summary>
/// Excludes the request of a handler from all global pipeline behaviors.
/// Behaviors applied to the handler with <see cref="PipelineBehaviorAttribute"/> still run.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class IgnoreGlobalPipelineBehaviorAttribute : Attribute;
