#!/usr/bin/env bash
# Opens a page in Safari on the simulated iPad and waits until it says it is done.
# safari.sh <wwwroot> <port> <address after the slash> <name> <what to wait for> <seconds>
set -u
log="$PWD/artifacts/$4.txt"
node "$SPIKE/serve.mjs" "$1" "$2" "$log" > /dev/null &
server=$!
sleep 1
xcrun simctl openurl "$IPAD" "http://localhost:$2/$3"
for _ in $(seq "$6"); do grep -qE "$5|PAGE ERROR" "$log" 2> /dev/null && break; sleep 1; done
sleep 2
xcrun simctl io "$IPAD" screenshot "artifacts/$4.png"
sips -Z 1000 "artifacts/$4.png" --out /tmp/s.png > /dev/null && base64 -i /tmp/s.png | fold -w 4000 | sed "s/^/SNAP $4 /"
cut -c1-800 "$log"
kill $server
