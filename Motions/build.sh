#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")"
destination="${1:-../아바타 동작 보기.app}"
if [[ -e "$destination" ]]; then
    echo "같은 경로에 파일이 있습니다. 다른 .app 출력 경로를 지정해 주세요." >&2
    exit 1
fi
temp="$(mktemp -d "${TMPDIR:-/tmp}/AvatarMotions.XXXXXX")"
app="$temp/아바타 동작 보기.app"
mkdir -p "$app/Contents/MacOS"
cp Info.plist "$app/Contents/Info.plist"
/usr/bin/plutil -lint "$app/Contents/Info.plist"
/usr/bin/swiftc -target "$(uname -m)-apple-macos14.4" -swift-version 5 -O -warnings-as-errors \
    -module-cache-path "${SWIFT_MODULECACHE_PATH:-$temp/Cache}" \
    -file-prefix-map "$PWD"=. Main.swift Gallery.swift Motions.swift Views.swift Source.swift -o "$app/Contents/MacOS/AvatarMotions"
/usr/bin/codesign --force --sign - --timestamp=none "$app"
/usr/bin/codesign --verify --strict "$app"
mv "$app" "$destination"
echo "$destination"
