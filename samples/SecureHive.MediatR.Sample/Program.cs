using Microsoft.Extensions.DependencyInjection;
using SecureHive.MediatR;
using SecureHive.MediatR.Sample.Data;
using SecureHive.MediatR.Sample.Features;

var services = new ServiceCollection();

services.AddSingleton<UserStore>();
services.AddSecureHiveMediator();
services.AddTransient<IRequestHandler<CreateUser, Guid>, CreateUserHandler>();
services.AddTransient<IRequestHandler<GetUser, UserDetails>, GetUserHandler>();
services.AddTransient<IRequestHandler<RenameUser>, RenameUserHandler>();

await using var provider = services.BuildServiceProvider();
var mediator = provider.GetRequiredService<IMediator>();

var userId = await mediator.SendAsync(new CreateUser("Ada Lovelace"));
if (userId.IsError)
{
    Console.WriteLine(userId.FirstError);
    return;
}

var user = await mediator.SendAsync(new GetUser(userId.Value));
if (user.IsError)
{
    Console.WriteLine(user.FirstError);
    return;
}

var rename = await mediator.SendAsync(new RenameUser(userId.Value, "Grace Hopper"));
if (rename.IsError)
{
    Console.WriteLine(rename.FirstError);
    return;
}

var renamedUser = await mediator.SendAsync(new GetUser(userId.Value));
if (renamedUser.IsError)
{
    Console.WriteLine(renamedUser.FirstError);
    return;
}

Console.WriteLine($"Created: {user.Value.Id} - {user.Value.Name}");
Console.WriteLine($"Renamed: {renamedUser.Value.Id} - {renamedUser.Value.Name}");
