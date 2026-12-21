#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$(printf '%s' "$PATH" | tr ':' '\n' | grep -v '^/mnt/' | paste -sd:)"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export DOTNET_CLI_HOME="$PWD/.tools/home" NUGET_PACKAGES="$PWD/.tools/packages"
export XDG_RUNTIME_DIR="$PWD/.tools/run" XDG_DATA_HOME="$PWD/.tools/data"
mkdir -p -m 700 "$XDG_RUNTIME_DIR"
if [[ -x .tools/sdk/dotnet ]]; then export PATH="$PWD/.tools/sdk:$PATH"; fi
# Release builds take the tag from GitHub. For local builds prefer a tag on
# this exact commit, then the most recent reachable release tag.
tag=${RELEASE_TAG:-}
if [[ -z $tag && ${GITHUB_REF_TYPE:-} == tag ]]; then tag=$GITHUB_REF_NAME; fi
if [[ -z $tag ]]; then
  tag=$(git describe --tags --abbrev=0 --match 'v[0-9]*.[0-9]*.[0-9]*' 2>/dev/null || true)
  tag=${tag:-v0.0.0-dev}
fi
if [[ ! $tag =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$ ]]; then
  printf '无效的发行标签 %s，示例 v1.0.0 或 v1.0.0-beta.1\n' "$tag" >&2
  exit 2
fi
echo "Building docx-diff $tag"
for rid in linux-x64 win-x64; do
  dotnet publish src -c Release -r "$rid" --self-contained -o "dist/$rid" -p:DebugType=None "-p:DocxDiffVersion=${tag#v}"
  cp -r licenses "dist/$rid/"
  cp docs/AGENT.md "dist/$rid/"
done
for rid in linux-x64 win-x64; do
  cp ".tools/packages/microsoft.netcore.app.runtime.$rid/"*/THIRD-PARTY-NOTICES.TXT "dist/$rid/licenses/"
done
actual=$(dist/linux-x64/docx-diff --version)
if [[ $actual != "docx-diff $tag · JSON "* ]]; then
  echo "发行版本不匹配 $actual" >&2
  exit 1
fi
cp docs/使用说明.txt dist/win-x64/
(cd dist/win-x64 && zip -qr ../docx-diff-win-x64.zip docx-diff.exe 使用说明.txt AGENT.md licenses)
tar czf dist/docx-diff-linux-x64.tar.gz -C dist/linux-x64 docx-diff AGENT.md licenses
