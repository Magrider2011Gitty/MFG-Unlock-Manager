#!/usr/bin/env bash
# Vergleicht unsere Fassungen mit den neuesten der Originale, startet für neue Fassungen die Bau- und Prüfläufe
# und hält das Ergebnis als Issue fest. Je Fassung gibt es genau ein Issue.
set -uo pipefail
REF="${GITHUB_REF_NAME:-main}"
wert() { grep -hE "^$1=" reshade-mfg/VERSIONEN mfg-dxvk/VERSIONEN reserve/VERSIONEN optiscaler-mfg/VERSIONEN 2>/dev/null | head -1 | cut -d= -f2 | tr -d '\r'; }
neueste() { git ls-remote --tags --refs "https://github.com/$1.git" 2>/dev/null | sed 's#.*/##' | grep -E '^v[0-9]+(\.[0-9]+)+$' | sort -V | tail -1; }
neuer() { [ "$1" != "$2" ] && [ "$(printf '%s\n%s\n' "$1" "$2" | sort -V | tail -1)" = "$2" ]; }

# Name | Projekt | Workflow, der es baut
TEILE='RESHADE|crosire/reshade|reshade.yml
FEEDER|jlrouzies-fr/DLSS5-Feeder|reshade.yml
DXVK|doitsujin/dxvk|dxvk.yml
BRIDGE|NIGos/dlss5-bridge|reserve.yml
OPTISCALER|optiscaler/OptiScaler|optiscaler.yml'

melde() {   # titel text
  local nr; nr=$(gh issue list --state all --search "in:title \"$1\"" --json number,title --jq "[.[]|select(.title==\"$1\")][0].number // empty")
  if [ -n "$nr" ]; then echo "Issue #$nr gibt es schon: $1"; gh issue comment "$nr" --body "$2" >/dev/null; else gh issue create --title "$1" --body "$2"; fi
}

# NVIDIAs offizielle DLSS-5-Schnittstelle: Sobald Kopfdatei, Anleitung oder Plug-in öffentlich sind, kann dlss5-eigen fertig werden
nvidia_dlss5() {
  local p t f treffer="" titel="Frühwarnung: NVIDIAs DLSS-5-Schnittstelle ist öffentlich"
  for p in NVIDIA-RTX/Streamline NVIDIA/DLSS; do
    t=$(mktemp -d)
    git clone -q --depth 1 --filter=blob:none --no-checkout "https://github.com/$p.git" "$t" 2>/dev/null || { echo "ERG DLSS5: $p nicht erreichbar"; continue; }
    f=$(git -C "$t" ls-tree -r --name-only HEAD | grep -iE 'dlss_?nr' | head -10); rm -rf "$t"
    [ -n "$f" ] && treffer+="**$p**"$'\n'"$(sed 's/^/- `/;s/$/`/' <<<"$f")"$'\n'
  done
  [ -n "$treffer" ] || { echo "ERG DLSS5: noch nicht öffentlich"; return; }
  echo "ERG DLSS5: öffentlich"; echo "$treffer"
  [ -z "$WUNSCH" ] || return
  [ -z "$(gh issue list --state all --search "in:title \"$titel\"" --json number --jq '.[0].number // empty')" ] && gh issue create --title "$titel" --body "Gefunden:
$treffer
Damit lässt sich die eigene DLSS-5-Stufe fertigstellen (siehe \`dlss5-eigen/README.md\`)."
}
nvidia_dlss5

rc=0
while IFS='|' read -r name projekt wf; do
  [ -f ".github/workflows/$wf" ] || continue
  hat=$(wert "$name"); [ -n "$hat" ] || continue
  neu=$(neueste "$projekt")
  if [ -n "$WUNSCH" ]; then neu=$(tr ' ' '\n' <<<"$WUNSCH" | sed -n "s/^$name=//p"); [ -n "$neu" ] || continue
  elif [ -z "$neu" ]; then
    echo "ERG $name: Projekt nicht erreichbar"
    melde "Frühwarnung: $projekt ist nicht mehr erreichbar" "Beim wöchentlichen Nachsehen hat https://github.com/$projekt nicht geantwortet. Unsere Fassung $hat bauen wir weiter aus der eigenen Quellcode-Sicherung. Kommt das öfter vor, gibt es das Projekt vermutlich nicht mehr."
    continue
  elif ! neuer "$hat" "$neu"; then echo "ERG $name: $hat ist aktuell"; continue
  elif gh issue list --state all --search "in:title \"Frühwarnung: $name $neu\"" --json title --jq '.[].title' | grep -qxF "Frühwarnung: $name $neu"; then echo "ERG $name: $neu schon geprüft"; continue
  fi
  echo "ERG $name: $hat → $neu, prüfe …"
  vor=$(date -u +%FT%TZ)
  gh workflow run "$wf" --ref "$REF" -f fassungen="$name=$neu" || { echo "ERG $name: Lauf ließ sich nicht starten"; rc=1; continue; }
  id=""; for _ in $(seq 20); do sleep 6; id=$(gh run list --workflow "$wf" --event workflow_dispatch --limit 5 --json databaseId,createdAt,displayTitle --jq "[.[]|select(.createdAt>=\"$vor\" and .displayTitle==\"Probe: $name=$neu\")][0].databaseId // empty"); [ -n "$id" ] && break; done
  [ -n "$id" ] || { echo "ERG $name: Lauf nicht gefunden"; rc=1; continue; }
  while [ "$(gh run view "$id" --json status --jq .status)" != completed ]; do sleep 30; done
  erg=$(gh run view "$id" --json conclusion --jq .conclusion); url="https://github.com/$GH_REPO/actions/runs/$id"
  if [ "$erg" = success ]; then
    echo "ERG $name $neu: bestanden"
    text="**$projekt $neu passt.** Unsere Anpassungen ließen sich anwenden, Bau und alle Prüfungen sind durchgelaufen ([Lauf]($url)). Umgestellt ist noch nichts: Unsere Fassung bleibt $hat, bis die neue in einem echten Spiel ausprobiert wurde."
  else
    log=$(gh run view "$id" --log-failed 2>/dev/null | cut -f3- | sed 's/^[0-9T:.-]*Z //' | grep -E 'CMP ✗|error|Fehler|patch failed|does not apply|FAILED' | grep -v 'ErrorAction' | sort -u | head -15)
    echo "ERG $name $neu: NICHT bestanden"; echo "$log"
    text="**$projekt $neu passt noch nicht zu unseren Teilen** ([Lauf]($url)). Für dich ändert sich nichts, das Tool bleibt bei $hat. Diese Stellen sind aufgefallen:

\`\`\`
$log
\`\`\`"
  fi
  if [ -n "$WUNSCH" ]; then echo "$text"; else melde "Frühwarnung: $name $neu" "$text"; fi
done <<<"$TEILE"
exit $rc
