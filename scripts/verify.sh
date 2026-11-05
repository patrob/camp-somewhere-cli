#!/usr/bin/env bash
set -euo pipefail

if command -v dotnet >/dev/null 2>&1; then
    dotnet_command=(dotnet)
elif [[ -n "${DOTNET_ROOT:-}" && -x "${DOTNET_ROOT}/dotnet" ]]; then
    dotnet_command=("${DOTNET_ROOT}/dotnet")
elif [[ -x "${HOME:-}/.dotnet/dotnet" ]]; then
    dotnet_command=("${HOME}/.dotnet/dotnet")
else
    echo "dotnet SDK is required to run verification." >&2
    exit 127
fi

"${dotnet_command[@]}" test CampSomewhere.slnx --nologo -m:1
