#!/usr/bin/env bash
# Starts a simulated iPad and puts the app on it, unless the check is one for Safari.
set -eu
mkdir -p artifacts
sudo xcode-select -s "/Applications/Xcode_$XCODE.app"
sudo mdutil -a -i off > /dev/null 2>&1 || true
sysctl -n machdep.cpu.brand_string hw.ncpu hw.memsize
id=$(xcrun simctl list devices available -j | jq -r '[.devices[][] | select(.name | startswith("iPad"))][0].udid')
xcrun simctl list devices available | grep "$id"
echo "IPAD=$id" >> "$GITHUB_ENV"
xcrun simctl boot "$id"
xcrun simctl bootstatus "$id" | tail -2
case $1 in safari*) ;; *) ditto -x -k built/app.zip . && { [ ! -f sdk/sdk.zip ] || cp sdk/sdk.zip Ios.app/; } && xcrun simctl install "$id" Ios.app ;; esac
sleep 60 # a new iPad goes on setting itself up for a while, which made the first timings ten times too long
