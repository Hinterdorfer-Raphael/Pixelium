#!/usr/bin/env bash
set -euo pipefail

[[ $# == 1 ]] || { echo "Expected one Pixelium package." >&2; exit 1; }
package=$(realpath "$1")
version=${package##*/Pixelium.}
version=${version%.nupkg}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"

dotnet new console --name Consumer --no-restore
cd Consumer
dotnet add package Pixelium --version "$version" --no-restore
# Use a fresh cache and verify the exact artifact even if this version exists online.
export NUGET_PACKAGES="$work/packages"
dotnet restore --source "$(dirname "$package")" --source https://api.nuget.org/v3/index.json
cmp "$package" "$NUGET_PACKAGES/pixelium/${version,,}/pixelium.${version,,}.nupkg"

cat > Program.cs <<'CS'
using Pixelium;

using var display = new OffscreenDisplay(2, 1);
display.DrawAsRgb(new byte[] { 255, 0, 0, 0, 255, 0 });
display.SaveScreenshot("frame.png");
ReadOnlySpan<byte> png = File.ReadAllBytes("frame.png");
if (!png.StartsWith((ReadOnlySpan<byte>)[137, 80, 78, 71, 13, 10, 26, 10]))
    throw new InvalidDataException("Expected a PNG screenshot.");
CS
dotnet run -c Release --no-restore
