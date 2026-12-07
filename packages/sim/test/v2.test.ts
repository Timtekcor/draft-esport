import { describe, expect, it } from "vitest";
import { players, ROLES } from "@draft/data";
import { v2, Rng } from "../src/index.js";

const tier = (o: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === o)!);
const A = v2.makeSetup({ name: "A", players: tier(72) });
const B = v2.makeSetup({ name: "B", players: tier(76) });

function interactiveMatch(seed: number, answer: (d: v2.Decision) => string) {
  const s = v2.newMatch(seed, A, B);
  const rng = new Rng(seed);
  const log: string[] = [];
  let decisions = 0;
  while (!s.over) {
    const plan = v2.aiPlan(s, { A, B }, rng, { A: "smart", B: "smart" });
    v2.applyBuy(s, "A", plan.buy.A); v2.applyBuy(s, "B", plan.buy.B);
    const g = v2.playRound({ state: s, teams: { A, B }, plan, rng, interactive: { A: true, B: false }, policy: v2.aiDecision });
    let r = g.next();
    while (!r.done) {
      const v = r.value;
      if ("kind" in v && "options" in v) { decisions++; expect(v.team).toBe("A"); r = g.next(answer(v)); }
      else { log.push(`${v.type}@${v.t.toFixed(2)}`); r = g.next(); }
    }
    v2.applyOutcome(s, plan, r.value);
    for (const side of ["A", "B"] as const) for (const p of s.players[side]) { expect(p.money).toBeGreaterThanOrEqual(0); expect(p.money).toBeLessThanOrEqual(16000); }
  }
  return { s, log, decisions };
}

describe("moteur v2", () => {
  it("est déterministe à seed et réponses égales", () => {
    const a = interactiveMatch(3, (d) => d.options[0]!), b = interactiveMatch(3, (d) => d.options[0]!);
    expect(a.log).toEqual(b.log);
    expect(a.s.score).toEqual(b.s.score);
  });
  it("les réponses du joueur changent le match", () => {
    const a = interactiveMatch(4, (d) => d.options[0]!), b = interactiveMatch(4, (d) => d.options[1]!);
    expect(a.decisions).toBeGreaterThan(0);
    expect(a.log).not.toEqual(b.log);
  });
  it("produit des scores légaux MR12 + prolongations MR3", () => {
    for (let k = 0; k < 300; k++) {
      const m = v2.playMatchV2(A, B, k);
      const hi = Math.max(m.state.score.A, m.state.score.B), lo = Math.min(m.state.score.A, m.state.score.B);
      if (m.state.overtime === 0) { expect(hi).toBe(13); expect(lo).toBeLessThanOrEqual(11); }
      else { expect(hi).toBe(12 + 3 * (m.state.overtime - 1) + 4); expect(hi - lo).toBeGreaterThanOrEqual(1); }
    }
  });
  it("chaque round respecte le chrono et finit par un vainqueur", () => {
    const m = v2.playMatchV2(A, B, 11);
    for (const r of m.rounds) {
      expect(r.out.duration).toBeGreaterThan(0);
      expect(r.out.duration).toBeLessThanOrEqual(v2.ROUND_TIME + v2.BOMB_TIME);
      if (r.out.reason === "défuse" || r.out.reason === "bombe") expect(r.out.planted).toBe(true);
    }
  });
  it("l'itinéraire entre deux callouts suit les couloirs", () => {
    expect(v2.route("tSpawn", "aSite")[0]).toBe("tSpawn");
    expect(v2.route("aSite", "bSite")).toContain("ctSpawn");
  });
  it("critères v2 (fumée, 200 matchs)", () => {
    const res = v2.runCriteriaV2(200);
    const off = res.filter((c) => !c.ok && !["M2", "M5", "D3", "R1"].includes(c.id));
    expect(off.map((c) => `${c.id}=${c.value.toFixed(3)}`)).toEqual([]);
  });
});
