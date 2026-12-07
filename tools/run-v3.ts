import { players, ROLES } from "../packages/data/src/index.js";
import { Rng } from "../packages/sim/src/rng.js";
import { playRound3, type Loadout, type Team3, type Decision3 } from "../packages/sim/src/v3/sim.js";
import { T_STRATS, CT_SETUPS, DEFAULT_CT_POS } from "../packages/sim/src/v3/strats.js";

const N = Number(process.argv[2] ?? 300);
const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const mkTeam = (name: string): Team3 => ({ name, players: tier(72), baseR: [75, 75, 75, 75, 75], ctPos: [...DEFAULT_CT_POS], mental: 0 });
const full = (): Loadout[] => [0, 1, 2, 3, 4].map((i) => ({ weapon: i === 1 ? "awp" : "rifle", armor: true, kit: i >= 3, smoke: 1, flash: 2, molly: 1 }));
const eco = (): Loadout[] => [0, 1, 2, 3, 4].map(() => ({ weapon: "pistol", armor: false, kit: false, smoke: 0, flash: 1, molly: 0 }));
const policy = (d: Decision3, r: Rng) => d.options[Math.floor(r.next() * d.options.length)]!;

const byStrat: Record<string, { n: number; t: number; plant: number; dur: number; kills: number; firstKill: number; reason: Record<string, number>; util: number; err: number }> = {};
const t0 = performance.now();
for (const s of T_STRATS) for (const c of CT_SETUPS) {
  const k = `${s.id}`;
  const st = (byStrat[k] ??= { n: 0, t: 0, plant: 0, dur: 0, kills: 0, firstKill: 0, reason: {}, util: 0, err: 0 });
  for (let i = 0; i < N; i++) {
    const rng = new Rng(1000 + i * 7 + s.id.length * 13 + c.id.length);
    const g = playRound3({
      teams: { A: mkTeam("A"), B: mkTeam("B") }, ctSide: "B", tStrat: s.id, ctSetup: c.id,
      loadout: { A: s.eco ? eco() : full(), B: full() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 },
      rng, interactive: { A: false, B: false }, policy,
    });
    let r = g.next(); let fk = -1; let guard = 0;
    while (!r.done) {
      const e = r.value as { type?: string; t: number };
      if (e.type === "kill" && fk < 0) fk = e.t;
      if (e.type === "util") st.util++;
      r = g.next();
      if (++guard > 100000) { st.err++; break; }
    }
    if (!r.done) continue;
    const o = r.value;
    st.n++; if (o.winner === "A") st.t++; if (o.planted) st.plant++; st.dur += o.duration; st.kills += o.kills.length; st.firstKill += fk;
    st.reason[o.reason] = (st.reason[o.reason] ?? 0) + 1;
  }
}
for (const [k, s] of Object.entries(byStrat)) {
  console.log(`${k.padEnd(10)} T%=${(s.t / s.n * 100).toFixed(0).padStart(3)} plant%=${(s.plant / s.n * 100).toFixed(0).padStart(3)} dur=${(s.dur / s.n).toFixed(0)} kills=${(s.kills / s.n).toFixed(1)} 1stK=${(s.firstKill / s.n).toFixed(0)} util=${(s.util / s.n).toFixed(1)} ${JSON.stringify(s.reason)} err=${s.err}`);
}
console.log(((performance.now() - t0) / 1000).toFixed(1), "s");
