namespace SecureHive.MediatR;

/// <summary>
/// Default mediator implementation that exposes the service context for source-generated dispatchers.
/// </summary>
public sealed class Mediator(IServiceProvider serviceProvider) : IMediator
{
    /// <inheritdoc />
    public IServiceProvider Services { get; } = serviceProvider;
}
