#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$(printf '%s' "$PATH" | tr ':' '\n' | grep -v '^/mnt/' | paste -sd:)"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export DOTNET_CLI_HOME="$PWD/.tools/home" NUGET_PACKAGES="$PWD/.tools/packages"
export XDG_RUNTIME_DIR="$PWD/.tools/run" XDG_DATA_HOME="$PWD/.tools/data"
mkdir -p -m 700 "$XDG_RUNTIME_DIR"
if [[ -x .tools/sdk/dotnet ]]; then export PATH="$PWD/.tools/sdk:$PATH"; fi
for rid in linux-x64 win-x64; do
  dotnet publish src -c Release -r "$rid" --self-contained -o "dist/$rid" -p:DebugType=None
  cp -r licenses "dist/$rid/"
done
for rid in linux-x64 win-x64; do
  cp ".tools/packages/microsoft.netcore.app.runtime.$rid/"*/THIRD-PARTY-NOTICES.TXT "dist/$rid/licenses/"
done
cp docs/使用说明.txt dist/win-x64/
(cd dist/win-x64 && zip -qr ../docx-diff-win-x64.zip docx-diff.exe 使用说明.txt licenses)
tar czf dist/docx-diff-linux-x64.tar.gz -C dist/linux-x64 docx-diff licenses
