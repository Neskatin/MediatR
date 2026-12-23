# SecureHive.MediatR

[![PR Validation](https://github.com/Neskatin/MediatR/actions/workflows/pr.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/pr.yml)
[![Nightly](https://github.com/Neskatin/MediatR/actions/workflows/nightly.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/nightly.yml)
[![Deployment](https://github.com/Neskatin/MediatR/actions/workflows/deployment.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/deployment.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

A lightweight mediator and CQS library with source-generator support.

## Installation

Version **1.0.0** targets **.NET 11**. Use the .NET 11 SDK to compile projects that use the source generator.

Packages are published to GitHub Packages:

| Package                               | Purpose                                                                                                    |
|---------------------------------------|------------------------------------------------------------------------------------------------------------|
| `SecureHive.MediatR`                  | Mediator implementation and Microsoft DI registration; includes abstractions transitively.                 |
| `SecureHive.MediatR.Abstractions`     | Request, handler, and pipeline contracts for projects that do not need the runtime.                        |
| `SecureHive.MediatR.SourceGenerators` | Compiler analyzer that generates strongly typed dispatch methods; add it to projects that define requests. |

GitHub Packages requires authentication. Add the source once with a personal access token (classic) with the `read:packages` scope:

```bash
dotnet nuget add source https://nuget.pkg.github.com/Neskatin/index.json --name GitHub --username <github-user> --password <token> --store-password-in-clear-text
```

On Windows, you can omit `--store-password-in-clear-text`.

Install the runtime and generator into your application:

```bash
dotnet add package SecureHive.MediatR --version 1.0.0
dotnet add package SecureHive.MediatR.SourceGenerators --version 1.0.0
dotnet add package Microsoft.Extensions.DependencyInjection --version 11.0.1
```

Set `PrivateAssets="all"` on the generator's `PackageReference` so consuming projects explicitly opt into code generation. Package versions belong in `Directory.Packages.props` if your project uses central package management.

## Quick Start

This complete console application defines a request, registers its handler, and dispatches it through the generated extension method:

```csharp
using Microsoft.Extensions.DependencyInjection;
using SecureHive.MediatR;

var services = new ServiceCollection();
services.AddSecureHiveMediator();
services.AddTransient<IRequestHandler<Greet, string>, GreetHandler>();

await using var provider = services.BuildServiceProvider();
var mediator = provider.GetRequiredService<IMediator>();
var greeting = await mediator.SendAsync(new Greet("Ada"));

Console.WriteLine(greeting);

public sealed record Greet(string Name) : IQuery<string>;

public sealed class GreetHandler : IQueryHandler<Greet, string>
{
    public ValueTask<string> HandleAsync(Greet request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult($"Hello, {request.Name}!");
    }
}
```

Register handlers against `IRequestHandler<TRequest>` or `IRequestHandler<TRequest, TResponse>`, even when the implementation uses a command or query handler interface. Generated methods resolve these base contracts. `AddSecureHiveMediator()` registers only `IMediator`, with transient lifetime.

## Abstractions

`SecureHive.MediatR.Abstractions` provides explicit command/query contracts for projects that define requests, handlers, or pipeline behaviors without depending on the runtime package:

```csharp
using SecureHive.MediatR;

public sealed record CreateUser(string Name) : ICommand<Guid>;

public sealed class CreateUserHandler : ICommandHandler<CreateUser, Guid>
{
    public ValueTask<Guid> HandleAsync(CreateUser request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(Guid.NewGuid());
    }
}
```

Available contracts:

- `IMediator`
- `IRequest`, `IRequest<TResponse>`
- `ICommand`
- `ICommand<TResponse>`
- `IQuery<TResponse>`
- `IRequestHandler<TRequest>`
- `IRequestHandler<TRequest, TResponse>`
- `ICommandHandler<TCommand>`
- `ICommandHandler<TCommand, TResponse>`
- `IQueryHandler<TQuery, TResponse>`
- `IPipelineBehavior<TRequest>`
- `IPipelineBehavior<TRequest, TResponse>`

`SecureHive.MediatR` references the abstractions package and provides the default mediator and service registration helpers.

## Source Generator

The generator discovers concrete request types that implement `IRequest`, `IRequest<TResponse>`, `ICommand`, `ICommand<TResponse>`, or `IQuery<TResponse>` and emits strongly typed `SendAsync` extension methods.

Discovery operates on source types in the current compilation. If requests live in a separate contracts project, install the generator and the runtime package there so the project emits its dispatch methods. Import `SecureHive.MediatR` at the call site and keep the request's concrete type available; dispatch overloads are generated per request type. The runtime package alone does not generate dispatch methods.

The generator reports warning `SHMED001` if multiple handlers in the compilation target the same request.

```csharp
using SecureHive.MediatR;

public sealed record CreateUser(string Name) : ICommand<Guid>;

public sealed record GetUser(Guid Id) : IQuery<UserDetails>;

public readonly record struct RebuildIndex : ICommand;
```

`AddSecureHiveMediator()` registers the mediator. Register each handler explicitly using the `IRequestHandler<TRequest>` or `IRequestHandler<TRequest, TResponse>` contract resolved by generated dispatch methods.

## Response Types

The request decides what is returned. Handlers and generated `SendAsync` methods return `ValueTask<TResponse>` with exactly the declared `TResponse`; requests without a response return `ValueTask`.

```csharp
public sealed record GetUser(Guid Id) : IQuery<UserDetails>;           // plain value
public sealed record FindUser(Guid Id) : IQuery<UserDetails?>;         // nullable value
public sealed record LoadUser(Guid Id) : IQuery<Result<UserDetails>>;  // your own or a third-party result type
```

A generic behavior can target a result type and, for example, return a failure without calling the handler. It runs only for requests whose response is that type:

```csharp
public sealed class ValidationBehavior<TRequest, TValue> : IPipelineBehavior<TRequest, Result<TValue>>
    where TRequest : IRequest<Result<TValue>>
```

## Pipeline Behaviors

Pipeline behaviors are stateless types with static `HandleAsync` methods. Use the provided `IServiceProvider` parameter to resolve any dependencies needed by the behavior.

```csharp
services.AddSecureHiveMediator();
services.AddTransient<IRequestHandler<CreateUser, Guid>, CreateUserHandler>();

public sealed class LoggingRequestBehavior<TRequest> : IPipelineBehavior<TRequest>
    where TRequest : IRequest
{
    public static async ValueTask HandleAsync(
        IServiceProvider serviceProvider,
        TRequest request,
        RequestHandlerDelegate next,
        CancellationToken cancellationToken = default)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<LoggingRequestBehavior<TRequest>>>();
        logger.LogInformation("Handling {RequestType}", typeof(TRequest).Name);

        await next();
    }
}
```

Concrete pipeline behavior types in the compilation are discovered by the source generator and emitted as static pipeline calls. Request-specific behaviors and behavior ordering can also be selected with attributes on handlers.

Discovered behaviors have order `0`. Lower `Order` values run first on entry and last on exit; ties are ordered by the fully qualified behavior type name. A handler attribute overrides the discovered order for that behavior and request. Behaviors do not need DI registration; register their dependencies in the service collection.

```csharp
public sealed record GetUser(Guid Id) : IQuery<UserDetails>;

[PipelineBehavior(typeof(AuditGetUserBehavior), Order = 10)]
public sealed class GetUserHandler : IQueryHandler<GetUser, UserDetails>
{
    public ValueTask<UserDetails> HandleAsync(GetUser request, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(new UserDetails(request.Id, "Ada"));
    }
}
```

All async methods use the `Async` postfix, including `SendAsync` and `HandleAsync`.

## Sample

See `samples/SecureHive.MediatR.Sample` for a runnable console sample that registers handlers with Microsoft DI and executes generated CQS requests through `IMediator`.

```bash
dotnet run --project samples/SecureHive.MediatR.Sample/SecureHive.MediatR.Sample.csproj
```

## Development

Requires the .NET SDK pinned in `global.json` and access to GitHub Packages (see [Installation](#installation)). `NuGet.config` already contains the `GitHub` source, so inside this repository use `dotnet nuget update source GitHub` with the same credential options.

Run all checks (build, test, lint, license) with:

```bash
make check
```

See [CONTRIBUTING.md](CONTRIBUTING.md) and [CHANGELOG.md](CHANGELOG.md).

## License

This project is licensed under the [MIT License](LICENSE).
