using SecureHive.ErrorOr;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class ConsoleCommandWithResponseBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : ICommand<TResponse>
{
    public static async ValueTask<ErrorOr<TResponse>> HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Command started: {typeof(TRequest).Name}");
        var response = await next();
        Console.WriteLine($"Command finished: {typeof(TRequest).Name}");

        return response;
    }
}
