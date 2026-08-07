#!/usr/bin/env bash
# Runs the Pricing service with the .NET 10 SDK/runtime in ~/.dotnet if present.
set -e

if [ -d "$HOME/.dotnet" ]; then
    export DOTNET_ROOT="$HOME/.dotnet"
    export PATH="$HOME/.dotnet:$PATH"
fi

cd "$(dirname "$0")"
exec dotnet run "$@"
