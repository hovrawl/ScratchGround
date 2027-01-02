#!/usr/bin/env bash
# One check on the simulated iPad: try.sh <check>. What the app says last also goes to the commit as a status every few
# seconds, since a Mac that hangs takes its log with it.
set -u
check=$1
tell() {
  while sleep 8; do
    last=$(cat artifacts/*.txt 2> /dev/null | grep -aE "SPIKE|^LOG|REPORT|ERROR" | tail -1 | cut -c1-100)
    free=$(memory_pressure -Q 2> /dev/null | tail -1 | grep -o "[0-9]*%")
    curl -s -m 6 -o /dev/null -X POST -H "Authorization: Bearer $GITHUB_TOKEN" "https://api.github.com/repos/$GITHUB_REPOSITORY/statuses/$GITHUB_SHA" \
      -d "$(jq -n --arg c "ipad $check" --arg d "$(date -u +%T) free $free $last" '{state: "pending", context: $c, description: $d}')"
  done
}
tell &
teller=$!
case $check in
  measure|library|msbuild)
    case $check in measure) args="bench small" ;; library) args="bench" ;; *) args="msbuild" ;; esac
    xcrun simctl launch --stdout="$PWD/artifacts/out.txt" --stderr="$PWD/artifacts/err.txt" "$IPAD" "$APP_ID" $args &
    for _ in $(seq 90); do grep -qsE "SPIKE (DONE|THREW)" artifacts/*.txt && break; sleep 3; done
    cut -c1-900 artifacts/out.txt artifacts/err.txt
    xcrun simctl terminate "$IPAD" "$APP_ID"
    site="$(xcrun simctl get_app_container "$IPAD" "$APP_ID" data)/Documents/site"
    if [ "$check" = measure ]; then du -sm "$site" && bash "$SPIKE/Web/safari.sh" "$site" 8101 "" safari-site nothing 20; fi ;;
  edit) bash "$SPIKE/Ios/edit-while-running.sh" ;;
  debug) bash "$SPIKE/Ios/stop-at-a-line.sh" ;;
  follow) bash "$SPIKE/Ios/follow.sh" "$GITHUB_REPOSITORY" research/ipad-compile-loop ;;
  safari-measure) bash "$SPIKE/Web/safari.sh" built/ahead/wwwroot 8103 "?bench" safari-ahead "^LOG DONE" 200 ;;
  safari-follow)
    cp -R built/interpreted/wwwroot/_framework built/ahead/wwwroot/_page
    cp "$SPIKE"/Web/wwwroot/app.js built/ahead/wwwroot/
    sample=docs/research/ipad-compile-spike/Sample
    bash "$SPIKE/Web/safari.sh" built/ahead/wwwroot 8104 "?page=_page&api=http://localhost:8104/github&repo=$GITHUB_REPOSITORY&branch=research/ipad-compile-loop&folders=$sample/&project=$sample/Sample.App/Sample.App.csproj" safari-follow "^REPORT" 240 ;;
esac
result=$?
kill $teller
exit $result
