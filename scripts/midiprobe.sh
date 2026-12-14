#!/bin/sh
# Compiles and runs Tools/MidiProbe (read-only GP-200 MIDI test).
# Usage: ./scripts/midiprobe.sh [tudo|portas|ler|autoteste] [--entrada "nome"] [--saida "nome"] [--hex]
set -eu
root=$(cd "$(dirname "$0")/.." && pwd)
project="$root/Tools/MidiProbe/MidiProbe.csproj"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
# NuGet.Config clears package sources on purpose; name nuget.org explicitly, like build-app.ps1.
dotnet restore "$project" --configfile "$root/NuGet.Config" --source https://api.nuget.org/v3/index.json -v quiet
dotnet build "$project" -c Release --no-restore -v quiet -nologo -o "$root/artifacts/midiprobe" >/dev/null
exec dotnet "$root/artifacts/midiprobe/MidiProbe.dll" "$@"
