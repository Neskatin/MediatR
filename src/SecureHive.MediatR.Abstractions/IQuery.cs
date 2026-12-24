namespace SecureHive.MediatR;

/// <summary>
/// Represents a query that reads application state and returns a response.
/// </summary>
/// <typeparam name="TResponse">The query response type.</typeparam>
public interface IQuery<out TResponse> : IRequest<TResponse>;
