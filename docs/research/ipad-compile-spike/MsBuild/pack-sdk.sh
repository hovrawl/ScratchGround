#!/usr/bin/env bash
# Packs the part of an installed .NET SDK that a build opens: pack-sdk.sh <dotnet folder> <zip>. The list is what one
# build on Linux opened, by strace, for the SDK version in ipad-compile.yml, and what iOS asked for besides.
set -eu
list="$(cd "$(dirname "$0")" && pwd)/sdk-files.txt"
out="$(mktemp -d)"
(cd "$1" && tar cf - -T "$list") | tar xf - -C "$out"
dotnet run "$(dirname "$list")/il-only.cs" "$out"
# The app holds the compiler's tasks already, and on iOS MSBuild won't take them a second time from a file: it looks for
# a helper program to run them in.
for file in "$out"/sdk/*/Roslyn/*.targets "$out"/sdk/*/Sdks/Microsoft.NET.Sdk/targets/*.targets; do
  sed -E '/<UsingTask/s#AssemblyFile="(\$\(_BuildTasksDirectory\)\$\(_BuildTasksAssemblyName\).dll|\$\(RoslynTasksAssembly\))"#AssemblyName="Microsoft.Build.Tasks.CodeAnalysis"#' "$file" > "$file.new" && mv "$file.new" "$file"
done
(cd "$out" && zip -qr - .) > "$2"
du -sm "$out" "$2"
