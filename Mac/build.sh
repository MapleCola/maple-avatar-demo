#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
source env.sh
bash core.sh
app="$BUILD/메이플 파트너.app"
res="$app/Contents/Resources"
mkdir -p "$app/Contents/MacOS" "$res/Core" "$res/Runtime/shared/Microsoft.NETCore.App"
if [ ! -f "$res/Runtime/host/fxr/8.0.34/libhostfxr.dylib" ]; then
    mkdir -p "$res/Runtime/host/fxr"
    cp -R "$DOTNET_ROOT/host/fxr/8.0.34" "$res/Runtime/host/fxr/"
    cp -R "$DOTNET_ROOT/shared/Microsoft.NETCore.App/8.0.34" "$res/Runtime/shared/Microsoft.NETCore.App/"
    cp "$DOTNET_ROOT"/{LICENSE,ThirdPartyNotices}.txt "$res/Runtime/"
fi
cp "$BUILD/bin"/PetCore.{dll,deps.json,runtimeconfig.json} "$res/Core/"
# Do not carry illustrations from an earlier development build into an update.
if [ -e "$res/ChecklistIcons" ]; then
    mv "$res/ChecklistIcons" "$(mktemp -d "$BUILD/old-checklist.XXXXXX")/"
fi
cp Info.plist "$app/Contents/"
if [ -f Pet.icns ];then cp Pet.icns "$res/";fi
mkdir -p "$app/Contents/Helpers"
swiftc -target arm64-apple-macos14.4 -swift-version 5 -O -module-cache-path "$BUILD/swift-cache" -file-prefix-map "$PWD"=. Installer/main.swift -o "$app/Contents/Helpers/MapleUpdate"
codesign -f -s - --timestamp=none "$app/Contents/Helpers/MapleUpdate"
swiftc ${FLAGS:-} -target arm64-apple-macos14.4 -swift-version 5 -O -module-cache-path "$BUILD/swift-cache" -file-prefix-map "$PWD"=. Native/*.swift -o "$app/Contents/MacOS/MapleAvatar"
codesign -f -s - --timestamp=none "$app"
codesign --verify --deep --strict "$app"
