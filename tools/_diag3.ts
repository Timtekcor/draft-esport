import { players, ROLES } from "../packages/data/src/index.js";
import { Rng } from "../packages/sim/src/rng.js";
import { playRound3, type Loadout, type Team3, type Decision3 } from "../packages/sim/src/v3/sim.js";
import { DEFAULT_CT_POS, CT_SETUPS } from "../packages/sim/src/v3/strats.js";
const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const mkTeam = (name: string): Team3 => ({ name, players: tier(72), baseR: [75, 75, 75, 75, 75], ctPos: [...DEFAULT_CT_POS], mental: 0 });
const full = (): Loadout[] => [0, 1, 2, 3, 4].map((i) => ({ weapon: i === 1 ? "awp" : "rifle", armor: true, kit: i >= 3, smoke: 1, flash: 2, molly: 1 }));
const eco = (): Loadout[] => [0, 1, 2, 3, 4].map(() => ({ weapon: "pistol", armor: false, kit: false, smoke: 0, flash: 1, molly: 0 }));
const strat = process.argv[2] ?? "execA"; const N = Number(process.argv[3] ?? 100); const ecoT = process.argv[4] === "eco";
const deaths: Record<string, number> = {}; const tk: Record<string, number> = {};
for (const c of CT_SETUPS) for (let i = 0; i < N; i++) {
  const g = playRound3({ teams: { A: mkTeam("A"), B: mkTeam("B") }, ctSide: "B", tStrat: strat, ctSetup: c.id,
    loadout: { A: ecoT ? eco() : full(), B: full() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
    rng: new Rng(500 + i), interactive: { A: false, B: false }, policy: (d: Decision3, r: Rng) => d.options[Math.floor(r.next() * 2)]! });
  let r = g.next();
  while (!r.done) { const e: any = r.value; if (e.type === "kill") { const k = `${e.victim.team === "A" ? "T" : "CT"} dies @${e.through} t${Math.floor(e.t / 10) * 10}`; deaths[k] = (deaths[k] ?? 0) + 1; } r = g.next(); }
}
for (const [k, v] of Object.entries(deaths).sort((a, b) => b[1] - a[1]).slice(0, 25)) console.log(String(v).padStart(4), k);
