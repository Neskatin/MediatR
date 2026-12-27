# Change Log - SecureHive.MediatR

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](http://keepachangelog.com/)
and this project adheres to [Semantic Versioning](http://semver.org/).

## [Unreleased]

## [2.0.0] - 2026-12-27

### Added

- `SecureHive.MediatR` and `SecureHive.MediatR.Abstractions` are now marked as compatible with trimming and Native AOT.

### Changed

- `SecureHive.MediatR` now includes the source generator, so a single package reference is enough.

### Removed

- **Breaking:** The separate `SecureHive.MediatR.SourceGenerators` package is no longer published. Remove its reference when upgrading.

## [1.0.0] - 2026-12-23

### Added

- Initial release of `SecureHive.MediatR`, `SecureHive.MediatR.Abstractions`, and `SecureHive.MediatR.SourceGenerators`, migrated from Azure DevOps.
- Explicit request, command, and query contracts with `ValueTask<TResponse>` or `ValueTask` results and cancellation support.
- Microsoft dependency injection registration with `AddSecureHiveMediator()`.
- Strongly typed, source-generated `SendAsync` methods for concrete requests.
- Static pipeline behaviors, applied per handler with `[PipelineBehavior]` or to all matching requests with `[GlobalPipelineBehavior]` or `AddGlobalPipelineBehavior()`.
- `[IgnoreGlobalPipelineBehavior]` to exclude a handler's request from all global pipeline behaviors.
- Compiler diagnostic `SHMED001` for multiple handlers targeting the same request.
- Compiler diagnostic `SHMED002` for global pipeline behaviors that cannot be applied.
- Compiler diagnostic `SHMED003` for requests whose type or response type is inaccessible to generated code.
- Compiler diagnostic `SHMED004` for `[PipelineBehavior]` behaviors that cannot be applied to the handler.
- A runnable console sample with command, query, and pipeline behavior examples.

### Changed

- `SecureHive.MediatR` and `SecureHive.MediatR.Abstractions` target .NET 11 instead of .NET 10.
- **Breaking:** Handlers, pipeline behaviors, and `SendAsync` return the response type declared by the request instead of wrapping it in `ErrorOr<TResponse>`. Requests without a response return `ValueTask`. To keep the previous results, declare them explicitly, e.g. `IQuery<ErrorOr<User>>`.
- **Breaking:** Pipeline behaviors are no longer applied automatically. Mark them with `[GlobalPipelineBehavior]`, register them with `AddGlobalPipelineBehavior()`, or add them to a handler with `[PipelineBehavior]`.
- Generic pipeline behaviors can target a wrapped response type, e.g. `IPipelineBehavior<TRequest, Result<TValue>>`.
