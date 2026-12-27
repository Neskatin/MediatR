# SecureHive.MediatR

[![PR Validation](https://github.com/Neskatin/MediatR/actions/workflows/pr.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/pr.yml)
[![Nightly](https://github.com/Neskatin/MediatR/actions/workflows/nightly.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/nightly.yml)
[![Deployment](https://github.com/Neskatin/MediatR/actions/workflows/deployment.yml/badge.svg)](https://github.com/Neskatin/MediatR/actions/workflows/deployment.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

A lightweight mediator and CQS library with source-generator support.

## Installation

| Package                           | Purpose                                                                                                                                |
|-----------------------------------|----------------------------------------------------------------------------------------------------------------------------------------|
| `SecureHive.MediatR`              | Mediator implementation, Microsoft DI registration, and the source generator for dispatch methods; includes abstractions transitively. |
| `SecureHive.MediatR.Abstractions` | Request, handler, and pipeline contracts for projects that need neither the runtime nor generated dispatch methods.                    |

Install the package into your application:

```bash
dotnet add package SecureHive.MediatR
dotnet add package Microsoft.Extensions.DependencyInjection
```

The generator runs only in projects that reference `SecureHive.MediatR` directly. NuGet does not pass it on to projects that receive the package transitively.

When upgrading from 1.0.0, remove the `SecureHive.MediatR.SourceGenerators` package reference. The generator is now included in the main package, and the separate package no longer receives updates.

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

Discovery operates on source types in the current compilation. If requests live in a separate contracts project, reference `SecureHive.MediatR` directly there so the project emits its dispatch methods. Import `SecureHive.MediatR` at the call site and keep the request's concrete type available; dispatch overloads are generated per request type. The abstractions package alone does not generate dispatch methods.

The generator reports warning `SHMED001` if multiple handlers in the compilation target the same request, error `SHMED002` if a global pipeline behavior cannot be applied, error `SHMED003` if a request or its response type is inaccessible to generated dispatch, and error `SHMED004` if a `[PipelineBehavior]` cannot be applied to its handler, e.g. because it does not fit any request or is inaccessible to generated code.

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

A generic behavior can target a result type and, for example, return a failure without calling the handler. Once applied, it runs only for requests whose response is that type:

```csharp
[GlobalPipelineBehavior]
public sealed class ValidationBehavior<TRequest, TValue> : IPipelineBehavior<TRequest, Result<TValue>>
    where TRequest : IRequest<Result<TValue>>
```

## Pipeline Behaviors

Pipeline behaviors are stateless types with static `HandleAsync` methods. Behaviors can implement the pipeline interface explicitly. Use the provided `IServiceProvider` parameter to resolve any dependencies needed by the behavior.

```csharp
[GlobalPipelineBehavior]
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

A behavior runs only where you apply it. Behaviors do not need DI registration for themselves; register their dependencies in the service collection.

| Scope                 | How                                                                         |
|-----------------------|-----------------------------------------------------------------------------|
| All matching requests | `[GlobalPipelineBehavior]` on the behavior                                  |
| All matching requests | `services.AddGlobalPipelineBehavior(typeof(LoggingRequestBehavior<>))`      |
| One request           | `[PipelineBehavior(typeof(AuditGetUserBehavior))]` on the request's handler |

A global behavior applies to every request that satisfies its type constraints. Requests with and without a response use different interfaces, so covering both takes two behaviors. A behavior can also target a shared base type or interface, e.g. `IPipelineBehavior<IRequest>`.

On a handler that implements multiple handler interfaces, `[PipelineBehavior]` applies the behavior to each compatible request.

Use `AddGlobalPipelineBehavior` for behaviors from another project or package; the attribute is only read from source in the current project. The generator evaluates the call at compile time:

- The behavior must be a `typeof` expression and the order a constant; otherwise error `SHMED002` is reported.
- The call must be in the project that defines the requests.
- Wrapping the call in a runtime condition has no effect; the behavior is always applied.

All three accept an order, which defaults to `0`. Lower values run first on entry and last on exit; ties are ordered by the fully qualified behavior type name. A behavior applied in several ways runs once, using the order from the handler attribute, then the registration, then the global attribute.

Add `[IgnoreGlobalPipelineBehavior]` to a handler to skip all global behaviors for its request, no matter how they were made global. Behaviors applied with `[PipelineBehavior]` on that handler still run. Like `[PipelineBehavior]`, it must be in the project that defines the request.

Dispatch for a generic request is generated once for all type arguments. Both handler attributes therefore need a generic handler, e.g. `Handler<T> : IQueryHandler<GetItem<T>, T>`. On a handler for a closed request such as `GetItem<int>`, `[PipelineBehavior]` reports `SHMED004` and `[IgnoreGlobalPipelineBehavior]` has no effect.

```csharp
[IgnoreGlobalPipelineBehavior]
[PipelineBehavior(typeof(AuditGetUserBehavior))]
public sealed class GetUserHandler : IQueryHandler<GetUser, UserDetails>
```

The following handler sets an explicit order:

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

Requires the .NET SDK pinned in `global.json`.

Run all checks (build, test, lint, license) with:

```bash
make check
```

See [CONTRIBUTING.md](CONTRIBUTING.md) and [CHANGELOG.md](CHANGELOG.md).

## License

This project is licensed under the [MIT License](LICENSE).
