"""python -m unittest discover -s tools  (from the mod's folder)"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import pack_presets  # noqa: E402

ARB = """# shipped
Id: arb
Title: All Red Berries
Routes:
- Choice: 3000m
  Options:
    In three pieces: [Downdraft]
  Default: In three pieces
Checkpoints:
# ── Summit
- Name: 500m
  Chapter: 7A
  Start: 500 M
  StartRoom: 'a-06'
  Timer: next room
- Name: 1000m
  Chapter: 7A
  Start: 1000 M
"""
ANY = """Id: any%
Title: Any%
Checkpoints:
- Name: 500m
  Chapter: 7A
  Start: 500 M
  StartRoom: 'a-06'
  Timer: next room
  Rooms: 9
- Name: 1000m
  Chapter: 7A
  Start: 1000 M
- Name: 2a Start
  Chapter: 2A
  Start: Start
"""
HEADER = 'segment,chapter,played,sheet,category,setup,timer,rooms,start_room,quicksave\n'
EXPORT = HEADER + ("500m,7A,yes,arb,arb,own,next room,10,a-06,7a-500m\n"
                   "1000m,7A,yes,arb,arb,own,current room,9,b-00,7a/1000m-arb\n"
                   "Downdraft,7A,yes,arb,arb,shipped,next room,2,f-11,7a-downdraft\n")


class PackTest(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        root = Path(self.dir.name)
        self.categories, self.packed, self.streaks, self.qs = (root / n for n in ('categories', 'packed', 'streaks', 'Quicksaves'))
        for d in (self.categories, self.streaks / 'export', self.qs / '7a'):
            d.mkdir(parents=True)
        (self.categories / 'arb.yaml').write_text(ARB, encoding='utf-8')
        (self.categories / 'any%.yaml').write_text(ANY, encoding='utf-8')
        (self.streaks / 'export' / 'some plan.csv').write_text(EXPORT, encoding='utf-8')
        (self.qs / '7a-500m.qs').write_text('{"mine": 1}', encoding='utf-8')
        (self.qs / '7a' / '1000m-arb.qs').write_text('{"mine": 2}', encoding='utf-8')

    def tearDown(self):
        self.dir.cleanup()

    def pack(self):
        changes, files = pack_presets.plan(self.streaks, self.qs, self.categories)
        pack_presets.write(changes, files, self.packed)
        return {p.stem: p.read_text(encoding='utf-8') for p in self.categories.glob('*.yaml')}

    def test_a_room_timer_alone_keeps_the_shipped_quicksave(self):
        (self.categories / 'arb.yaml').write_text(ARB.replace("  Timer: next room\n", "  Timer: next room\n  Quicksave: 7a-shipped\n"), encoding='utf-8')
        (self.streaks / 'export' / 'some plan.csv').write_text(HEADER + "500m,7A,yes,arb,arb,own,next room,10,a-06,7a-shipped\n", encoding='utf-8')
        errors = io.StringIO()
        with contextlib.redirect_stderr(errors):
            arb = self.pack()['arb']
        self.assertIn("  Quicksave: 7a-shipped\n", arb)
        self.assertIn("  Rooms: 10\n", arb)
        self.assertEqual('', errors.getvalue())

    def test_own_setups_and_quicksaves_go_into_the_category_with_that_id(self):
        arb = self.pack()['arb']
        self.assertIn("  StartRoom: 'a-06'\n  Timer: next room\n  Rooms: 10\n  Quicksave: 7a-500m\n- Name: 1000m", arb)
        self.assertIn("  Start: 1000 M\n  Timer: current room\n  Rooms: 9\n  StartRoom: 'b-00'\n  Quicksave: 7a-1000m-arb\n", arb)
        self.assertEqual({'7a-500m.qs', '7a-1000m-arb.qs'}, {p.name for p in self.packed.iterdir()})
        self.assertEqual({'mine': 1}, self.quicksave('7a-500m'))

    def quicksave(self, name):
        return json.loads((self.packed / f'{name}.qs').read_text(encoding='utf-8'))

    def test_a_quicksave_goes_in_without_the_players_save_data(self):
        session = ('<Session Level="a-06" Time="123" Deaths="4" Dashes="5" DashesAtLevelStart="6" DeathsInCurrentLevel="7">\r\n'
                   '  <Flags>\r\n    <string>a flag</string>\r\n  </Flags>%s\r\n  <FurthestSeenLevel>a-06</FurthestSeenLevel>\r\n</Session>')
        stats = '\r\n  <OldStats ID="7">\r\n    <Modes>\r\n      <AreaModeStats Deaths="1025" />\r\n    </Modes>\r\n  </OldStats>'
        mine = {'version': 3, 'saveUid': 'f' * 32, 'start': {'respawnX': 12.5}, 'inputs': ['8,S'], 'sessionXml': session % stats, 'modSessions': {'Everest': ''}}
        (self.qs / '7a-500m.qs').write_text(json.dumps(mine), encoding='utf-8')
        self.pack()
        clean = session % ''
        for name, value in (('Time', 123), ('Deaths', 4), ('Dashes', 5), ('DashesAtLevelStart', 6), ('DeathsInCurrentLevel', 7)):
            clean = clean.replace(f' {name}="{value}"', f' {name}="0"')
        self.assertEqual({'version': 3, 'start': {'respawnX': 12.5}, 'inputs': ['8,S'], 'sessionXml': clean}, self.quicksave('7a-500m'))
        self.assertEqual(mine, json.loads((self.qs / '7a-500m.qs').read_text(encoding='utf-8')))

    def test_the_shipped_quicksaves_have_no_save_data(self):
        for path in pack_presets.QUICKSAVES.glob('*.qs'):
            text = path.read_text(encoding='utf-8')
            self.assertEqual(json.loads(pack_presets.without_save_data(text)), json.loads(text), path.name)

    def any_plan(self, *rows):
        (self.streaks / 'export' / 'any%.csv').write_text(HEADER + ''.join(r + '\n' for r in rows), encoding='utf-8')

    def test_categories_naming_the_same_file_share_it_and_keep_their_own_rooms(self):
        self.any_plan('500m,7A,yes,asides,any%,own,next room,9,a-06,7A-500m.qs')
        packed = self.pack()
        self.assertIn('  Rooms: 10\n  Quicksave: 7a-500m\n', packed['arb'])
        self.assertIn('  Rooms: 9\n  Quicksave: 7a-500m\n', packed['any%'])
        self.assertEqual({'7a-500m.qs', '7a-1000m-arb.qs'}, {p.name for p in self.packed.iterdir()})

    def test_different_files_from_the_same_start_stay_apart(self):
        (self.qs / 'shared').mkdir()
        (self.qs / 'shared' / '1000m.qs').write_text('{"mine": 3}', encoding='utf-8')
        self.any_plan('1000m,7A,yes,asides,any%,own,current room,9,b-00,shared/1000m')
        packed = self.pack()
        self.assertIn('Quicksave: 7a-1000m-arb\n', packed['arb'])
        self.assertIn('Quicksave: shared-1000m\n', packed['any%'])
        self.assertEqual({'mine': 3}, self.quicksave('shared-1000m'))

    def test_a_segment_not_set_up_gets_nothing(self):
        self.assertEqual(ANY, self.pack()['any%'])

    def test_two_files_that_would_get_the_same_name_are_refused(self):
        (self.qs / '7a' / '500m.qs').write_text('{"mine": 4}', encoding='utf-8')
        self.any_plan('500m,7A,yes,asides,any%,own,next room,9,a-06,7a/500m')
        with self.assertRaises(pack_presets.PackError):
            self.pack()

    def test_packed_quicksaves_no_category_names_are_listed(self):
        self.pack()
        (self.packed / 'old-name.qs').write_text('{}', encoding='utf-8')
        self.assertEqual(['old-name.qs'], pack_presets.unused(self.categories, self.packed))

    def test_shipped_setups_and_other_categories_ids_give_nothing(self):
        (self.streaks / 'export' / 'some plan.csv').write_text(EXPORT.replace(',arb,own,', ',other,own,'), encoding='utf-8')
        self.assertEqual(({}, {}), pack_presets.plan(self.streaks, self.qs, self.categories))

    def test_nothing_of_the_players_changes(self):
        before = (self.streaks / 'export' / 'some plan.csv').read_text(encoding='utf-8')
        self.pack()
        self.assertEqual(before, (self.streaks / 'export' / 'some plan.csv').read_text(encoding='utf-8'))


if __name__ == '__main__':
    unittest.main()
