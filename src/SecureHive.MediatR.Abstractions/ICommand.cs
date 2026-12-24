namespace SecureHive.MediatR;

/// <summary>
/// Represents a command that changes application state and does not return a response.
/// </summary>
public interface ICommand : IRequest;

/// <summary>
/// Represents a command that changes application state and returns a response.
/// </summary>
/// <typeparam name="TResponse">The command response type.</typeparam>
public interface ICommand<out TResponse> : IRequest<TResponse>;
