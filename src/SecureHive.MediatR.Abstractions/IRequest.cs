namespace SecureHive.MediatR;

/// <summary>
/// Represents a request that does not return a response.
/// </summary>
public interface IRequest;

/// <summary>
/// Represents a request that returns a response.
/// </summary>
/// <typeparam name="TResponse">The response type.</typeparam>
public interface IRequest<out TResponse>;
