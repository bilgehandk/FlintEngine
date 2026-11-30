#!/usr/bin/env bash
# iOS checks that need no signing identity.
#   tools/ios.sh app                 unsigned device app from Builds/iOS, with the size gate
#   tools/ios.sh simulator <udid>    build for the simulator, install, and time the start-up there
set -euo pipefail
cd "$(dirname "$0")/.."

compile() { # project folder, sdk, derived data
  xcodebuild -project "$1/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release -sdk "$2" \
    -derivedDataPath "$3" CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO build > "$3.log" 2>&1 || {
    grep -E 'error:|BUILD FAILED' "$3.log" | sort -u | head -20; exit 1; }
}

mkdir -p Artifacts/ios
case "${1:-}" in
  app)
    tools/build.sh ios
    compile Builds/iOS iphoneos Artifacts/ios/device
    APP=$(ls -d Artifacts/ios/device/Build/Products/Release-iphoneos/*.app)
    python3 tools/measure.py size ios-app "$APP" ;;
  simulator)
    UDID="${2:?usage: $0 simulator <udid>}"
    tools/build.sh ios-simulator
    compile Builds/iOSSimulator iphonesimulator Artifacts/ios/simulator
    APP=$(ls -d Artifacts/ios/simulator/Build/Products/Release-iphonesimulator/*.app)
    BUNDLE=$(/usr/libexec/PlistBuddy -c 'Print CFBundleIdentifier' "$APP/Info.plist")
    xcrun simctl bootstatus "$UDID" -b > /dev/null
    xcrun simctl install "$UDID" "$APP"
    echo "installed $BUNDLE"
    python3 tools/measure.py startup --launches 7 --timeout 90 -- \
      xcrun simctl launch --console-pty --terminate-running-process "$UDID" "$BUNDLE" ;;
  *) echo "usage: $0 <app|simulator udid>"; exit 64 ;;
esac
