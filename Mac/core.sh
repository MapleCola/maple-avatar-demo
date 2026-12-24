#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
source env.sh
python3 shared.py "$BUILD/shared"
qa=false
if [[ " ${FLAGS:-} " == *" -D QA "* ]]; then qa=true; fi
dotnet build Core/PetCore.csproj -p:PetQA="$qa" -c Release -p:SharedPath="$BUILD/shared" -p:UseSharedCompilation=false --disable-build-servers -v:q -o "$BUILD/bin" -warnaserror
