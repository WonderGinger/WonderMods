"""Packs segment setups recorded in game into the shipped streak categories.

    python tools/pack_presets.py STREAKS QUICKSAVES [--write]

STREAKS is a Saves/WonderMods/streaks folder whose plans have setups of their own, QUICKSAVES the
game's Quicksaves folder. It reads the mod's export (STREAKS/export/*.csv): a segment whose
setup is the player's own gives the shipped category with that Id (Source/StreakSessions/Categories)
its Timer, Rooms and StartRoom, and its quicksave, copied without the player's save data to
Source/StreakSessions/Quicksaves.
A quicksave is named after its path (7a/500m.qs becomes 7a-500m.qs), so segments whose plans name
the same file share it. Without --write it only says what it would do. It never changes STREAKS or
QUICKSAVES.
"""
import argparse
import csv
import json
import re
import sys
from pathlib import Path

MOD = Path(__file__).resolve().parent.parent
CATEGORIES = MOD / 'Source' / 'StreakSessions' / 'Categories'
QUICKSAVES = MOD / 'Source' / 'StreakSessions' / 'Quicksaves'


class PackError(Exception):
    pass


def _value(text):
    text = re.sub(r'\s+#.*$', '', text).strip()
    if len(text) >= 2 and text[0] == text[-1] == "'":
        return text[1:-1].replace("''", "'")
    if len(text) >= 2 and text[0] == text[-1] == '"':
        return text[1:-1]
    return text


def setting(text, name):
    """A top-level setting's value, or ''."""
    m = re.search(rf'^{re.escape(name)}:(.*)$', text, re.MULTILINE)
    return _value(m.group(1)) if m else ''


def segments(text):
    """The entries under Checkpoints: a dict per segment of its keys (value, line), with the
    line where it ends."""
    lines = text.split('\n')
    out, current, inside = [], None, False
    for i, line in enumerate(lines):
        if re.match(r'^Checkpoints:', line):
            inside = True
            continue
        if not inside or line.lstrip().startswith('#') or not line.strip():
            continue
        if re.match(r'^[^\s-]', line):   # the next top-level key
            break
        m = re.match(r'^- (\w+):(.*)$', line) or re.match(r'^  (\w+):(.*)$', line)
        if not m:
            continue
        if line.startswith('- '):
            current = {'keys': {}}
            out.append(current)
        current['keys'][m.group(1)] = (_value(m.group(2)), i)
        current['end'] = i + 1
    return out


def field(seg, name):
    return seg['keys'].get(name, ('', 0))[0]


def quote(text):
    return "'" + text.replace("'", "''") + "'"


def slug(text):
    return re.sub(r'[^a-z0-9]+', '-', text.lower()).strip('-')


def packed_name(quicksave):
    """A quicksave's name in the mod: its path without the extension."""
    return slug(quicksave.lower().removesuffix('.qs'))


def recorded(streaks):
    """The player's own setups in the export: {(category, chapter, segment): row}."""
    out = {}
    for path in sorted((streaks / 'export').glob('*.csv')):
        with open(path, encoding='utf-8-sig', newline='') as f:
            for row in csv.DictReader(f):
                if row.get('setup') == 'own' and row.get('timer') and row.get('rooms'):
                    out.setdefault((row['category'], row['chapter'].upper(), row['segment']), row)
    return out


