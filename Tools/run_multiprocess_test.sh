#!/bin/bash
# Multi-process smoke test: 1 host + 3 clients (macOS development build), all in bot mode.
# Host prefers the guard role, clients prefer inmate; role mode "preference" makes that deterministic.
# Usage: Tools/run_multiprocess_test.sh <outdir> <port> <rounds> <roundSeconds> <quitAfterSeconds>
# Reports: <outdir>/{host,Ana,Ben,Cem}.json, logs next to them. Override the binary with PP_BIN.
# Extra arguments per process: EXTRA_HOST, EXTRA_ANA, EXTRA_BEN, EXTRA_CEM (e.g. EXTRA_ANA="-ppBotPlan trespass").
# CLIENTS="Ana Ben Cem Dan Eva Fin Gus" runs more clients (8-process test); EXTRA_ALL is added to every client.
S="$1"; PORT="$2"; ROUNDS="$3"; SECS="$4"; QUIT="$5"
mkdir -p "$S"
BIN="${PP_BIN:-$(cd "$(dirname "$0")/.." && pwd)/Builds/macOS/ProjectPrison.app/Contents/MacOS/Project Prison}"
COMMON=(-screen-fullscreen 0 -screen-width 480 -screen-height 270 -ppAutoReady -ppBot -ppPort "$PORT")
NAMES=(${CLIENTS:-Ana Ben Cem})
"$BIN" "${COMMON[@]}" -ppHost -ppName Host -ppPreference guard -ppMode preference -ppRoundSeconds "$SECS" -ppHostCycle "$(( ${#NAMES[@]} + 1 ))" "$ROUNDS" $EXTRA_HOST \
  -ppReport "$S/host.json" -ppQuitAfter "$((QUIT+5))" -logFile "$S/host.log" >/dev/null 2>&1 &
sleep 6
for n in "${NAMES[@]}"; do
  extra_var="EXTRA_$(echo "$n" | tr '[:lower:]' '[:upper:]')"
  "$BIN" "${COMMON[@]}" -ppJoin 127.0.0.1 -ppName "$n" -ppPreference inmate $EXTRA_ALL ${!extra_var} -ppReport "$S/$n.json" -ppQuitAfter "$QUIT" -logFile "$S/$n.log" >/dev/null 2>&1 &
  sleep 2
done
