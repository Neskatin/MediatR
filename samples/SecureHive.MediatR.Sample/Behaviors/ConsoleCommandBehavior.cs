using SecureHive.ErrorOr;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class ConsoleCommandBehavior<TRequest> : IPipelineBehavior<TRequest>
    where TRequest : ICommand
{
    public static async ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Command started: {typeof(TRequest).Name}");
        var result = await next();
        Console.WriteLine($"Command finished: {typeof(TRequest).Name}");

        return result;
    }
}
