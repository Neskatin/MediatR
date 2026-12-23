# Blueprint.Dotnet

[![PR Validation](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/pr.yml/badge.svg)](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/pr.yml)
[![Nightly](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/nightly.yml/badge.svg)](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/nightly.yml)
[![Deployment](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/deployment.yml/badge.svg)](https://github.com/Neskatin/Blueprint.Dotnet/actions/workflows/deployment.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

Blueprint/Boilerplate for .NET projects.

<!-- blueprint:start -->
## Using this template

This repository is a GitHub template. It gives a new .NET repository a ready-made
build setup, CI/CD pipelines, dependency updates, license checks, and AI agent
instructions, so you can start writing code right away.

### What's included

| Area                 | What you get                                                                                                   |
|----------------------|----------------------------------------------------------------------------------------------------------------|
| Build                | .NET 11 SDK pinned in `global.json`, shared `Directory.Build.props`, nullable enabled, warnings as errors      |
| Packages             | Central package management, transitive pinning, lock files (locked restore in CI)                              |
| NuGet sources        | `NuGet.config` with nuget.org and GitHub Packages, scoped via package source mapping                           |
| Tests                | xUnit v3 on Microsoft.Testing.Platform, code coverage and TRX reports preconfigured for everything in `tests/` |
| Code style           | Extensive `.editorconfig`, enforced with `dotnet format`                                                       |
| Versioning           | GitVersion (ContinuousDelivery) with `+semver:` commit message bumps                                           |
| CI/CD                | PR validation, nightly validation with NuGet Audit, deployment to GitHub Packages with repository tags         |
| Dependency updates   | Renovate configuration for NuGet packages, the .NET SDK, and .NET tools                                        |
| License compliance   | `nuget-license` with an allow-list of licenses                                                                 |
| AI agents            | `AGENTS.md` with coding, testing, and architecture rules, referenced by `CLAUDE.md` and `GEMINI.md`            |
| Developer experience | `Makefile` with shortcuts, issue templates, PR template, changelog                                             |

### Create a new project

1. Click **Use this template** on [GitHub](https://github.com/Neskatin/Blueprint.Dotnet) and create your repository.
2. Clone the new repository and run the setup script from its root:

   ```bash
   ./setup.sh
   ```

   The script asks for a few values and suggests defaults from the folder name,
   the git remote, and `Directory.Build.props`. To run it without prompts:

   ```bash
   ./setup.sh --name My.Project --description "My project" --yes
   ```

   Run `./setup.sh --help` for all options. Execute the script, do not `source` it.

3. Review the changes, then commit and push:

   ```bash
   git status && git diff
   git add -A && git commit -m "Initialize My.Project from Blueprint.Dotnet" && git push
   ```

### What `setup.sh` does

- Replaces the template name, repository URL, and description in all files
- Renames `Blueprint.Dotnet.slnx` to `<ProjectName>.slnx`
- Points the GitHub Packages NuGet source to the owner of your repository
- Updates authors, company, and the license year
- Enables the GitHub workflows (they are disabled in the template repository itself)
- Removes this section from the README
- Optionally, with the GitHub CLI (`gh`): creates the GitHub environment for
  publishing and sets the default GitHub Actions token to read-only
- Deletes itself (keep it with `--keep-script`)

Requirements: `bash`, `perl`, and `git`. `gh` (authenticated) and `jq` are optional.

### After setup

- Install the [Mend Renovate GitHub App](https://github.com/apps/renovate) for your repository.
- Add the Renovate secret `GITHUB_PACKAGES_TOKEN` (classic PAT with `read:packages`)
  in the [Mend developer portal](https://developer.mend.io).
- Protect `main` and require the **PR Validation** checks.
- Add your first projects (see [Project structure](#project-structure)).
<!-- blueprint:end -->

## Prerequisites

- [.NET SDK 11](https://dotnet.microsoft.com/download) (the exact version is pinned in `global.json`)
- `make` (optional, for the shortcuts below)

## Getting started

```bash
make restore   # restore local tools and NuGet packages
make build     # build the solution
make test      # run all tests
```

Before you open a pull request, run all checks at once:

```bash
make check     # restore, build, test, lint, license
```

### Make targets

| Target          | Description                                                  |
|-----------------|--------------------------------------------------------------|
| `make help`     | List all targets                                             |
| `make restore`  | Restore local dotnet tools and NuGet packages                |
| `make build`    | Build the solution                                           |
| `make test`     | Run all tests                                                |
| `make coverage` | Run tests with code coverage and create an HTML report       |
| `make format`   | Apply code formatting                                        |
| `make lint`     | Check code formatting without changing files                 |
| `make license`  | Check the licenses of all NuGet packages                     |
| `make outdated` | List outdated NuGet packages                                 |
| `make version`  | Show the version calculated by GitVersion                    |
| `make clean`    | Remove build output and test results                         |
| `make check`    | Run all pre-PR checks                                        |

Use `CONFIGURATION=Release` to build in release mode, e.g. `make build CONFIGURATION=Release`.

Without `make`, use the `dotnet` CLI directly:

```bash
dotnet tool restore
dotnet build
dotnet test
dotnet format
```

### Private GitHub Packages

Packages matching `SecureHive.*` are restored from GitHub Packages. CI authenticates
this source automatically. Locally, authenticate once with a personal access token
with the `read:packages` scope:

```bash
dotnet nuget update source GitHub -u <github-user> -p <token> --store-password-in-clear-text
```

On Windows, you can omit `--store-password-in-clear-text`.

## Project structure

```text
.
├── src/                       # Application and library projects (packed as NuGet packages)
├── tests/                     # Test projects (xUnit v3, Microsoft.Testing.Platform)
├── .github/                   # Workflows, issue and pull request templates
├── Directory.Build.props      # Shared build and package settings
├── Directory.Packages.props   # Central package versions
├── global.json                # Pinned .NET SDK and test runner
├── GitVersion.yml             # Versioning configuration
├── NuGet.config               # Package sources and source mapping
├── renovate.json5             # Dependency update configuration
└── AGENTS.md                  # Instructions for AI coding agents
```

Conventions:

- Put production projects in `src/` and test projects in `tests/`.
- Name test projects `<Project>.Test` and `<Project>.IntegrationTest`. They get access
  to `internal` members of `<Project>` automatically.
- Projects in `tests/` reference xUnit, code coverage, and TRX reporting automatically.
  Do not add these packages again.
- Add package versions only to `Directory.Packages.props`, never to a project file.
- Commit the `packages.lock.json` files. CI restores in locked mode and fails if
  they are out of date.

Example: add a library and its tests

```bash
dotnet new classlib -o src/My.Library
dotnet new console -o tests/My.Library.Test
dotnet sln add src/My.Library tests/My.Library.Test
dotnet add tests/My.Library.Test reference src/My.Library
```

## CI/CD

All workflows use the reusable workflows from
[Neskatin/Workflows](https://github.com/Neskatin/Workflows).

| Workflow                                            | Trigger                                    | What it does                                                         |
|-----------------------------------------------------|--------------------------------------------|----------------------------------------------------------------------|
| [PR Validation](.github/workflows/pr.yml)           | Pull requests to `main`, manual            | Lint, test, build, and pack (no publishing)                          |
| [Nightly](.github/workflows/nightly.yml)            | Daily at 02:00 UTC on `main`, manual       | Lint, test, build, and NuGet Audit (fails on high vulnerabilities)   |
| [Deployment](.github/workflows/deployment.yml)      | Push to `main` with changes in `src/` etc. | Version, pack, publish to GitHub Packages, tag `v<version>` and `latest` |

Publishing and tagging run in the GitHub Environment `Blueprint.Dotnet`. Add protection
rules there if releases need an approval.

## Versioning

Versions are calculated by [GitVersion](https://gitversion.net) from git history and
`v`-prefixed tags. By default, each release increments the patch version. To bump a
different part, add one of these to a commit message (the
[pull request template](.github/pull_request_template.md) has a block for it):

```text
+semver: major
+semver: minor
+semver: patch
```

Run `make version` to see the version for the current commit.

## Dependency updates

[Renovate](https://docs.renovatebot.com) opens pull requests for NuGet packages, the
.NET SDK in `global.json`, and the tools in `dotnet-tools.json` once a month. Minor
and patch NuGet updates are grouped, major updates get their own pull request.
Security updates ignore the schedule. Nothing is merged automatically.

## License compliance

`make license` checks all direct and transitive packages against the allowed licenses
in `nuget-allowed-types.json`. Run it whenever you add or update a package. Use the
other `nuget-*.json` files to ignore packages or to fix packages with missing or
wrong license information.

## AI coding agents

`AGENTS.md` contains the rules for coding, testing, architecture, and pull requests.
`CLAUDE.md` and `GEMINI.md` reference it, so all agents follow the same rules.
Update `AGENTS.md` when your project's conventions change.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Record notable changes in
[CHANGELOG.md](CHANGELOG.md).

## License

This project is licensed under the [MIT License](LICENSE).
