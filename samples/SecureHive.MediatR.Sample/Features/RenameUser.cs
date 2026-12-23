using SecureHive.ErrorOr;
using SecureHive.MediatR.Sample.Behaviors;
using SecureHive.MediatR.Sample.Data;

namespace SecureHive.MediatR.Sample.Features;

public sealed record RenameUser(Guid Id, string Name) : ICommand;

[PipelineBehavior(typeof(RenameUserAuditBehavior))]
public sealed class RenameUserHandler(UserStore users) : ICommandHandler<RenameUser>
{
    public ValueTask<ErrorOr<Success>> HandleAsync(RenameUser request, CancellationToken cancellationToken)
    {
        var user = users.Get(request.Id);
        if (user is null)
        {
            return ValueTask.FromResult<ErrorOr<Success>>(Error.NotFound("User.NotFound", $"User '{request.Id}' does not exist."));
        }

        users.Save(user with { Name = request.Name });

        return ValueTask.FromResult<ErrorOr<Success>>(Result.Success);
    }
}
