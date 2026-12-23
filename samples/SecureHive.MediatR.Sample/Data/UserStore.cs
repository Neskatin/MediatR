using SecureHive.MediatR.Sample.Features;

namespace SecureHive.MediatR.Sample.Data;

public sealed class UserStore
{
    private readonly Dictionary<Guid, UserDetails> _users = [];

    public UserDetails? Get(Guid id) => _users.GetValueOrDefault(id);

    public void Save(UserDetails user) => _users[user.Id] = user;
}
