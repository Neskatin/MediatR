#!/usr/bin/env bash
# =============================================================================
# Script: setup.sh
#
# Purpose:
#   Turns a repository created from the Blueprint.Dotnet template into a
#   ready-to-use project in one go. Removes itself when finished.
#
# Steps:
#   - Replaces the template name, repository URL, and description
#   - Renames Blueprint.Dotnet.slnx to <ProjectName>.slnx
#   - Points the GitHub Packages NuGet source to the repository owner
#   - Updates authors, company, and license year
#   - Enables the GitHub workflows (removes the template repository guard)
#   - Removes the blueprint section from README.md
#   - Optionally creates the GitHub environment and restricts the default
#     GitHub Actions token to read-only via the GitHub CLI (gh)
#   - Deletes this script
#
# Usage:
#   ./setup.sh                      # interactive, defaults from folder name, git remote, git config
#   ./setup.sh --name My.Project --description "My project" --yes
#   ./setup.sh --help
#
#   Execute the script, do not source it ("source setup.sh" / ". setup.sh"):
#   sourcing runs it in your current shell, where "exit" closes the terminal.
# =============================================================================

# Refuse to run when sourced: "exit" and "set -e" would kill the calling shell.
if [ "${BASH_SOURCE[0]}" != "$0" ]; then
  printf '\033[1;31merror:\033[0m Do not source setup.sh. Run it instead: ./setup.sh %s\n' "$*" >&2
  return 1
fi

set -euo pipefail

# ------------------------------------------------------------
# Template values (replaced in the new repository)
# ------------------------------------------------------------
TEMPLATE_NAME="Blueprint.Dotnet"
TEMPLATE_OWNER="Neskatin"
TEMPLATE_SLUG="${TEMPLATE_OWNER}/${TEMPLATE_NAME}"
TEMPLATE_URL="https://github.com/${TEMPLATE_SLUG}"
TEMPLATE_DESCRIPTION="Blueprint/Boilerplate for .NET projects."
TEMPLATE_PACKAGE_PATTERN="SecureHive.*"

SCRIPT_PATH="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/$(basename "${BASH_SOURCE[0]}")"
ROOT_DIR="$(dirname "$SCRIPT_PATH")"
cd "$ROOT_DIR"

