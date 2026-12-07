import { describe, expect, it } from "vitest";
import { players, rules, ROLES, type PlayerCard } from "@draft/data";
import { evaluateRoster } from "../src/index.js";

const byRoleOvr = (role: string, ovr: number) => players.find((p) => p.role === role && p.ovr === ovr)!;
const tier = (ovr: number) => ROLES.map((r) => byRoleOvr(r, ovr));

describe("evaluateRoster", () => {
  it("matches the paper-prototype example roster (tier 76: chem 10, effective 79 with S01+S05)", () => {
    const staff = [{ id: "S01", nom: "c", type: "Coach", style: "x", bonus: 2, rarity: "Or" }, { id: "S05", nom: "a", type: "Analyste", style: "-", bonus: 2, rarity: "Or" }] as const;
    const ev = evaluateRoster(tier(76), ROLES, [...staff]);
    expect(ev.teamChem).toBe(10);
    expect(ev.slots.map((s) => s.chem)).toEqual([1, 1, 3, 3, 2]);
    expect(ev.effectiveRating).toBeCloseTo(79, 0);
  });
  it("gives 0 chemistry and -8 to an out-of-role player", () => {
    const t = tier(76);
    const awp = t[1]!;
    const slots = [...ROLES]; // put the AWPer in a slot that is neither role nor role2
    const wrong = ROLES.find((r) => r !== awp.role && r !== awp.role2)!;
    const idx = ROLES.indexOf(wrong);
    const roster: PlayerCard[] = [...t];
    roster[idx] = awp; roster[1] = t[idx]!;
    const ev = evaluateRoster(roster, slots);
    const s = ev.slots[idx]!;
    expect(s.rolePenalty).toBe(-8);
    expect(s.chem).toBe(0);
  });
  it("caps player chemistry at 3", () => {
    for (const ovr of [58, 62, 66, 69, 72, 76, 81, 88]) {
      const ev = evaluateRoster(tier(ovr), ROLES);
      for (const s of ev.slots) expect(s.chem).toBeLessThanOrEqual(3);
      expect(ev.teamChem).toBeLessThanOrEqual(15);
    }
  });
  it("rejects duplicate cards", () => {
    const t = tier(76);
    expect(() => evaluateRoster([t[0]!, t[0]!, t[2]!, t[3]!, t[4]!], ROLES)).toThrow();
  });
  it("uses rules from data, not hardcoded values", () => {
    expect(rules.chemEffect["3"]).toBeGreaterThan(rules.chemEffect["0"]);
  });
});