def plan(streaks, quicksaves, categories=CATEGORIES):
    """What to change: {category file: {segment name: {field: value}}} and {packed file: source}."""
    texts = [p.read_text(encoding='utf-8') for p in categories.glob('*.yaml')]
    ids = {setting(t, 'Id') for t in texts}
    shipped = {field(seg, 'Quicksave') for t in texts for seg in segments(t)}
    mine = {k: row for k, row in recorded(streaks).items() if k[0] in ids}
    files = {}
    for (category, _, name), row in mine.items():
        qs = row.get('quicksave', '')
        if not qs:
            continue
        source = quicksaves / (qs if qs.endswith('.qs') else qs + '.qs')
        if not source.is_file() and qs in shipped:   # only its room timer is the player's own
            continue
        if not source.is_file():
            print(f'  {category}: {name}: no quicksave file {source}', file=sys.stderr)
            continue
        packed = packed_name(qs)
        other = files.setdefault(packed + '.qs', source)
        if not other.samefile(source):
            raise PackError(f'{other} and {source} would both be named {packed}.qs: rename one')
        row['packed'] = packed
    changes = {}
    for path in sorted(categories.glob('*.yaml')):
        text = path.read_text(encoding='utf-8')
        category = setting(text, 'Id')
        for seg in segments(text):
            chapter, name = field(seg, 'Chapter').upper(), field(seg, 'Name')
            row = mine.get((category, chapter, name))
            if not row:
                continue
            values = {'Timer': row['timer'], 'Rooms': row['rooms']}
            if row.get('start_room'):
                values['StartRoom'] = quote(row['start_room'])
            if 'packed' in row:
                values['Quicksave'] = row['packed']
            changes.setdefault(path, {})[name] = values
    return changes, files


def without_save_data(text):
    """A quicksave without what's from the player's save: its id, their mods' sessions, the
    chapter's stats (QuickTools uses those of the save it loads into) and the session's deaths,
    dashes and time."""
    data = json.loads(text)
    for key in ('saveUid', 'modSessions'):
        data.pop(key, None)
    xml = data.get('sessionXml')
    if xml:
        xml = re.sub(r'\s*<OldStats\b.*?</OldStats>', '', xml, flags=re.DOTALL)
        data['sessionXml'] = re.sub(
            r'<Session\b[^>]*>',
            lambda m: re.sub(r'\b(Time|Deaths|Dashes|DashesAtLevelStart|DeathsInCurrentLevel)="\d+"', r'\1="0"', m.group()),
            xml, count=1)
    return json.dumps(data, indent=2, ensure_ascii=False)


def write(changes, files, quicksaves_out=QUICKSAVES):
    quicksaves_out.mkdir(exist_ok=True)
    for packed, source in files.items():
        text = without_save_data(source.read_text(encoding='utf-8-sig'))
        (quicksaves_out / packed).write_text(text, encoding='utf-8', newline='\n')
    for path, by_segment in changes.items():
        text = path.read_text(encoding='utf-8')
        lines = text.split('\n')
        for seg in reversed(segments(text)):   # from the end, so added lines don't move the rest
            values = by_segment.get(field(seg, 'Name'))
            end = seg['end']
            for name, value in (values or {}).items():
                line = f'  {name}: {value}'
                if name in seg['keys']:
                    lines[seg['keys'][name][1]] = line
                else:
                    lines.insert(end, line)
                    end += 1
        path.write_text('\n'.join(lines), encoding='utf-8', newline='\n')


def unused(categories=CATEGORIES, quicksaves=QUICKSAVES):
    """Packed quicksaves that no category names, such as one renamed since."""
    named = {field(seg, 'Quicksave').lower() for p in categories.glob('*.yaml') for seg in segments(p.read_text(encoding='utf-8'))}
    return sorted(p.name for p in quicksaves.glob('*.qs') if p.stem.lower() not in named)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split('\n')[0])
    parser.add_argument('streaks', type=Path)
    parser.add_argument('quicksaves', type=Path)
    parser.add_argument('--write', action='store_true', help='change the shipped categories and quicksaves')
    args = parser.parse_args(argv)
    try:
        changes, files = plan(args.streaks, args.quicksaves)
    except PackError as e:
        print(e, file=sys.stderr)
        return 1
    for path, by_segment in changes.items():
        print(f'{path.name}: {len(by_segment)} segments')
        for name, values in by_segment.items():
            print(f'  {name}: ' + ', '.join(f'{k} {v}' for k, v in values.items()))
    print(f'{len(files)} quicksaves')
    if args.write:
        write(changes, files)
        for name in unused():
            print(f'not used by any category: {name}')
    else:
        print('(nothing written: add --write)')
    return 0


if __name__ == '__main__':
    sys.exit(main())
