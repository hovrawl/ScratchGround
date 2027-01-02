#!/usr/bin/env bash
# Packs the part of an installed .NET SDK that a build opens: pack-sdk.sh <dotnet folder> <zip>. The list is what one
# build on Linux opened, by strace, for the SDK version in ipad-compile.yml, and what iOS asked for
# besides. Without the .deps.json files: MSBuild reads them with a part of .NET that iOS doesn't have.
set -eu
list="$(cd "$(dirname "$0")" && pwd)/sdk-files.txt"
out="$(mktemp -d)"
(cd "$1" && tar chf - -T "$list") | tar xf - -C "$out"
dotnet run "$(dirname "$list")/il-only.cs" "$out"
(cd "$out" && zip -qr - .) > "$2"
du -sm "$out" "$2"
