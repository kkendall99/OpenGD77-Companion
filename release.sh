#!/bin/bash
# OpenGD77 Companion. Copyright (C) 2026 KD7YCX. Under the OpenGD77 licence:
# see license.txt. No commercial use.
#
# Stages a release in release/OpenGD77-Companion-v<version>/:
#
#     OpenGD77-Companion-v<version>.zip   holding OpenGD77-Companion.exe, and nothing else
#     SHA256SUMS                          of the zip
#     license.txt                         the licence, which has to travel with the program
#
# The version is Program.Version in app/Program.cs. It refuses to run with
# changes not committed, runs the tests, builds the program from clean, and
# never overwrites a release already staged. Publishing it is done by hand
# (docs/development.md, section 9).
#
#     ./release.sh
set -e
here="$(cd "$(dirname "$0")" && pwd)"
cd "$here"

version=$(sed -n 's/.*public const string Version = "\([0-9.]*\)";.*/\1/p' app/Program.cs)
[ -n "$version" ] || { echo "No version found in app/Program.cs"; exit 1; }
name="OpenGD77-Companion-v$version"
out="$here/release/$name"

if [ -n "$(git status --porcelain)" ]; then
    echo "There are changes not committed. Commit them first: a release is built from a commit."
    git status --short
    exit 1
fi
[ ! -e "$out" ] || { echo "$out is already staged. Remove it to stage it again."; exit 1; }
command -v zip >/dev/null || { echo "zip is needed."; exit 1; }

echo "== Tests"
(cd test && dotnet run -c Release) | tee /tmp/opengd77-companion-release-tests.txt | tail -3
grep -q "^ALL PASSED (0 failures)" /tmp/opengd77-companion-release-tests.txt || { echo "The tests did not pass."; exit 1; }

echo "== Build"
rm -rf app/bin app/obj
(cd app && dotnet build -c Release -nologo -v q)
exe="app/bin/Release/net48/OpenGD77-Companion.exe"
[ -f "$exe" ] || { echo "$exe was not built."; exit 1; }

echo "== Stage"
mkdir -p "$out"
zip -X -j -q "$out/$name.zip" "$exe"
cp license.txt "$out/"
(cd "$out" && sha256sum "$name.zip" > SHA256SUMS)
echo "Commit: $(git rev-parse --short HEAD)"
ls -l "$out"
cat "$out/SHA256SUMS"
