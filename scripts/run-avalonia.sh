#!/bin/sh
# Compiles and opens the Avalonia editor (Editor.Avalonia, stage 3a of the macOS port).
# Usage: ./scripts/run-avalonia.sh [--english|--spanish] [preset.prst ...]
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
project="$root/Editor.Avalonia/Gp200.Replica.Avalonia.csproj"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 AVALONIA_TELEMETRY_OPTOUT=1
# NuGet.Config clears package sources on purpose; name nuget.org explicitly, like build-app.ps1.
dotnet restore "$project" --configfile "$root/NuGet.Config" --source https://api.nuget.org/v3/index.json -v quiet
dotnet build "$project" --no-restore -v quiet -nologo -o "$root/artifacts/avalonia" >/dev/null
exec "$root/artifacts/avalonia/GP200 Replica" "$@"
