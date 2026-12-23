using SecureHive.ErrorOr;
using SecureHive.MediatR.Sample.Features;

namespace SecureHive.MediatR.Sample.Behaviors;

public sealed class GetUserAuditBehavior : IPipelineBehavior<GetUser, UserDetails>
{
    public static async ValueTask<ErrorOr<UserDetails>> HandleAsync(
        IServiceProvider serviceProvider,
        GetUser request,
        RequestHandlerDelegate<UserDetails> next,
        CancellationToken cancellationToken = default)
    {
        Console.WriteLine($"Specific query behavior: loading user {request.Id}");

        return await next();
    }
}
