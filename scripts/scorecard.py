#!/usr/bin/env python3
"""scorecard.py RUN_DIR [RUN_DIR ...]: a scorecard per longrun folder (timeline.txt, digest-*.json, narrator-turns.jsonl,
and battery.jsonl when a player direction battery ran). One folder prints JSON; several print a side by side table.
Metric definitions: docs in the narrator plan, Milestone 0."""
import json, glob, os, re, sys, collections

DAY = 60000
QUIET = {'review', 'do_nothing', 'set_time', 'check_back', 'note'}
READS = {'inspect', 'find', 'survey', 'trade_offer', 'look', 'lookup'}
PLACERS = {'build', 'place', 'zone', 'defend'}
BOARD = {'add_order', 'set_order', 'drop_order', 'set_charter', 'add_goal', 'set_goal', 'set_plan', 'add_lesson', 'note'}
ARG = re.compile(r'nothing called|no pawn, room or #id matches|no colonist named|no wild \w+ in sight|must be one of|'
                 r'unknown argument|missing argument|unknown tool|not available now|no such|give count or until|no threat numbered')
NOOP = re.compile(r'already|nothing changed')


def J(s):
    try:
        return json.loads(s)
    except Exception:
        return None


def key(e):
    args = e[1] if isinstance(e[1], dict) else {}
    return e[0] + json.dumps({k: v for k, v in args.items() if k != 'why'}, sort_keys=True)


def kind(r):
    r = str(r)
    return 'refused' if r.startswith('{"refused"') else 'error' if r.startswith(('{"error"', 'error')) else 'ok'


def tsf(v):
    """A turn's ts as epoch seconds: a number, or an ISO time (the turn log writes 7 fraction digits)."""
    if isinstance(v, (int, float)): return float(v)
    import datetime
    m = re.match(r"(.*T\d\d:\d\d:\d\d)(\.\d+)?(.*)", str(v or ""))
    if not m: return 0.0
    frac = (m.group(2) or "")[:7]
    try: return datetime.datetime.fromisoformat(m.group(1) + frac[:7] + (m.group(3) or "")).timestamp()
    except ValueError:
        try: return datetime.datetime.fromisoformat(m.group(1) + (m.group(3) or "")).timestamp()
        except ValueError: return 0.0


def battery(D, turns):
    """Generic per line scores for a direction battery: answered, recorded, acted (same turn or next 2), and reply time."""
    p = os.path.join(D, 'battery.jsonl')
    if not os.path.exists(p):
        return None
    rows = [x for x in (J(l) for l in open(p)) if x]
    out = []
    for b in rows:
        after = [t for t in turns if ((t.get('game', 0) >= b['sent_tick']) if 'sent_tick' in b else (tsf(t.get('ts')) >= b.get('sent_ts', 0)))]
        chat_i = next((i for i, t in enumerate(after) if t.get('reason') == 'chat'), None)
        if chat_i is None:
            out.append({'id': b['id'], 'answered': 0, 'recorded': 0, 'acted': 0, 'reply_s': None})
            continue
        window = after[chat_i:chat_i + 3]
        t0 = after[chat_i]
        acted = any(kind(e[2]) == 'ok' and e[0] not in QUIET | READS | BOARD for t in window for e in t.get('executed', []))
        recorded = any(str(ed).split(':')[0].strip() in BOARD or any(w in str(ed) for w in ('order', 'charter'))
                       for t in window for ed in t.get('board_edits', []))
        out.append({'id': b['id'], 'answered': int(bool(t0.get('line'))), 'recorded': int(recorded), 'acted': int(acted),
                    'reply_s': round(tsf(t0.get('ts')) - b.get('sent_ts', 0), 1) if tsf(t0.get('ts')) else None})
    tot = {k: sum(o[k] for o in out) for k in ('answered', 'recorded', 'acted')}
    return {'lines': len(out), **tot, 'per_line': out}


