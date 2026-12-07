/** Writes reference traces of the TypeScript engine; the C# port (unity/sim-tests) must reproduce them exactly. */
import { writeFileSync } from "node:fs";
import { players, staff, ROLES, type PlayerCard } from "../packages/data/src/index.js";
import { v2, Rng } from "@draft/sim";

const tier = (o: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === o)!);
const f = (x: number) => x.toFixed(6);

function trace(A: v2.TeamSetup, B: v2.TeamSetup, seed: number, interactiveA: boolean) {
  const s = v2.newMatch(seed, A, B);
  const rng = new Rng(seed);
  const lines: string[] = [];
  while (!s.over && s.round < 80) {
    const plan = v2.aiPlan(s, { A, B }, rng, { A: "smart", B: "smart" });
    v2.applyBuy(s, "A", plan.buy.A); v2.applyBuy(s, "B", plan.buy.B);
    const g = v2.playRound({ state: s, teams: { A, B }, plan, rng, interactive: { A: interactiveA, B: false }, policy: v2.aiDecision });
    const ev: string[] = [];
    let r = g.next();
    while (!r.done) {
      const v = r.value;
      if ("options" in v) {
        const a = v.options[(s.round + Math.floor(v.t)) % v.options.length]!;
        ev.push(["D", v.kind, v.team, f(v.t), a].join(":"));
        r = g.next(a);
        continue;
      }
      if (v.type === "kill") ev.push(["k", f(v.t), v.killer.team + v.killer.idx, v.victim.team + v.victim.idx, v.weapon, v.at, String(v.trade)].join(":"));
      else if (v.type === "move") ev.push(["m", f(v.t), v.team + v.idx, f(v.t1), String(v.path.length)].join(":"));
      else if (v.type === "util") ev.push(["u", f(v.t), v.kind, f(v.at[0]), f(v.at[1])].join(":"));
      else ev.push([v.type, f(v.t)].join(":"));
      r = g.next();
    }
    const o = r.value;
    lines.push(["R" + s.round, s.ctSide, plan.tCall, plan.ctSetup, plan.buy.A, plan.buy.B, "|", o.winner, o.reason, String(o.planted), o.site ?? "-", f(o.duration), "|", ev.join(" ")].join(" "));
    v2.applyOutcome(s, plan, o);
    lines.push(["S", s.score.A + "-" + s.score.B, s.players.A.map((p) => p.money).join(","), s.players.B.map((p) => p.money).join(",")].join(" "));
  }
  return lines;
}

const out: { name: string; lines: string[] }[] = [];
const gold = staff.filter((x) => x.rarity === "Or");
const A72 = v2.makeSetup({ name: "A", players: tier(72) });
const B76 = v2.makeSetup({ name: "B", players: tier(76), staff: [gold[0]!, gold[3]!], tendencyA: 0.75 });
const mixed = v2.makeSetup({ name: "M", players: [players[1]!, players[12]!, players[21]!, players[24]!, players[38]!] as PlayerCard[], ctPos: ["aLong", "mid", "aAnchor", "bEntrance", "bAnchor"] });
const N = Number(process.argv[2] ?? 60);
for (let k = 0; k < N; k++) {
  out.push({ name: "ai-" + k, lines: trace(A72, B76, 1000 + k, false) });
  out.push({ name: "int-" + k, lines: trace(mixed, A72, 5000 + k, true) });
}
writeFileSync(process.argv[3] ?? "unity/sim-tests/parity.json", JSON.stringify(out));
console.log(out.length + " matchs de référence écrits");
