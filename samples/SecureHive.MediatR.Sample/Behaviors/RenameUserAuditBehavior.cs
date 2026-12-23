using SecureHive.ErrorOr;
using SecureHive.MediatR.Sample.Features;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class RenameUserAuditBehavior : IPipelineBehavior<RenameUser>
{
    public static async ValueTask<ErrorOr<Success>> HandleAsync(
        IServiceProvider serviceProvider,
        RenameUser request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Specific command behavior: renaming user {request.Id}");

        return await next();
    }
}
