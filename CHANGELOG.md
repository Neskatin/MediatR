# Change Log - SecureHive.MediatR

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](http://keepachangelog.com/)
and this project adheres to [Semantic Versioning](http://semver.org/).

## [Unreleased]

### Added

- Initial GitHub Packages release of `SecureHive.MediatR`, `SecureHive.MediatR.Abstractions`, and `SecureHive.MediatR.SourceGenerators`, migrated from Azure DevOps.
- Explicit request, command, and query contracts with `ValueTask<ErrorOr<TResponse>>` results and cancellation support.
- Microsoft dependency injection registration with `AddSecureHiveMediator()`.
- Strongly typed, source-generated `SendAsync` methods for concrete requests.
- Static pipeline behaviors, including constrained generic behaviors and handler-specific ordering with `[PipelineBehavior]`.
- Compiler diagnostic `SHMED001` for multiple handlers targeting the same request.
- A runnable console sample with command, query, and pipeline behavior examples.

### Changed

- `SecureHive.MediatR` and `SecureHive.MediatR.Abstractions` target .NET 11 instead of .NET 10.
