#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1
if [[ -x "${HOME}/.dotnet/dotnet" ]]; then
  export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
  export PATH="$DOTNET_ROOT:$PATH"
fi
rm -rf dist/windows
dotnet publish src/PowerDB/PowerDB.csproj -c Release -r win-x64 --self-contained true -o dist/windows
echo "Klaar: dist/windows/PowerDB.exe"
