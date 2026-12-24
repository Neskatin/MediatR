namespace SecureHive.MediatR;

/// <summary>
/// Adds a request-specific pipeline behavior to a request handler.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
public sealed class PipelineBehaviorAttribute(Type behaviorType) : Attribute
{
    /// <summary>
    /// Gets the behavior implementation type.
    /// </summary>
    public Type BehaviorType { get; } = behaviorType ?? throw new ArgumentNullException(nameof(behaviorType));

    /// <summary>
    /// Gets or sets the behavior order. Lower values run earlier.
    /// </summary>
    public int Order { get; set; }
}
