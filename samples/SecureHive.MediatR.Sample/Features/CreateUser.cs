using SecureHive.ErrorOr;
using SecureHive.MediatR.Sample.Data;

namespace SecureHive.MediatR.Sample.Features;

public sealed record CreateUser(string Name) : ICommand<Guid>;

public sealed class CreateUserHandler(UserStore users) : ICommandHandler<CreateUser, Guid>
{
    public ValueTask<ErrorOr<Guid>> HandleAsync(CreateUser request, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        users.Save(new(id, request.Name));

        return ValueTask.FromResult<ErrorOr<Guid>>(id);
    }
}
