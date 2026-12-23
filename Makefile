# =============================================================================
# Makefile for SecureHive.MediatR
#
# Shortcuts for the common development commands. Run `make` or `make help`
# to list all targets.
# =============================================================================

# Auto-detect the solution so the Makefile survives renames (e.g. by setup.sh).
# Override with `make <target> SOLUTION=Other.slnx` if needed.
SOLUTION      ?= $(firstword $(wildcard *.slnx))
CONFIGURATION ?= Debug
RESULTS_DIR   := TestResults
COVERAGE_DIR  := $(RESULTS_DIR)/coverage

.DEFAULT_GOAL := help

.PHONY: help
help: ## Show this help
	@awk 'BEGIN {FS = ":.*##"; printf "Usage: make \033[36m<target>\033[0m\n\nTargets:\n"} \
		/^[a-zA-Z_-]+:.*##/ { printf "  \033[36m%-15s\033[0m %s\n", $$1, $$2 }' $(MAKEFILE_LIST)

.PHONY: tools
tools: ## Restore local dotnet tools
	dotnet tool restore

.PHONY: restore
restore: tools ## Restore tools and NuGet packages
	dotnet restore $(SOLUTION)

.PHONY: build
build: ## Build the solution
	dotnet build $(SOLUTION) --configuration $(CONFIGURATION)

.PHONY: test
test: ## Run all tests
	dotnet test --solution $(SOLUTION) --configuration $(CONFIGURATION)

.PHONY: coverage
coverage: tools ## Run tests with code coverage and generate an HTML report
	rm -rf $(RESULTS_DIR)
	dotnet test --solution $(SOLUTION) --configuration $(CONFIGURATION) \
		--results-directory $(abspath $(RESULTS_DIR)) \
		--coverage --coverage-output-format cobertura
	dotnet tool run reportgenerator \
		-reports:"$(RESULTS_DIR)/**/*.cobertura.xml" \
		-targetdir:"$(COVERAGE_DIR)" \
		-reporttypes:"Html;TextSummary"
	@cat $(COVERAGE_DIR)/Summary.txt
	@echo "HTML report: $(COVERAGE_DIR)/index.html"

.PHONY: format
format: ## Apply code formatting
	dotnet format $(SOLUTION)

.PHONY: lint
lint: ## Verify code formatting without changing files
	dotnet format $(SOLUTION) --verify-no-changes

.PHONY: license
license: tools ## Check NuGet package licenses
	dotnet tool run nuget-license -i $(SOLUTION) --include-transitive \
		--allowed-license-types nuget-allowed-types.json \
		--error-only \
		--ignored-packages nuget-ignored-packages.json \
		--licenseurl-to-license-mappings nuget-url-mappings.json \
		--licensefile-to-license-mappings nuget-file-mappings.json \
		--override-package-information nuget-package-overrides.json

.PHONY: outdated
outdated: ## List outdated NuGet packages
	dotnet list $(SOLUTION) package --outdated

.PHONY: version
version: tools ## Show the GitVersion-calculated version
	dotnet tool run dotnet-gitversion -- --show-variable SemVer

.PHONY: clean
clean: ## Clean build output and test results
	dotnet clean $(SOLUTION) --configuration $(CONFIGURATION)
	rm -rf $(RESULTS_DIR)

.PHONY: check
check: restore build test lint license ## Run all pre-PR checks (build, test, lint, license)
