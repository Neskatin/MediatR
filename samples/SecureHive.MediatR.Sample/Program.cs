using Microsoft.Extensions.DependencyInjection;
using SecureHive.MediatR;
using SecureHive.MediatR.Sample.Behaviors;
using SecureHive.MediatR.Sample.Data;
using SecureHive.MediatR.Sample.Features;

var services = new ServiceCollection();

services.AddSingleton<UserStore>();
services.AddSecureHiveMediator();
services.AddGlobalPipelineBehavior(typeof(ConsoleQueryBehavior<,>));
services.AddTransient<IRequestHandler<CreateUser, Guid>, CreateUserHandler>();
services.AddTransient<IRequestHandler<GetUser, UserDetails?>, GetUserHandler>();
services.AddTransient<IRequestHandler<RenameUser>, RenameUserHandler>();

await using var provider = services.BuildServiceProvider();
var mediator = provider.GetRequiredService<IMediator>();

var userId = await mediator.SendAsync(new CreateUser("Ada Lovelace"));
var user = await mediator.SendAsync(new GetUser(userId));

await mediator.SendAsync(new RenameUser(userId, "Grace Hopper"));
var renamedUser = await mediator.SendAsync(new GetUser(userId));

Console.WriteLine($"Created: {user?.Id} - {user?.Name}");
Console.WriteLine($"Renamed: {renamedUser?.Id} - {renamedUser?.Name}");
