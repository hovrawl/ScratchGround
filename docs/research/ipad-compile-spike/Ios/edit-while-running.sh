#!/usr/bin/env bash
# Starts the app in the simulator and then plays the agent: edits a file, makes a mistake, puts it right. The app
# compiles each change itself. IPAD is the simulator, APP_ID the app.
set -u
out="$PWD/artifacts/loop.txt"
snap() { xcrun simctl io "$IPAD" screenshot "artifacts/$1.png" && sips -Z 900 "artifacts/$1.png" --out "/tmp/$1.png" > /dev/null && base64 -i "/tmp/$1.png" | fold -w 4000 | sed "s/^/SNAP $1 /"; }
wait_for() { for _ in $(seq 60); do [ "$(grep -c "SPIKE $1" "$out")" -ge "$2" ] && return 0; sleep 1; done; echo "never saw '$1' $2 times"; cat "$out"; exit 1; }

xcrun simctl launch --stdout="$out" --stderr="$PWD/artifacts/loop-err.txt" "$IPAD" "$APP_ID"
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
cat "$out" artifacts/loop-err.txt | cut -c1-600
