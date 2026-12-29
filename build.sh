#!/bin/sh
set -eu
cd "$(dirname "$0")"
dotnet build NodeWatchSakura.csproj -c Release
dotnet run --project tests/Check.csproj -c Release
