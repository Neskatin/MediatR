using SecureHive.ErrorOr;

namespace SecureHive.MediatR;

/// <summary>
/// Represents the next request handler step in a pipeline.
/// </summary>
/// <returns>A value task that completes with either success or one or more errors.</returns>
public delegate ValueTask<ErrorOr<Success>> RequestHandlerDelegate();

/// <summary>
/// Represents the next request handler step in a pipeline that returns a response.
/// </summary>
/// <typeparam name="TResponse">The response type.</typeparam>
/// <returns>The response produced by the next step, or one or more errors.</returns>
public delegate ValueTask<ErrorOr<TResponse>> RequestHandlerDelegate<TResponse>();

/// <summary>
/// Defines a pipeline behavior for requests without a response.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
public interface IPipelineBehavior<in TRequest>
    where TRequest : IRequest
{
    /// <summary>
    /// Handles a request before or after the next pipeline step.
    /// </summary>
    /// <param name="serviceProvider">The service provider for resolving behavior dependencies.</param>
    /// <param name="request">The request.</param>
    /// <param name="next">The next pipeline step.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>A value task that completes with either success or one or more errors.</returns>
    static abstract ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Defines a pipeline behavior for requests with a response.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
public interface IPipelineBehavior<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>
    /// Handles a request before or after the next pipeline step.
    /// </summary>
    /// <param name="serviceProvider">The service provider for resolving behavior dependencies.</param>
    /// <param name="request">The request.</param>
    /// <param name="next">The next pipeline step.</param>
    /// <param name="cancellationToken">A token used to cancel the operation.</param>
    /// <returns>The response produced by the behavior or the next step, or one or more errors.</returns>
    static abstract ValueTask<ErrorOr<TResponse>> HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken = default);
}
