#!/usr/bin/env bash
# Builds the sample with a breakpoint in it, and takes a picture where the app stops. IPAD is the simulator, APP_ID the app.
set -u
out="$PWD/artifacts/debug.txt"; err="$PWD/artifacts/debug-err.txt"
snap() { xcrun simctl io "$IPAD" screenshot "artifacts/$1.png" && sips -Z 1000 "artifacts/$1.png" --out "/tmp/$1.png" > /dev/null && base64 -i "/tmp/$1.png" | fold -w 4000 | sed "s/^/SNAP $1 /"; }
# .NET's console goes to one of the two files, depending on the version.
wait_for() { for _ in $(seq 90); do [ "$(cat "$out" "$err" 2> /dev/null | grep -c "SPIKE $1")" -ge "$2" ] && return 0; sleep 1; done; echo "never saw '$1' $2 times"; cut -c1-600 "$out" "$err"; exit 1; }
xcrun simctl launch --stdout="$out" --stderr="$err" "$IPAD" "$APP_ID" debug &
wait_for "stopped at" 1; sleep 2; snap native-4-stopped
wait_for "going on" 2; sleep 2; snap native-5-went-on
cut -c1-600 "$out" "$err"
