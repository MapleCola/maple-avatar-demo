#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
source env.sh
python3 shared.py "$BUILD/shared"
dotnet build Checks/CoreTests/Tests.csproj -c Release -p:SharedPath="$BUILD/shared" -p:UseSharedCompilation=false --disable-build-servers -v:q -o "$BUILD/tests" -warnaserror
dotnet "$BUILD/tests/Tests.dll"