def score(D):
    tl = [x for x in (J(l.split(' ', 1)[1]) for l in open(os.path.join(D, 'timeline.txt')) if '{' in l) if x]
    alive = [x for x in tl if x.get('colonists', 0) > 0]
    end = alive[-1]['tick'] if alive else 0
    digs = [d for d in (J(open(f).read()) for f in sorted(glob.glob(os.path.join(D, 'digest-*.json')), key=os.path.getmtime))
            if d and 'pawns' in d and d.get('tick', 0) <= end + DAY // 24]
    turns = [t for t in (J(l) for l in open(os.path.join(D, 'narrator-turns.jsonl'))) if t and t.get('game', 0) <= end + DAY // 24]
    days = max(1e-9, end / DAY)
    calls = arg = noop = refused = rep_ref = rep_place = same = changed = 0
    seen_ref, seen_place, prev = {}, {}, {}
    for i, t in enumerate(turns):
        real = [e for e in t.get('executed', []) if e[0] not in QUIET]
        sig = sorted(key(e) + '|' + kind(e[2]) for e in real)
        if real and prev.get(t.get('reason')) == sig:
            same += 1
        if real:
            prev[t.get('reason')] = sig
        if any(kind(e[2]) == 'ok' and e[0] not in READS for e in real):
            changed += 1
        for e in real:
            calls += 1
            k = key(e); r = str(e[2]); kd = kind(r)
            if kd != 'ok' and ARG.search(r):
                arg += 1
            elif kd == 'refused':
                refused += 1
                if NOOP.search(r):
                    noop += 1
                if seen_ref.setdefault(k, i) != i:
                    rep_ref += 1
            elif kd == 'ok' and e[0] in PLACERS:
                if seen_place.setdefault(k, i) != i:
                    rep_place += 1
        arg += sum(1 for rj in t.get('rejected', []) if ARG.search(str(rj)))
    first_sp = next((round(d['tick'] / DAY, 1) for d in digs
                     if any(z.get('kind') == 'stockpile' for z in ((d.get('build') or {}).get('zones') or []))), None)
    last = digs[-1] if digs else {}
    food = last.get('food') or {}
    build = last.get('build') or {}
    n = max(1, len(turns))
    fd = sorted(d.get('food_days', 0) or 0 for d in digs)
    return {
        'days_survived': round(days, 1), 'wiped': bool(tl) and tl[-1].get('colonists', 0) == 0,
        'colonists_start': tl[0].get('colonists') if tl else None, 'colonists_end': tl[-1].get('colonists') if tl else None,
        'colonist_days': round(sum(x['colonists'] for x in alive) * days / max(1, len(alive)), 1),
        'stored_food_days_median': fd[len(fd) // 2] if fd else None,
        'loose_meals_end': food.get('meals_loose'), 'loose_raw_end': food.get('raw_loose'),
        'rooms_end': len(build.get('rooms') or []), 'missing_end': build.get('missing'),
        'day_first_stockpile': first_sp, 'beds_end': len(last.get('beds') or []),
        'turns': len(turns), 'turns_by_reason': dict(collections.Counter(t.get('reason') for t in turns)),
        'calls': calls, 'repeat_placements': rep_place, 'refusals': refused,
        'identical_refusals_per_day': round(rep_ref / days, 2),
        'noop_refusals_per_100': round(100 * noop / max(1, calls), 1),
        'arg_errors_per_100': round(100 * arg / max(1, calls), 1),
        'same_as_last_turn_share': round(same / n, 2), 'turns_that_changed_something': round(changed / n, 2),
        'chat_lines': sum(1 for t in turns if t.get('line')), 'board_edits': sum(len(t.get('board_edits', []) or []) for t in turns),
        'mean_turn_s': round(sum(t.get('elapsed_s', 0) or 0 for t in turns) / n, 1),
        'mean_prompt_chars': round(sum(t.get('user_chars', 0) or 0 for t in turns) / n),
        'mean_history_turns': round(sum(t.get('history_turns', 0) or 0 for t in turns) / n, 1),
        'battery': battery(D, turns),
    }


if __name__ == '__main__':
    runs = sys.argv[1:]
    if not runs:
        sys.exit(__doc__)
    cards = [score(d) for d in runs]
    if len(cards) == 1:
        print(json.dumps(cards[0], indent=1))
    else:
        names = [os.path.basename(os.path.normpath(d)) for d in runs]
        keys = [k for k in cards[0] if not isinstance(cards[0][k], (dict, list)) or k == 'missing_end']
        w = max(len(k) for k in keys)
        print(' ' * w + '  ' + '  '.join(n[:14].rjust(14) for n in names))
        for k in keys:
            print(k.ljust(w) + '  ' + '  '.join(str(c.get(k))[:14].rjust(14) for c in cards))
        for c, n in zip(cards, names):
            if c.get('battery'):
                b = c['battery']
                print(f"battery {n}: {b['lines']} lines, answered {b['answered']}, recorded {b['recorded']}, acted {b['acted']}")
