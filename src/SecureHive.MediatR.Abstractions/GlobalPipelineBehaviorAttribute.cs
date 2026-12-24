namespace SecureHive.MediatR;

/// <summary>
/// Applies a pipeline behavior to every request in the project that matches its type constraints.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class GlobalPipelineBehaviorAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the behavior order. Lower values run earlier.
    /// </summary>
    public int Order { get; set; }
}
