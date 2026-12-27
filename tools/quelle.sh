#!/usr/bin/env bash
# Holt fremden Quellcode: erst vom Original, sonst aus unserer eigenen Sicherung (Release „quellen“ in diesem Repo).
#   quelle.sh <name> <git-url> <ref> <zielordner>
# QUELLEN_ZUERST=sicherung dreht die Reihenfolge um – so wird die Sicherung auf den Arbeitszweigen mitgeprüft.
# Alle Wege prüfen auf Arbeitszweigen, ob unsere Sicherung wirklich reicht.
set -uo pipefail
name=$1 url=$2 ref=$3 ziel=$4
original() {
  rm -rf "$ziel"
  git clone -q --branch "$ref" --recurse-submodules --shallow-submodules "$url" "$ziel" && echo "ok $name $ref (Original)"
}
# (tar bekommt das Archiv über die Standardeingabe und nie einen Pfad: „D:\…“ hielte es für einen Rechnernamen.)
sicherung() {
  rm -rf "$ziel"; mkdir -p "$ziel"
  local f="${RUNNER_TEMP:-/tmp}/$name-$ref.tar.gz"
  curl -sSfL -o "$f" "https://github.com/$GITHUB_REPOSITORY/releases/download/quellen/$name-$ref.tar.gz" &&
    (cd "$ziel" && tar -xzf -) < "$f" && git -C "$ziel" init -q && echo "ok $name $ref (eigene Sicherung)"
}
if [ "${QUELLEN_ZUERST:-}" = sicherung ]; then
  # Auf Arbeitszweigen nicht still ausweichen: Sonst fällt eine unbrauchbare Sicherung erst auf, wenn das Original weg ist.
  sicherung || { echo "::error::Sicherung von $name $ref ist nicht benutzbar"; [ "${GITHUB_REF_NAME:-}" = main ] && original; }
else original || sicherung; fi
