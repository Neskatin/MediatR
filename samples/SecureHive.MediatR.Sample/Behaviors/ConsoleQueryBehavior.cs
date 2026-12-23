using SecureHive.ErrorOr;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class ConsoleQueryBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IQuery<TResponse>
{
    public static async ValueTask<ErrorOr<TResponse>> HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Query started: {typeof(TRequest).Name}");
        var response = await next();
        Console.WriteLine($"Query finished: {typeof(TRequest).Name}");

        return response;
    }
}