# ------------------------------------------------------------
# Helpers
# ------------------------------------------------------------
info() { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
warn() { printf '\033[1;33mwarning:\033[0m %s\n' "$*" >&2; }
die() {
  printf '\033[1;31merror:\033[0m %s\n' "$*" >&2
  exit 1
}

usage() {
  cat <<EOF
Usage: ./setup.sh [options]

Options:
  -n, --name NAME              Project name (default: folder name)
  -u, --url URL                Repository URL (default: git remote origin)
  -d, --description TEXT       Short project description
  -a, --authors TEXT           Package authors (default: value in Directory.Build.props)
  -c, --company TEXT           Package company (default: value in Directory.Build.props)
  -e, --environment NAME       GitHub environment for publishing/tagging (default: project name)
  -p, --package-pattern GLOB   Private GitHub Packages pattern (default: ${TEMPLATE_PACKAGE_PATTERN})
      --github / --no-github   Configure the GitHub repository with gh (default: ask, yes)
      --keep-script            Do not delete setup.sh at the end
  -y, --yes                    Do not ask; use options and defaults
  -h, --help                   Show this help
EOF
}

# Replace a literal string in the given files (no regex, safe for any characters).
replace_literal() {
  local from="$1" to="$2"
  shift 2
  [ "$#" -gt 0 ] || return 0
  FROM="$from" TO="$to" perl -pi -e 's/\Q$ENV{FROM}\E/$ENV{TO}/g' "$@"
}

# All text files of the repository (except .git and this script) containing a literal string.
files_containing() {
  grep -rlIF --exclude-dir=.git --exclude="$(basename "$SCRIPT_PATH")" -- "$1" . || true
}

replace_everywhere() {
  local from="$1" to="$2" files=()
  [ "$from" != "$to" ] || return 0
  mapfile -t files < <(files_containing "$from")
  replace_literal "$from" "$to" "${files[@]}"
}

# Read a value interactively with a default.
ask() {
  local var="$1" question="$2" default="$3" answer
  if [ "$ASSUME_YES" = true ] || [ ! -t 0 ]; then
    printf -v "$var" '%s' "$default"
    return
  fi
  read -r -p "$question [${default}]: " answer
  printf -v "$var" '%s' "${answer:-$default}"
}

ask_yes_no() {
  local question="$1" default="$2" answer
  if [ "$ASSUME_YES" = true ] || [ ! -t 0 ]; then
    [ "$default" = y ]
    return
  fi
  read -r -p "$question [$([ "$default" = y ] && echo Y/n || echo y/N)]: " answer
  answer="${answer:-$default}"
  [[ "$answer" =~ ^[Yy] ]]
}

xml_value() {
  sed -nE "s|.*<$1>(.*)</$1>.*|\1|p" Directory.Build.props | head -n 1
}

# https://github.com/owner/repo(.git) | git@github.com:owner/repo(.git) -> https://github.com/owner/repo
normalize_url() {
  local url="$1"
  url="${url%.git}"
  url="${url%/}"
  if [[ "$url" =~ ^git@([^:]+):(.+)$ ]]; then
    url="https://${BASH_REMATCH[1]}/${BASH_REMATCH[2]}"
  elif [[ "$url" =~ ^ssh://git@([^/]+)/(.+)$ ]]; then
    url="https://${BASH_REMATCH[1]}/${BASH_REMATCH[2]}"
  fi
  # Strip credentials (https://user@github.com/...)
  url="$(sed -E 's|^(https?://)[^@/]+@|\1|' <<<"$url")"
  printf '%s' "$url"
}

# ------------------------------------------------------------
# Arguments
# ------------------------------------------------------------
NAME="" URL="" DESCRIPTION="" AUTHORS="" COMPANY="" ENVIRONMENT="" PACKAGE_PATTERN=""
CONFIGURE_GITHUB="" KEEP_SCRIPT=false ASSUME_YES=false

while [ "$#" -gt 0 ]; do
  case "$1" in
    -n | --name) NAME="${2:?missing value for $1}"; shift 2 ;;
    -u | --url) URL="${2:?missing value for $1}"; shift 2 ;;
    -d | --description) DESCRIPTION="${2:?missing value for $1}"; shift 2 ;;
    -a | --authors) AUTHORS="${2:?missing value for $1}"; shift 2 ;;
    -c | --company) COMPANY="${2:?missing value for $1}"; shift 2 ;;
    -e | --environment) ENVIRONMENT="${2:?missing value for $1}"; shift 2 ;;
    -p | --package-pattern) PACKAGE_PATTERN="${2:?missing value for $1}"; shift 2 ;;
    --github) CONFIGURE_GITHUB=true; shift ;;
    --no-github) CONFIGURE_GITHUB=false; shift ;;
    --keep-script) KEEP_SCRIPT=true; shift ;;
    -y | --yes) ASSUME_YES=true; shift ;;
    -h | --help) usage; exit 0 ;;
    *) usage >&2; die "Unknown option: $1" ;;
  esac
done

# ------------------------------------------------------------
# Preconditions
# ------------------------------------------------------------
command -v perl >/dev/null || die "perl is required."
[ -f "${TEMPLATE_NAME}.slnx" ] || die "${TEMPLATE_NAME}.slnx not found. Was setup already run?"

# ------------------------------------------------------------
# Collect values
# ------------------------------------------------------------
DEFAULT_URL=""
if git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  DEFAULT_URL="$(git remote get-url origin 2>/dev/null || true)"
fi
DEFAULT_URL="$(normalize_url "${DEFAULT_URL}")"

