import { players, ROLES } from "../packages/data/src/index.js";
import { Rng } from "../packages/sim/src/rng.js";
import { playRound3, type Ev3, type Decision3 } from "../packages/sim/src/v3/sim.js";
import { Caster } from "../packages/sim/src/v3/caster.js";
import { fullBuy } from "../packages/sim/src/v3/criteria.js";
import { DEFAULT_CT_POS } from "../packages/sim/src/v3/strats.js";
const strat = process.argv[2] ?? "execA", setup = process.argv[3] ?? "standard", seed = Number(process.argv[4] ?? 3);
const pickTeam = (k: number) => ROLES.map((r) => players.filter((p) => p.role === r)[k]!);
const A = { name: "Corsaires Lyon", players: pickTeam(0) }, B = { name: "Sentinelles Nord", players: pickTeam(1) };
const g = playRound3({ teams: { A: { ...A, baseR: [75,75,75,75,75], ctPos: [...DEFAULT_CT_POS], mental: 0 }, B: { ...B, baseR: [75,75,75,75,75], ctPos: [...DEFAULT_CT_POS], mental: 0 } },
  ctSide: "B", tStrat: strat, ctSetup: setup, loadout: { A: fullBuy(), B: fullBuy() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
  rng: new Rng(seed), interactive: { A: false, B: false }, policy: (d: Decision3, r: Rng) => d.options[Math.floor(r.next() * 2)]! });
const c = new Caster({ teams: { A, B }, ctSide: "B", round: 7, score: { A: 3, B: 3 }, tStrat: strat, ctSetup: setup, seed });
const out = [...c.intro()];
let r = g.next(); while (!r.done) { if ((r.value as any).type) out.push(...c.feed(r.value as Ev3)); r = g.next(); }
for (const l of out.sort((a, b) => a.t - b.t)) { const m = Math.floor((115 - Math.max(0, l.t)) / 60), s = Math.floor((115 - Math.max(0, l.t)) % 60); console.log(`${l.t < 0 ? "achat" : `${m}:${String(s).padStart(2, "0")}`}  ${l.who === "cast" ? "MAX" : "LÉA"}${"!".repeat(l.hype)}  ${l.text}`); }
