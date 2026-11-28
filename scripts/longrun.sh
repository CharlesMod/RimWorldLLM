#!/usr/bin/env bash
# longrun.sh LABEL MAXDAYS MAXMIN [stress]: a fresh headless colony, the narrator on at speed 3, a snapshot a minute, then stop.
# With stress: narrator only, dev mode, top speed, and the narrator owns the speed (the loop never sets it).
W=~/RimWorldLLM/.claude/worktrees/narrator-agentic; A=~/.local/share/rimworld-hermes-engine/agentic; O=$A/long/$1; mkdir -p $O
RWL="python3 $W/scripts/rwl.py"; DATA=~/.local/share/rimworldllm-agent
: > $DATA/narrator-turns.jsonl
$W/scripts/rw-headless.sh stop >/dev/null 2>&1
$W/scripts/rw-headless.sh start
for i in $(seq 1 60); do sleep 5; timeout 10 $RWL get /vivarium >/dev/null 2>&1 && break; done
sleep 20
if [ "$4" = stress ]; then $RWL control --play on --stress on > $O/control.txt 2>&1; KEEP=""; else $RWL control --play on --speed 3 > $O/control.txt 2>&1; KEEP="--speed 3"; fi
end=$(( $(date +%s) + $3 * 60 ))
while [ $(date +%s) -lt $end ]; do
  sleep 60
  timeout 15 $RWL control $KEEP > $O/last.txt 2>&1 || { echo "bridge down $(date -Is)" >> $O/events.txt; continue; }
  day=$(python3 -c "import json;print(json.load(open('$O/last.txt'))['day'])" 2>/dev/null)
  timeout 20 $RWL digest > $O/digest-$(date +%H%M).json 2>/dev/null
  echo "$(date -Is) $(cat $O/last.txt)" >> $O/timeline.txt
  [ -n "$day" ] && [ "$day" -ge "$2" ] && break
done
timeout 20 $RWL goals > $O/goals.txt 2>&1
timeout 20 $RWL chat --last 400 > $O/chat.txt 2>&1
timeout 30 $RWL turns --last 200 > $O/turns.txt 2>&1
cp $DATA/narrator-turns.jsonl $O/ 2>/dev/null
cp "$HOME/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log" $O/ 2>/dev/null
$W/scripts/rw-headless.sh stop
echo "done $(date -Is)" >> $O/timeline.txt
