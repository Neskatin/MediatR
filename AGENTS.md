# AGENTS.md

## Project Overview

This repository contains a .NET application. Follow the existing architecture, naming conventions, and coding style before introducing new patterns.

## Coding Guidelines

* Use idiomatic C# and modern .NET conventions.
* Prefer clear, explicit code over clever abstractions.
* Keep public APIs small and intentional.
* Use nullable reference types correctly.
* Prefer dependency injection over static/global state.
* Keep methods focused and easy to test.
* Follow existing folder and namespace structure.
* Warnings are treated as errors, so keep builds clean.
* Package versions are managed centrally in `Directory.Packages.props`; do not add inline package versions to individual project files.

## Testing Guidelines

* Use the `Method_Condition_Expected` naming pattern for tests (e.g., `Build_NoLocations_ReturnsEmptyList`) and avoid using the words `when`, `then`, or `should` in the test name.
* Use the Arrange, Act and Assert (AAA) Pattern and add a comment to each section.
* Add or update tests for behavior changes.
* Prefer unit tests for business logic.
* Use integration tests when validating persistence, APIs, or external boundaries.
* Do not weaken or remove tests unless the behavior is intentionally changed.

## Architecture Guidelines

* Keep domain/business logic independent from infrastructure.
* Avoid leaking database, HTTP, or framework concerns into core logic.
* Use async APIs for I/O-bound work.
* Pass `CancellationToken` where appropriate.
* Avoid unnecessary dependencies.

## Entity Framework Guidelines

* Keep migrations small and reviewable.
* Do not manually edit generated migration code unless necessary.
* Be careful with destructive schema changes.
* Avoid lazy loading unless the project already uses it intentionally.

## API Guidelines

* Keep controllers/endpoints thin.
* Use Minimal Api
* Validate inputs explicitly Data Validation Attributes.
* Return appropriate HTTP status codes.
* Avoid exposing internal models directly.

## Security Guidelines

* Never commit secrets, tokens, certificates, or connection strings.
* Use configuration providers, environment variables, or secret stores.
* Validate external input.
* Avoid logging sensitive data.

## Pull Request Template

- When I ask for a PR Template, use the template in `.github/pull_request_template.md`
- Look at `GitVersion.yml` if it exists, for the Version bump commit message
- Keep yourself as short as possible
- Remove unnecessary parts and do not add unnecessary details
- Do NOT remove the checkbox list items which are not checked
- Do NOT run the tests to generate the template, if I have tests which cover it then I run it before I asked to generate it
- Print me the template as Markdown so I can copy it into my PR

## Pull Request Expectations

Before completing work:

```bash
make check
```

Summarize what changed, what was tested, and any risks or follow-up work.
