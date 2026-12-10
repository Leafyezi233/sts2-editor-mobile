#!/usr/bin/env bash
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
godot=$(realpath "${GODOT_MONO:?Set GODOT_MONO to the official Godot 4.5.1 .NET binary}")
sdk=$(dirname "$godot")/GodotSharp/Tools/nupkgs
dotnet=$(realpath "$(command -v "${DOTNET:-dotnet}")")
width=${WIDTH:-720}
scale=${SCALE:-1.8}
[[ -f "$sdk/Godot.NET.Sdk.4.5.1.nupkg" ]] || { echo "Expected the packaged offline Godot 4.5.1 SDK"; exit 2; }
work=$(mktemp -d "${TMPDIR:-/tmp}/sts2-ui-smoke.XXXXXXXX")
trap 'status=$?; if [[ ${KEEP_WORK:-0} == 1 ]]; then echo "Test sandbox retained: $work"; else rm -rf -- "$work"; fi; exit "$status"' EXIT
export HOME="$work/home" XDG_DATA_HOME="$work/data" XDG_CONFIG_HOME="$work/config" XDG_CACHE_HOME="$work/cache"
export DOTNET_CLI_HOME="$HOME" NUGET_PACKAGES="$work/nuget" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export DOTNET_ROOT="$(dirname "$dotnet")" PATH="$(dirname "$dotnet"):$PATH"
mkdir -p "$HOME" "$XDG_DATA_HOME" "$XDG_CONFIG_HOME" "$XDG_CACHE_HOME" "$work/src-mobile/STS2EditorMobile" "$work/src-mobile/ContentExport" "$work/tools"
# Fresh isolated homes have no legacy NuGet state; pre-create the migration
# marker so sandboxed SDKs do not try to take a global mutex in /dev/shm.
mkdir -p "$XDG_DATA_HOME/NuGet/Migrations"
touch "$XDG_DATA_HOME/NuGet/Migrations/1"
cp -r "$root/tools/AuthoringUiSmoke" "$work/tools/"
cp -r "$root/tools/Mono.Cecil.0.11.6" "$work/tools/"
src="$root/src-mobile/STS2EditorMobile"
cp "$src"/{Content*Ui.cs,EditorNavigationUi.cs,AdditionalContentUi.cs,ContentUiLayout.cs,ContentDraftStore.cs,ContentAgent.cs,ContentPackage.cs,EventExample.cs} "$work/src-mobile/STS2EditorMobile/"
cp "$root"/src-mobile/ContentExport/{ContentExport.csproj,PackageExporter.cs} "$work/src-mobile/ContentExport/"
python3 - "$work/NuGet.Config" "$sdk" <<'PYTHON'
import sys
import xml.etree.ElementTree as ET
path, sdk = sys.argv[1:]
root = ET.Element("configuration")
sources = ET.SubElement(root, "packageSources")
ET.SubElement(sources, "clear")
ET.SubElement(sources, "add", key="GodotLocal", value=sdk)
ET.ElementTree(root).write(path)
PYTHON
cd "$work/tools/AuthoringUiSmoke"
"$dotnet" build Fixture/Fixture.csproj --nologo --disable-build-servers -m:1
"$dotnet" build --nologo --disable-build-servers -m:1
for phase in seed reopen; do
    log="$work/$phase.log"
    timeout 45 "$godot" --headless --path "$PWD" --resolution "${width}x900" -- --phase="$phase" --width="$width" --scale="$scale" 2>&1 | tee "$log"
    grep -Fq "AUTHORING_UI_SMOKE_PASS $phase width=$width scale=$scale" "$log"
    if grep -Eq '^(ERROR|SCRIPT ERROR):' "$log"; then
        echo "Unexpected engine error in $phase" >&2
        exit 1
    fi
done
