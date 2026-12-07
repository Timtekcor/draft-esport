import { describe, expect, it } from "vitest";
import { players, ROLES } from "@draft/data";
import { buildTeam, simulateMatch, runCriteria, Rng } from "../src/index.js";

const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const A = buildTeam({ name: "A", players: tier(76) });
const B = buildTeam({ name: "B", players: tier(72) });

describe("Rng", () => {
  it("is deterministic", () => {
    const a = new Rng(42), b = new Rng(42);
    for (let i = 0; i < 100; i++) expect(a.next()).toBe(b.next());
  });
});

describe("simulateMatch", () => {
  it("is deterministic for a given seed", () => {
    expect(simulateMatch(A, B, 7)).toEqual(simulateMatch(A, B, 7));
  });
  it("always produces a legal CS2 score", () => {
    for (let s = 0; s < 500; s++) {
      const m = simulateMatch(A, B, s);
      const hi = Math.max(m.scoreA, m.scoreB), lo = Math.min(m.scoreA, m.scoreB);
      if (m.overtimes === 0) { expect(hi).toBe(13); expect(lo).toBeLessThanOrEqual(11); }
      else { expect(hi).toBe(13 + 3 * m.overtimes); expect(hi - lo).toBeGreaterThanOrEqual(1); }
      expect(m.rounds.length).toBe(m.scoreA + m.scoreB);
    }
  });
  it("ends every round with one side fully eliminated", () => {
    const m = simulateMatch(A, B, 3);
    for (const r of m.rounds) {
      const deadA = r.kills.filter((k) => k.victim.side === "A").length;
      const deadB = r.kills.filter((k) => k.victim.side === "B").length;
      expect(r.winner === "A" ? deadB : deadA).toBe(5);
      expect(r.winner === "A" ? deadA : deadB).toBeLessThan(5);
    }
  });
  it("keeps money within CS2 bounds", () => {
    const m = simulateMatch(A, B, 11);
    for (const r of m.rounds) for (const v of [r.moneyA, r.moneyB]) { expect(v).toBeGreaterThanOrEqual(0); expect(v).toBeLessThanOrEqual(16000); }
  });
  it("starts each regulation half with a pistol round", () => {
    const m = simulateMatch(A, B, 5);
    expect(m.rounds[0]!.buyA).toBe("pistol");
    if (m.rounds.length > 12) expect(m.rounds[12]!.buyA).toBe("pistol");
  });
});

describe("design criteria (smoke run, 1 500 matches each)", () => {
  it("stays near the gate targets", () => {
    for (const c of runCriteria(1500)) {
      const tol = c.id === "C2" ? 0.6 : 0.04; // sampling noise at small N
      expect(c.value, `${c.id} ${c.label}`).toBeGreaterThanOrEqual(c.min - tol);
      expect(c.value, `${c.id} ${c.label}`).toBeLessThanOrEqual(c.max + tol);
    }
  });
});
