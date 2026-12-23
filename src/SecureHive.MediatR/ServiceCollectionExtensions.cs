using Microsoft.Extensions.DependencyInjection;

namespace SecureHive.MediatR;

/// <summary>
/// Service registration helpers for SecureHive.MediatR.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the default mediator implementation.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddSecureHiveMediator(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<IMediator, Mediator>();

        return services;
    }

    /// <summary>
    /// Applies a pipeline behavior to every request in the calling project that matches its type constraints.
    /// </summary>
    /// <remarks>
    /// The source generator reads this call at compile time, so it applies even if the call is skipped at runtime.
    /// </remarks>
    /// <param name="services">The service collection.</param>
    /// <param name="behaviorType">The behavior type as a <c>typeof</c> expression, e.g. <c>typeof(LoggingBehavior&lt;,&gt;)</c>.</param>
    /// <param name="order">The behavior order as a constant. Lower values run earlier.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddGlobalPipelineBehavior(this IServiceCollection services, Type behaviorType, int order = 0)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(behaviorType);

        // Only the source generator uses the order.
        _ = order;

        return services;
    }
}
