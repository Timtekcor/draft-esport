"""Generates unity/ClutchDeck/Assets/ClutchDeck/Sim/GameData.cs from packages/data (run after editing cards or rules)."""
import json, pathlib
root = pathlib.Path(__file__).resolve().parent.parent
d = json.loads((root / "packages/data/src/cards.json").read_text())
r = json.loads((root / "packages/data/src/rules.json").read_text())
s = lambda x: '"' + x.replace('"', '\\"') + '"'
L = ["// Generated from packages/data/src/cards.json and rules.json by tools/gen-cs-data.py. Do not edit by hand.", "namespace ClutchDeck.Sim", "{", "    public static class GameData", "    {", "        public static readonly PlayerCard[] Players = {"]
for p in d["players"]:
    L.append(f'            new PlayerCard({s(p["id"])}, {s(p["pseudo"])}, Role.{p["role"]}, Role.{p["role2"]}, {s(p["team"])}, {s(p["region"])}, {s(p["nation"])}, {s(p["rarity"])}, {p["ovr"]}, {p["AIM"]}, {p["REFLEX"]}, {p["UTILITY"]}, {p["GAMESENSE"]}, {p["CLUTCH"]}, {p["LEADERSHIP"]}),')
L.append("        };")
L.append("        public static readonly StaffCard[] Staff = {")
for x in d["staff"]:
    L.append(f'            new StaffCard({s(x["id"])}, {s(x["nom"])}, StaffType.{x["type"]}, {s(x["style"])}, {x["bonus"]}, {s(x["rarity"])}),')
L.append("        };")
ce = r["chemEffect"]
L.append(f'        public static readonly double[] ChemEffect = {{ {ce["0"]}, {ce["1"]}, {ce["2"]}, {ce["3"]} }};')
L.append(f'        public const double LeadK = {r["sim"]["lead_k"]}, UtilK = {r["sim"]["util_k"]};')
L += ["    }", "}", ""]
(root / "unity/ClutchDeck/Assets/ClutchDeck/Sim/GameData.cs").write_text("\n".join(L))
