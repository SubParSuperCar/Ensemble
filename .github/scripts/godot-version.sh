#!/bin/sh
# Prints the Godot version to build with. The Godot editor keeps EnsembleGame.csproj's SDK line in step with itself, so
# it's the one place the version is written. Godot names a release without a zero patch (4.8, not 4.8.0)
set -eu

version="$(sed -n 's|.*Sdk="Godot.NET.Sdk/\([^"]*\)".*|\1|p' "$(dirname "$0")/../../EnsembleGame.csproj")"
[ -n "${version}" ] || { echo "No Godot.NET.Sdk version in EnsembleGame.csproj" >&2; exit 1; }

echo "${version%.0}"
