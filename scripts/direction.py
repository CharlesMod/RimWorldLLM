#!/usr/bin/env python3
"""direction.py BATTERY.json RUN_DIR: the player direction battery. Polls the game day; when a line's day arrives, fills its
placeholders from the digest ({cook} a colonist who can cook, {other} another colonist, {game} an animal species), sends it
as a player chat line, and appends {id, text, sent_ts, sent_tick, seq} to RUN_DIR/battery.jsonl. Stops when every line is
sent or the bridge stays down for 5 minutes."""
import json, os, subprocess, sys, time

HERE = os.path.dirname(os.path.abspath(__file__))
RWL = [sys.executable, os.path.join(HERE, 'rwl.py')]


def rwl(*args, timeout=30):
    try:
        out = subprocess.run(RWL + list(args), capture_output=True, text=True, timeout=timeout)
        return json.loads(out.stdout) if out.stdout.strip().startswith('{') else None
    except Exception:
        return None


def names(digest):
    pawns = [p for p in (digest or {}).get('pawns', []) if p.get('role') == 'colonist']
    cooks = [p['name'] for p in pawns if 'Cooking' in (p.get('work') or {})]
    others = [p['name'] for p in pawns]
    cook = cooks[0] if cooks else (others[0] if others else 'someone')
    other = next((n for n in (cooks[1:] + others) if n != cook), cook)
    game = 'hares'
    for t in (digest or {}).get('facts', []) if isinstance((digest or {}).get('facts'), list) else []:
        s = str(t)
        if s.startswith('game around:'):
            game = s.split(':', 1)[1].split(',')[0].strip() or game
    return {'cook': cook, 'other': other, 'game': game}


def main():
    lines = json.load(open(sys.argv[1]))
    out = os.path.join(sys.argv[2], 'battery.jsonl')
    pending = sorted(lines, key=lambda l: l['day'])
    down_since = None
    while pending:
        time.sleep(20)
        c = rwl('control', timeout=15)
        if not c:
            down_since = down_since or time.time()
            if time.time() - down_since > 300:
                break
            continue
        down_since = None
        if not c.get('colonists'):
            break
        while pending and c.get('day', 0) >= pending[0]['day']:
            l = pending.pop(0)
            text = l['text'].format(**names(rwl('digest', timeout=30)))
            try:
                said = subprocess.run(RWL + ['say', text], capture_output=True, text=True, timeout=20).stdout
                seq = int(said.split('seq')[1].strip(' )\n'))
            except Exception:
                seq = None
            with open(out, 'a') as f:
                f.write(json.dumps({'id': l['id'], 'text': text, 'sent_ts': time.time(), 'sent_tick': c.get('tick'),
                                    'seq': seq}) + '\n')


if __name__ == '__main__':
    main()
