#!/usr/bin/env bash
# The whole loop for real: the app follows a GitHub branch while somebody, somewhere, pushes to it. Takes pictures of
# each build for four minutes at most, or until the fourth one.
set -u
out="$PWD/artifacts/follow.txt"; err="$PWD/artifacts/follow-err.txt"
SIMCTL_CHILD_GITHUB_TOKEN="$GITHUB_TOKEN" xcrun simctl launch --stdout="$out" --stderr="$err" "$IPAD" "$APP_ID" follow "$1" "$2" &
seen=0
for _ in $(seq 110); do
  now=$(cat "$out" "$err" 2> /dev/null | grep -c "SPIKE build")
  if [ "$now" -gt "$seen" ]; then
    seen=$now; sleep 2; xcrun simctl io "$IPAD" screenshot "artifacts/follow-$seen.png"; date -u +"%T after build $seen"
    sips -Z 1000 "artifacts/follow-$seen.png" --out "/tmp/f.png" > /dev/null && base64 -i /tmp/f.png | fold -w 4000 | sed "s/^/SNAP follow-$seen /"
  fi
  [ "$seen" -ge 4 ] && break
  sleep 2
done
cut -c1-500 "$out" "$err"
xcrun simctl terminate "$IPAD" "$APP_ID"
