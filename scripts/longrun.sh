#!/usr/bin/env bash
# longrun.sh LABEL MAXDAYS MAXMIN [stress] [BATTERY.json]: a headless colony, the narrator on at speed 3, a snapshot a minute,
# then stop. With stress: narrator only, dev mode, top speed, and the narrator owns the speed (the loop never sets it).
# SAVE=name loads that save (made with rwl.py control --save name) instead of a fresh quick test colony, so runs compare.
# With a battery file, scripts/direction.py sends the player lines during the run. The run stops early when no colonist is left.
W=~/RimWorldLLM/.claude/worktrees/narrator-agentic; A=~/.local/share/rimworld-hermes-engine/agentic; O=$A/long/$1; mkdir -p $O
RWL="python3 $W/scripts/rwl.py"; DATA=~/.local/share/rimworldllm-agent
: > $DATA/narrator-turns.jsonl
mkdir -p $O/prior; for f in chronicle.json chronicle.jsonl chronicle.md calls.jsonl; do [ -f $DATA/$f ] && mv $DATA/$f $O/prior/; done
$W/scripts/rw-headless.sh stop >/dev/null 2>&1
$W/scripts/rw-headless.sh start "$SAVE"
for i in $(seq 1 60); do sleep 5; timeout 10 $RWL get /vivarium >/dev/null 2>&1 && break; done
sleep 20
if [ "$4" = stress ]; then $RWL control --play on --stress on > $O/control.txt 2>&1; KEEP=""; else $RWL control --play on --speed 3 > $O/control.txt 2>&1; KEEP="--speed 3"; fi
BPID=""; [ -n "$5" ] && { python3 $W/scripts/direction.py "$5" $O > $O/direction.log 2>&1 & BPID=$!; }
end=$(( $(date +%s) + $3 * 60 ))
while [ $(date +%s) -lt $end ]; do
  sleep 60
  timeout 15 $RWL control $KEEP > $O/last.txt 2>&1 || { echo "bridge down $(date -Is)" >> $O/events.txt; continue; }
  read day col < <(python3 -c "import json;d=json.load(open('$O/last.txt'));print(d.get('day',0),d.get('colonists',0))" 2>/dev/null)
  timeout 20 $RWL digest > $O/digest-$(date +%H%M).json 2>/dev/null
  timeout 20 $RWL get /goals > $O/goals-$(date +%H%M).json 2>/dev/null
  echo "$(date -Is) $(cat $O/last.txt)" >> $O/timeline.txt
  [ -n "$col" ] && [ "$col" = 0 ] && { echo "wiped $(date -Is)" >> $O/events.txt; break; }
  [ -n "$day" ] && [ "$day" -ge "$2" ] && break
done
[ -n "$BPID" ] && kill $BPID 2>/dev/null
timeout 20 $RWL goals > $O/goals.txt 2>&1
timeout 20 $RWL chat --last 400 > $O/chat.txt 2>&1
timeout 30 $RWL turns --last 200 > $O/turns.txt 2>&1
cp $DATA/narrator-turns.jsonl $O/ 2>/dev/null
cp "$HOME/.config/unity3d/Ludeon Studios/RimWorld by Ludeon Studios/Logs/Player.log" $O/ 2>/dev/null
$W/scripts/rw-headless.sh stop
python3 $W/scripts/scorecard.py $O > $O/scorecard.json 2>&1
echo "done $(date -Is)" >> $O/timeline.txt
