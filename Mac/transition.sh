#!/bin/bash
# Package the same Partner build for the existing Pet 1.x installer.
# The original installer validates its own bundle version and receipt.
set -euo pipefail
if [[ $# -ne 2 ]]; then
    echo "Usage: bash Mac/transition.sh <signed Partner app> <empty output directory>" >&2
    exit 2
fi
source_app="$1"
target="$2/메이플 펫.app"
[[ -d "$source_app" && ! -e "$target" && ! -L "$target" ]]
codesign --verify --deep --strict "$source_app"
info="$source_app/Contents/Info.plist"
[[ "$(plutil -extract CFBundleIdentifier raw "$info")" == local.maplecola.AvatarWalkMac ]]
[[ "$(plutil -extract CFBundleShortVersionString raw "$info")" == 0.23.0 ]]
[[ "$(plutil -extract CFBundleVersion raw "$info")" == 12301 ]]
mkdir -p "$2"
cp -R "$source_app" "$target"
info="$target/Contents/Info.plist"
plutil -insert MaplePartnerVersion -string 0.23.0 "$info"
plutil -replace CFBundleShortVersionString -string 1.23.1 "$info"
codesign -f -s - --timestamp=none "$target"
codesign --verify --deep --strict "$target"
