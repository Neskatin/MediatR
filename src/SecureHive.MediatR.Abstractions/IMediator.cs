namespace SecureHive.MediatR;

/// <summary>
/// Provides the service context used by source-generated request dispatchers.
/// </summary>
public interface IMediator
{
    /// <summary>
    /// Gets the service provider used to resolve request handlers and pipeline behaviors.
    /// </summary>
    IServiceProvider Services { get; }
}
