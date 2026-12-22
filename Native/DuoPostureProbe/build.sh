#!/bin/bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
SDK="$(xcrun --sdk iphonesimulator --show-sdk-path)"
OUT="${TMPDIR:-/tmp}/gof2-duo-probe"
APP="$OUT/DuoPostureProbe.app"
rm -rf "$OUT"
mkdir -p "$APP"
xcrun clang -fobjc-arc -arch arm64 -isysroot "$SDK" -mios-simulator-version-min=16.0 \
  -framework UIKit -framework Foundation -I"$ROOT/Assets/Plugins/iOS" \
  "$ROOT/Assets/Plugins/iOS/DuoPostureCore.mm" "$ROOT/Native/DuoPostureProbe/main.m" -o "$APP/DuoPostureProbe"
cat > "$APP/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>com.joppietoppie.gof2.duopostureprobe</string>
<key>CFBundleExecutable</key><string>DuoPostureProbe</string>
<key>CFBundleName</key><string>DuoPostureProbe</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.0</string>
<key>CFBundleVersion</key><string>1</string>
<key>UILaunchStoryboardName</key><string></string>
<key>LSRequiresIPhoneOS</key><true/>
</dict></plist>
PLIST
xcrun simctl install booted "$APP"
xcrun simctl launch booted com.joppietoppie.gof2.duopostureprobe
echo "Built and launched $APP"

# Device note: replace --sdk iphonesimulator with --sdk iphoneos, sign the app with the owner's development identity,
# and use `xcrun devicectl device install app --device <UDID> "$APP"` on Xcode 27.3.
