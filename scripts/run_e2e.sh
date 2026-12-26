#!/usr/bin/env bash
set -euo pipefail

# Enforce zero Python bytecode (__pycache__ / *.pyc) pollution inside the repo.
export PYTHONDONTWRITEBYTECODE=1

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"

export PYTHONPATH="${REPO_ROOT}${PYTHONPATH:+:${PYTHONPATH}}"

cd "${REPO_ROOT}"
exec python3 -B -m tests.e2e.runner "$@"
