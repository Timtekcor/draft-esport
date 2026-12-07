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