if [ -z "$NAME" ]; then
  DEFAULT_NAME="$(basename "$ROOT_DIR")"
  if [ -n "$DEFAULT_URL" ]; then
    DEFAULT_NAME="$(basename "$DEFAULT_URL")"
  fi
  ask NAME "Project name" "$DEFAULT_NAME"
fi
[[ "$NAME" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || die "Invalid project name '$NAME' (letters, digits, '.', '_', '-')."
[ "$NAME" != "$TEMPLATE_NAME" ] || die "Project name must differ from the template name '$TEMPLATE_NAME'."

[ -n "$URL" ] || ask URL "Repository URL" "${DEFAULT_URL:-https://github.com/${TEMPLATE_OWNER}/${NAME}}"
URL="$(normalize_url "$URL")"
[[ "$URL" =~ ^https://github\.com/([^/]+)/([^/]+)$ ]] || die "Repository URL must look like https://github.com/<owner>/<repo>: '$URL'"
OWNER="${BASH_REMATCH[1]}"
SLUG="${OWNER}/${BASH_REMATCH[2]}"
[ "$SLUG" != "$TEMPLATE_SLUG" ] || die "This is the template repository itself. Create a new repository from the template first."

[ -n "$DESCRIPTION" ] || ask DESCRIPTION "Description" "$NAME"
[ -n "$AUTHORS" ] || ask AUTHORS "Authors" "$(xml_value Authors)"
[ -n "$COMPANY" ] || ask COMPANY "Company" "$(xml_value Company)"
[ -n "$ENVIRONMENT" ] || ask ENVIRONMENT "GitHub environment (publish/tag)" "$NAME"
[ -n "$PACKAGE_PATTERN" ] || ask PACKAGE_PATTERN "Private GitHub Packages pattern" "$TEMPLATE_PACKAGE_PATTERN"

if [ -z "$CONFIGURE_GITHUB" ]; then
  if ask_yes_no "Configure GitHub repository ${SLUG} with gh (environment, Actions PR permission)?" y; then
    CONFIGURE_GITHUB=true
  else
    CONFIGURE_GITHUB=false
  fi
fi

cat <<EOF

  Project name:     $NAME
  Repository:       $URL
  Description:      $DESCRIPTION
  Authors:          $AUTHORS
  Company:          $COMPANY
  Environment:      $ENVIRONMENT
  Package pattern:  $PACKAGE_PATTERN
  Configure GitHub: $CONFIGURE_GITHUB

EOF
ask_yes_no "Apply?" y || die "Aborted. Nothing was changed."

# ------------------------------------------------------------
# 1. Enable workflows (remove the template repository guard)
# ------------------------------------------------------------
info "Enabling GitHub workflows"
GUARD="github.repository != '${TEMPLATE_SLUG}'"
for wf in .github/workflows/*.yml; do
  GUARD="$GUARD" perl -ni -e '
    next if /^\s*if:\s*\Q$ENV{GUARD}\E\s*# blueprint-guard\s*$/;
    s/\Q$ENV{GUARD}\E && //;
    s/\s*# blueprint-guard\s*$/\n/;
    print;
  ' "$wf"
done

# ------------------------------------------------------------
# 2. README: remove the blueprint section
# ------------------------------------------------------------
info "Updating README.md"
perl -0pi -e 's/<!-- blueprint:start -->.*?<!-- blueprint:end -->\n//s' README.md

# ------------------------------------------------------------
# 3. Replace template values (most specific first)
# ------------------------------------------------------------
info "Replacing template values"
replace_everywhere "$TEMPLATE_URL" "$URL"
replace_everywhere "nuget.pkg.github.com/${TEMPLATE_OWNER}/" "nuget.pkg.github.com/${OWNER}/"
replace_everywhere "$TEMPLATE_DESCRIPTION" "$DESCRIPTION"
replace_literal "$TEMPLATE_PACKAGE_PATTERN" "$PACKAGE_PATTERN" NuGet.config nuget-ignored-packages.json README.md
replace_literal "environment: ${TEMPLATE_NAME}" "environment: ${ENVIRONMENT}" .github/workflows/*.yml
replace_literal "Environment \`${TEMPLATE_NAME}\`" "Environment \`${ENVIRONMENT}\`" README.md
replace_everywhere "$TEMPLATE_NAME" "$NAME"

# ------------------------------------------------------------
# 4. Solution file
# ------------------------------------------------------------
info "Renaming ${TEMPLATE_NAME}.slnx -> ${NAME}.slnx"
if git ls-files --error-unmatch "${TEMPLATE_NAME}.slnx" >/dev/null 2>&1; then
  git mv "${TEMPLATE_NAME}.slnx" "${NAME}.slnx"
else
  mv "${TEMPLATE_NAME}.slnx" "${NAME}.slnx"
fi

# ------------------------------------------------------------
# 5. Package metadata and license
# ------------------------------------------------------------
info "Updating Directory.Build.props and LICENSE"
VALUE="$AUTHORS" perl -pi -e 's|<Authors>.*?</Authors>|<Authors>$ENV{VALUE}</Authors>|' Directory.Build.props
VALUE="$COMPANY" perl -pi -e 's|<Company>.*?</Company>|<Company>$ENV{VALUE}</Company>|' Directory.Build.props
VALUE="$(date +%Y) $AUTHORS" perl -pi -e 's/^Copyright \(c\) .*$/Copyright (c) $ENV{VALUE}/' LICENSE

# ------------------------------------------------------------
# 6. GitHub repository settings (optional)
# ------------------------------------------------------------
if [ "$CONFIGURE_GITHUB" = true ]; then
  if ! command -v gh >/dev/null; then
    warn "GitHub CLI (gh) not found. Skipping repository configuration."
  elif ! gh auth status >/dev/null 2>&1; then
    warn "GitHub CLI is not authenticated (gh auth login). Skipping repository configuration."
  else
    info "Creating GitHub environment '${ENVIRONMENT}' in ${SLUG}"
    ENV_PATH="$(jq -rn --arg e "$ENVIRONMENT" '$e | @uri' 2>/dev/null || printf '%s' "$ENVIRONMENT")"
    gh api -X PUT "repos/${SLUG}/environments/${ENV_PATH}" --silent ||
      warn "Could not create environment '${ENVIRONMENT}'."

    info "Restricting the default GitHub Actions token (read-only, no PR approvals)"
    gh api -X PUT "repos/${SLUG}/actions/permissions/workflow" \
      -f default_workflow_permissions=read \
      -F can_approve_pull_request_reviews=false --silent ||
      warn "Could not update the Actions workflow permissions."
  fi
fi

# ------------------------------------------------------------
# 7. Remove this script
# ------------------------------------------------------------
if [ "$KEEP_SCRIPT" = true ]; then
  info "Keeping setup.sh (--keep-script)"
else
  info "Removing setup.sh"
  if git ls-files --error-unmatch "$(basename "$SCRIPT_PATH")" >/dev/null 2>&1; then
    git rm -q -f -- "$SCRIPT_PATH"
  else
    rm -f -- "$SCRIPT_PATH"
  fi
fi

cat <<EOF

Done. ${NAME} is ready.

Next steps:
  - Review the changes: git status && git diff
  - Commit and push: git add -A && git commit -m "Initialize ${NAME} from ${TEMPLATE_NAME}" && git push
  - Install the Mend Renovate GitHub App (https://github.com/apps/renovate) for ${SLUG}
  - Add the Renovate secret GITHUB_PACKAGES_TOKEN (PAT with read:packages) at https://developer.mend.io
  - Protect 'main' and require the "PR Validation" checks
EOF
