#!/usr/bin/env bash
# Holt fremden Quellcode: erst vom Original, sonst aus unserer eigenen Sicherung (Release „quellen“ in diesem Repo).
#   quelle.sh <name> <git-url> <ref> <zielordner>
# QUELLEN_ZUERST=sicherung dreht die Reihenfolge um – so wird die Sicherung auf den Arbeitszweigen mitgeprüft.
set -uo pipefail
name=$1 url=$2 ref=$3 ziel=$4
original() {
  rm -rf "$ziel"
  git clone -q --branch "$ref" --recurse-submodules --shallow-submodules "$url" "$ziel" && echo "ok $name $ref (Original)"
}
sicherung() {
  rm -rf "$ziel"; mkdir -p "$ziel"
  local f="${RUNNER_TEMP:-/tmp}/$name-$ref.tar.gz"
  curl -sSfL -o "$f" "https://github.com/$GITHUB_REPOSITORY/releases/download/quellen/$name-$ref.tar.gz" &&
    tar -xzf "$f" -C "$ziel" && git -C "$ziel" init -q && echo "ok $name $ref (eigene Sicherung)"
}
if [ "${QUELLEN_ZUERST:-}" = sicherung ]; then sicherung || original; else original || sicherung; fi
