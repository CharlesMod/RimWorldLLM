#!/usr/bin/env bash
# RimWorld under a headless gamescope (GPU-backed), straight into a quick-test colony. start | stop | status
R=~/.local/share/rimworld-hermes-engine/agentic/rw; G=~/.local/share/Steam/steamapps/common/RimWorld; mkdir -p $R
case "${1:-start}" in
start)
  [ -f $R/pid ] && kill -0 $(cat $R/pid) 2>/dev/null && { echo "already running $(cat $R/pid)"; exit 0; }
  ARG=-quicktest; [ -n "$2" ] && ARG=""   # with NAME: the main menu, then the save made with rwl.py control --save NAME
  export XDG_RUNTIME_DIR=/run/user/$(id -u); cd $G
  nohup nice -n 5 gamescope --backend headless -W 1280 -H 720 -r 30 -- $G/RimWorld $ARG -logfile $R/Player.log > $R/gamescope.log 2>&1 &
  echo $! > $R/pid; echo "started $(cat $R/pid)"
  if [ -n "$2" ]; then
    for i in $(seq 1 60); do sleep 5; python3 $(dirname "$0")/rwl.py load "$2" 2>/dev/null | grep -q loading && { echo "loading $2"; break; }; done
  fi;;
stop) [ -f $R/pid ] && kill $(cat $R/pid) 2>/dev/null; sleep 2; [ -f $R/pid ] && kill -9 $(cat $R/pid) 2>/dev/null; rm -f $R/pid; echo stopped;;
status) [ -f $R/pid ] && kill -0 $(cat $R/pid) 2>/dev/null && echo "running $(cat $R/pid)" || echo "not running"; tail -5 $R/Player.log 2>/dev/null;;
esac
