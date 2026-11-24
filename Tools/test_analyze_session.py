"""Regression checks for legacy and schema-2 session reports."""
import contextlib
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
import analyze_session as analyzer


class SessionReportTests(unittest.TestCase):
    def report(self, events, trailing="", svg=False):
        with tempfile.TemporaryDirectory() as directory:
            source = Path(directory) / "session.jsonl"
            source.write_text("".join(json.dumps(e) + "\n" for e in events) + trailing, encoding="utf-8")
            output = io.StringIO()
            args = ["analyze_session.py", str(source)]
            if svg:
                args += ["--svg", str(Path(directory) / "map.svg")]
            with patch.object(sys, "argv", args), contextlib.redirect_stdout(output):
                analyzer.main()
            if svg:
                self.assertTrue((Path(directory) / "map.svg").exists())
            return output.getvalue()

    def test_loaded_save_rates_use_session_duration(self):
        out = self.report([{"e": "start", "gameTime": 600},
                           {"e": "pickup", "t": 660, "d": 100, "kind": "bio", "src": "kill", "amount": 60}])
        self.assertIn("length 1.0 min", out)
        self.assertIn("60.0/min", out)

    def test_partial_and_non_event_lines(self):
        out = self.report([{"e": "start", "gameTime": 0}, {"e": "end", "t": 5}, [], {"unrelated": True}], '{"e":')
        self.assertIn("ignored 3", out)
        self.assertIn("No valid events", self.report([], '{"e":'))

    def test_schema_two_links_cards_combat_and_debug(self):
        out = self.report([
            {"e": "start", "schema": 2, "balance": "test-revision", "gameTime": 600, "test": False},
            {"e": "test", "t": 601, "active": True},
            {"e": "test", "t": 602, "active": False},
            {"e": "card_offer", "offer": 1, "data": {"cards": [{"type": "Luck", "tier": "Rare", "value": 0.1}, {"type": "Damage", "tier": "Common"}]}},
            {"e": "card_choice", "offer": 1, "index": 0, "auto": True},
            {"e": "card_gain", "type": "Luck"},
            {"e": "skill_cast", "skill": "Thunder"},
            {"e": "combat", "kind": "skill", "source": "Thunder", "owner": 1, "role": "Soldier", "tier": 6, "hp": 40, "overkill": 180, "hits": 1, "kills": 1},
            {"e": "buy", "what": "TryBuySkill", "item": "Thunder", "price": 400},
            {"e": "xp_gain", "raw": 10, "granted": 15},
            {"e": "end", "t": 660}])
        for text in ("TEST/DEBUG", "test-revision", "1 offers, 1 choices (1 automatic)", "'Luck': 1", "Thunder: casts 1", "overkill 180.0", "TryBuySkill Thunder: 400", "XP actually granted 15"):
            self.assertIn(text, out)
        self.assertNotIn("no end marker", out)

    def test_legacy_snapshots_and_map(self):
        snap = dict(e="snap", t=0, x=0, z=0, d=0, spd=1, hp=100, level=2, cargo=0, fuel=100,
                    dps=10, press=1, stress=1, att=0, budget=10, hills=1, ants=0, kills=0, bioTot=0, xpTot=0)
        out = self.report([snap, dict(snap, t=60, x=10)], svg=True)
        self.assertIn("legacy/unknown", out)
        self.assertIn("length 1.0 min", out)
        self.assertIn("map written", out)

    def test_incomplete_schema_two_warns(self):
        self.assertIn("no end marker", self.report([{"e": "start", "schema": 2, "gameTime": 900}]))

    def test_evolution_notifications_and_blocked_raid_context(self):
        out = self.report([
            {"e": "start", "gameTime": 600, "buildGuid": "test-build", "unity": "test-editor"},
            {"e": "conditions", "t": 600, "extermination": True, "questActive": True, "killQuestOpen": True, "questAllDone": False},
            {"e": "evolution", "t": 660, "tier": 1, "name": "green", "message": "evolved green", "rawKills": 800, "effectiveKills": 900, "hillKills": 2},
            {"e": "raid_skip", "t": 665, "why": "budget=3 range=2", "requiredMin": 40, "requiredMax": 60, "roomMin": 30, "roomMax": 35},
            {"e": "raid_skip", "t": 670, "why": "budget=2"},
            {"e": "end", "t": 675}])
        for text in ("test-build", "extermination True", "tier 1 green", "800/900", "evolved green", "budget 5", "required 40..60 ants", "room 30.0..35.0"):
            self.assertIn(text, out)


if __name__ == "__main__":
    unittest.main()
