#!/usr/bin/env bash
# iOS builds and checks.
#   tools/ios.sh app                 unsigned device app from Builds/iOS, with the size gate
#   tools/ios.sh simulator <udid>    build for the simulator, install, and time the start-up there
#   tools/ios.sh device <id>         sign with your own team, install on a paired phone, time the start-up
#                                    needs FLINT_IOS_TEAM=<team id>; Xcode must be signed in to that account;
#                                    the phone must be paired, unlocked and in Developer Mode
set -euo pipefail
cd "$(dirname "$0")/.."

compile() { # project folder, sdk, derived data, then extra xcodebuild arguments; unsigned unless they sign
  local project="$1" sdk="$2" derived="$3"
  shift 3
  local signing=(CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO)
  [ $# -gt 0 ] && signing=()
  xcodebuild -project "$project/Unity-iPhone.xcodeproj" -scheme Unity-iPhone -configuration Release -sdk "$sdk" \
    -derivedDataPath "$derived" ${signing[@]+"${signing[@]}"} "$@" build > "$derived.log" 2>&1 || {
    grep -E 'error:|BUILD FAILED' "$derived.log" | sort -u | head -20; exit 1; }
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
  device)
    DEVICE="${2:?usage: $0 device <id from: xcrun devicectl list devices>}"
    TEAM="${FLINT_IOS_TEAM:?set FLINT_IOS_TEAM to your Apple developer team id}"
    tools/build.sh ios
    # Automatic signing: Xcode registers the app id and makes the profile in the team's account.
    compile Builds/iOS iphoneos Artifacts/ios/signed -destination 'generic/platform=iOS' -allowProvisioningUpdates \
      DEVELOPMENT_TEAM="$TEAM" CODE_SIGN_STYLE=Automatic
    APP=$(ls -d Artifacts/ios/signed/Build/Products/Release-iphoneos/*.app)
    BUNDLE=$(/usr/libexec/PlistBuddy -c 'Print CFBundleIdentifier' "$APP/Info.plist")
    xcrun devicectl device install app --device "$DEVICE" "$APP" > Artifacts/ios/install.log 2>&1 || {
      tail -20 Artifacts/ios/install.log; exit 1; }
    echo "installed $BUNDLE"
    # The phone has to be unlocked for the launches.
    python3 tools/measure.py startup --launches 7 --timeout 90 -- \
      xcrun devicectl device process launch --console --terminate-existing --device "$DEVICE" "$BUNDLE" ;;
  *) echo "usage: $0 <app|simulator udid|device id>"; exit 64 ;;
esac
