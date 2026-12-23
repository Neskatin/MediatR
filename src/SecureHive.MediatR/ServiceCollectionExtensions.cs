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
}
