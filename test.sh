#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$PWD/.tools/bundle"
case ${1:-all} in
  all)
    for suite in basic complex word styles objects numbering research; do
      printf '\n== %s ==\n' "$suite"
      "tests/$suite.sh"
    done
    ;;
  basic|complex|word|styles|objects|numbering|research)
    suite=$1
    shift
    exec "tests/$suite.sh" "$@"
    ;;
  history)
    shift
    exec tests/history/run.sh "$@"
    ;;
  *)
    echo '用法 ./test.sh [all|basic|complex|word|styles|objects|numbering|research|history]' >&2
    exit 2
    ;;
esac
