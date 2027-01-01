#!/usr/bin/env bash
# Starts the app in the simulator and then plays the agent: edits a file, makes a mistake, puts it right. The app
# compiles each change itself. Then it stops the app at a line. IPAD is the simulator, APP_ID the app.
set -u
out="$PWD/artifacts/loop.txt"; err="$PWD/artifacts/loop-err.txt"
snap() { xcrun simctl io "$IPAD" screenshot "artifacts/$1.png" && sips -Z 1000 "artifacts/$1.png" --out "/tmp/$1.png" > /dev/null && base64 -i "/tmp/$1.png" | fold -w 4000 | sed "s/^/SNAP $1 /"; }
# .NET's console goes to one of the two files, depending on the version.
wait_for() { for _ in $(seq 90); do [ "$(cat "$out" "$err" 2> /dev/null | grep -c "SPIKE $1")" -ge "$2" ] && return 0; sleep 1; done; echo "never saw '$1' $2 times"; cut -c1-600 "$out" "$err"; exit 1; }

xcrun simctl launch --stdout="$out" --stderr="$err" "$IPAD" "$APP_ID" &
wait_for "showing it" 1; sleep 2; snap native-1-first
work="$(xcrun simctl get_app_container "$IPAD" "$APP_ID" data)/Documents/work"
file=docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs
mkdir -p "$work/$(dirname "$file")"

sed 's/"Errands"/"Errands, edited while it runs"/; s/KitButtonKind.Accent/KitButtonKind.Danger/' "$file" > "$work/$file"
wait_for "showing it" 2; sleep 2; snap native-2-edited
sed 's/theme.Muted/theme.Mutd/' "$file" > "$work/$file"
wait_for "build 3" 1; sleep 2; snap native-3-mistake
cp "$file" "$work/$file"
wait_for "showing it" 3
cut -c1-600 "$out" "$err"
pkill -f "Ios.app/Ios" || true

out="$PWD/artifacts/debug.txt"; err="$PWD/artifacts/debug-err.txt"
xcrun simctl launch --stdout="$out" --stderr="$err" "$IPAD" "$APP_ID" debug &
wait_for "stopped at" 1; sleep 2; snap native-4-stopped
wait_for "going on" 2; sleep 2; snap native-5-went-on
cut -c1-600 "$out" "$err"
pkill -f "Ios.app/Ios" || true
