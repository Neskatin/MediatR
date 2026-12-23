using SecureHive.ErrorOr;
using SecureHive.MediatR.Sample.Behaviors;
using SecureHive.MediatR.Sample.Data;

namespace SecureHive.MediatR.Sample.Features;

public sealed record GetUser(Guid Id) : IQuery<UserDetails>;

public sealed record UserDetails(Guid Id, string Name);

[PipelineBehavior(typeof(GetUserAuditBehavior), Order = 10)]
public sealed class GetUserHandler(UserStore users) : IQueryHandler<GetUser, UserDetails>
{
    public ValueTask<ErrorOr<UserDetails>> HandleAsync(GetUser request, CancellationToken cancellationToken)
    {
        var user = users.Get(request.Id);

        return ValueTask.FromResult<ErrorOr<UserDetails>>(
            user is null
                ? Error.NotFound("User.NotFound", $"User '{request.Id}' does not exist.")
                : user);
    }
}
