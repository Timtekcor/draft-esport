import { describe, expect, it } from "vitest";
import { runRound3 } from "../src/v3/criteria.js";
import { isOpen, losStatic } from "../src/v3/geo.js";
import { CT_SETUPS, SPOT, T_STRATS } from "../src/v3/strats.js";

describe("engine v3", () => {
  it("is deterministic for a seed", () => {
    const a = runRound3("execA", "standard", 42), b = runRound3("execA", "standard", 42);
    expect(a.o).toEqual(b.o);
    expect(a.frames).toBe(b.frames);
  });
  it("every named spot is walkable", () => {
    for (const [k, v] of Object.entries(SPOT)) expect(isOpen(v[0], v[1]), k).toBe(true);
  });
  it("spawns cannot see each other", () => {
    expect(losStatic(SPOT.tSpawn as [number, number], SPOT.ctSpawn as [number, number])).toBe(false);
  });
  it("every strategy and setup finishes a round within the clock", () => {
    for (const s of T_STRATS) for (const c of CT_SETUPS) {
      const r = runRound3(s.id, c.id, 7, { eco: !!s.eco });
      expect(r.o.duration).toBeLessThanOrEqual(155);
      expect(["élimination", "bombe", "défuse", "temps"]).toContain(r.o.reason);
    }
  });
});

import { Caster } from "../src/v3/caster.js";
import { players, ROLES } from "@draft/data";
import { Rng } from "../src/rng.js";
import { playRound3, type Ev3 } from "../src/v3/sim.js";
import { fullBuy, team3 } from "../src/v3/criteria.js";

describe("caster v3", () => {
  it("calls a whole round in French, in time order per voice, without spam", () => {
    const tm = (k: number) => ({ name: k ? "Sentinelles" : "Corsaires", players: ROLES.map((r) => players.filter((p) => p.role === r)[k]!) });
    const A = tm(0), B = tm(1);
    for (const seed of [1, 2, 3, 4, 5]) {
      const g = playRound3({ teams: { A: { ...team3("A"), ...A }, B: { ...team3("B"), ...B } }, ctSide: "B", tStrat: "execA", ctSetup: "standard",
        loadout: { A: fullBuy(), B: fullBuy() }, form: { A: 0, B: 0 }, tilt: { A: 0, B: 0 }, boost: { A: 0, B: 0 }, rng: new Rng(seed), interactive: { A: false, B: false }, policy: (d) => d.options[0]! });
      const c = new Caster({ teams: { A, B }, ctSide: "B", round: 1, score: { A: 0, B: 0 }, tStrat: "execA", ctSetup: "standard", seed });
      const lines = [...c.intro()];
      let r = g.next();
      while (!r.done) { lines.push(...c.feed(r.value as Ev3)); r = g.next(); }
      expect(lines.length).toBeGreaterThan(6);
      expect(lines.some((l) => l.who === "analyste")).toBe(true);
      expect(lines.at(-1)!.text).toMatch(/round|Round|explose/);
      const calm = lines.filter((l) => l.who === "cast" && l.hype < 2);
      for (let i = 1; i < calm.length; i++) expect(calm[i]!.t - calm[i - 1]!.t).toBeGreaterThanOrEqual(0);
    }
  });
});
