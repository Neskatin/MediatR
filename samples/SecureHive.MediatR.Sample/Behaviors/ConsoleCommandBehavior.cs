namespace SecureHive.MediatR.Sample.Behaviors;

[GlobalPipelineBehavior]
public sealed class ConsoleCommandBehavior<TRequest> : IPipelineBehavior<TRequest>
    where TRequest : ICommand
{
    public static async ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Command started: {typeof(TRequest).Name}");
        await next();
        Console.WriteLine($"Command finished: {typeof(TRequest).Name}");
    }
}
