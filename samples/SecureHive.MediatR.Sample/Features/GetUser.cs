using SecureHive.MediatR.Sample.Behaviors;
using SecureHive.MediatR.Sample.Data;

namespace SecureHive.MediatR.Sample.Features;

public sealed record GetUser(Guid Id) : IQuery<UserDetails?>;

public sealed record UserDetails(Guid Id, string Name);

[PipelineBehavior(typeof(GetUserAuditBehavior), Order = 10)]
public sealed class GetUserHandler(UserStore users) : IQueryHandler<GetUser, UserDetails?>
{
    public ValueTask<UserDetails?> HandleAsync(GetUser request, CancellationToken cancellationToken)
        => ValueTask.FromResult(users.Get(request.Id));
}
