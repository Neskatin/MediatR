using SecureHive.MediatR.Sample.Features;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class RenameUserAuditBehavior : IPipelineBehavior<RenameUser>
{
    public static async ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        RenameUser request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Specific command behavior: renaming user {request.Id}");

        await next();
    }
}
