#!/usr/bin/env bash
# arm.sh LABEL N [BATTERY.json]: N stress runs LABEL-1..N from the fixed start (SAVE, default "rwl-baseline"), 15 days or
# 30 minutes each, one after another, then their scorecards side by side.
W=~/RimWorldLLM/.claude/worktrees/narrator-agentic; A=~/.local/share/rimworld-hermes-engine/agentic
export SAVE=${SAVE:-rwl-baseline}
dirs=()
for k in $(seq 1 ${2:-2}); do
  $W/scripts/longrun.sh "$1-$k" 15 30 stress "$3"
  dirs+=("$A/long/$1-$k")
done
python3 $W/scripts/scorecard.py "${dirs[@]}"
