/** Reference traces of engine v3 (TypeScript); the C# port (unity/sim-tests parity3) must reproduce them exactly. */
import { writeFileSync } from "node:fs";
import { players, ROLES } from "../packages/data/src/index.js";
import { Rng } from "../packages/sim/src/rng.js";
import { playRound3, type Decision3, type Ev3, type Loadout } from "../packages/sim/src/v3/sim.js";
import { Caster } from "../packages/sim/src/v3/caster.js";
import { T_STRATS, CT_SETUPS, DEFAULT_CT_POS } from "../packages/sim/src/v3/strats.js";

const f = (x: number) => (x + 0).toFixed(6);
const tier = (o: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === o)!);
const full = (): Loadout[] => [0, 1, 2, 3, 4].map((i) => ({ weapon: i === 1 ? "awp" : "rifle", armor: true, kit: i >= 3, smoke: 1, flash: 2, molly: 1 }));
const eco = (): Loadout[] => [0, 1, 2, 3, 4].map(() => ({ weapon: "pistol", armor: false, kit: false, smoke: 0, flash: 1, molly: 0 }));
const N = Number(process.argv[2] ?? 3), out = process.argv[3] ?? "unity/sim-tests/parity3.txt";
const lines: string[] = [];
for (const s of T_STRATS) for (const c of CT_SETUPS) for (let k = 0; k < N; k++) {
  const seed = 1000 + k * 17 + s.id.length * 3 + c.id.length;
  const ctSide = k % 2 ? "A" : "B", T = ctSide === "A" ? "B" : "A";
  const interactive = { A: k % 3 === 1, B: k % 3 === 2 };
  const lo = { A: [] as Loadout[], B: [] as Loadout[] }; lo[T] = s.eco ? eco() : full(); lo[ctSide] = full();
  const g = playRound3({
    teams: { A: { name: "A", players: tier(72), baseR: [75, 76, 74, 77, 73], ctPos: [...DEFAULT_CT_POS], mental: 1.5 }, B: { name: "B", players: tier(72).slice().reverse(), baseR: [78, 74, 75, 76, 79], ctPos: ["aLong", "aAnchor", "mid", "bEntrance", "bAnchor"], mental: 0 } },
    ctSide, tStrat: s.id, ctSetup: c.id, loadout: lo, form: { A: 1.2, B: -0.7 }, tilt: { A: 0, B: 0.5 }, boost: { A: k % 2, B: 0 },
    rng: new Rng(seed), interactive, policy: (d: Decision3, r: Rng) => d.options[Math.floor(r.next() * d.options.length)]!,
  });
  const cast = new Caster({ teams: { A: { name: "Alpha", players: tier(72) }, B: { name: "Bravo", players: tier(72).slice().reverse() } }, ctSide, round: k + 1, score: { A: k, B: 1 }, tStrat: s.id, ctSetup: c.id, ecoT: !!s.eco, matchPoint: k === 2 ? "A" : null, seed });
  const cl: string[] = cast.intro().map((l) => `${f(l.t)}/${l.who}/${l.hype}/${l.text}`);
  const ev: string[] = []; let fr = 0, sum = 0;
  let r = g.next();
  while (!r.done) {
    const v = r.value as Ev3 | Decision3;
    if ("options" in v) { const a = v.options[Math.floor(v.t) % v.options.length]!; ev.push(["D", v.kind, v.team, f(v.t), a].join(":")); r = g.next(a); continue; }
    cl.push(...cast.feed(v).map((l) => `${f(l.t)}/${l.who}/${l.hype}/${l.text}`));
    if (v.type === "frame") { fr++; v.p.forEach((x, i) => (sum += x * ((i % 7) + 1))); }
    else if (v.type === "kill") ev.push(["k", f(v.t), v.killer.team + v.killer.idx, v.victim.team + v.victim.idx, v.weapon, f(v.at[0]), f(v.at[1]), String(v.trade), String(v.flashed), v.through].join(":"));
    else if (v.type === "util") ev.push(["u", f(v.t), v.kind, v.team + v.by, f(v.land), f(v.from[0]), f(v.from[1])].join(":"));
    else if (v.type === "plant") ev.push(["p", f(v.t), v.site, String(v.by)].join(":"));
    else if (v.type === "defuse") ev.push(["d", f(v.t), String(v.by), String(v.kit)].join(":"));
    else if (v.type === "call") ev.push(["c", f(v.t), v.team, v.tag, v.text].join(":"));
    else if (v.type === "spot") ev.push(["s", f(v.t), v.team + v.idx, v.area].join(":"));
    else if (v.type === "end") ev.push(["e", f(v.t), v.winner, v.reason].join(":"));
    r = g.next();
  }
  const o = r.value;
  lines.push([s.id, c.id, seed, o.winner, o.reason, String(o.planted), o.site ?? "-", f(o.duration), o.alive.A.join(","), o.alive.B.join(","), "F" + fr, f(sum), "|", ev.join(" "), "#", cl.join(" ~ ")].join(" "));
}
writeFileSync(out, lines.join("\n") + "\n");
console.log(`${lines.length} rounds -> ${out}`);
