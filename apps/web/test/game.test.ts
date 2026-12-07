import { describe, expect, it } from "vitest";
import { ROLES, playerById } from "@draft/data";
import * as G from "../src/game";
import { v2 } from "@draft/sim";

describe("club economy (GDD 5 and 7)", () => {
  it("starter club covers the 5 roles with non-gold cards and 2 000 credits", () => {
    for (let i = 0; i < 50; i++) {
      const c = G.newClub("t");
      expect(c.credits).toBe(2000);
      expect(c.roster.map((id) => playerById.get(id!)!.role)).toEqual([...ROLES]);
      for (const id of c.roster) expect(playerById.get(id!)!.rarity).not.toBe("Or");
    }
  });
  it("gold pack always has 5 cards and at least one gold", () => {
    for (let i = 0; i < 300; i++) {
      const p = G.rollPack("or");
      expect(p).toHaveLength(5);
      expect(p.some((c) => c.rarity === "Or")).toBe(true);
    }
  });
  it("forced-role gold pack guarantees a gold at that role", () => {
    for (let i = 0; i < 100; i++) expect(G.rollPack("or", "IGL").some((c) => c.rarity === "Or" && c.role === "IGL")).toBe(true);
  });
  it("bronze pack never contains gold", () => {
    for (let i = 0; i < 300; i++) expect(G.rollPack("bronze").every((c) => c.rarity !== "Or")).toBe(true);
  });
  it("duplicates are quick-sold for their rarity value", () => {
    const c = G.newClub("t");
    const dup = playerById.get(c.roster[0]!)!;
    const { club, sold, result } = G.addCards(c, [dup]);
    expect(result[0]!.duplicate).toBe(true);
    expect(sold).toBe(G.QUICK_SELL[dup.rarity]);
    expect(club.credits).toBe(c.credits + sold);
  });
  it("a v2 match against an AI opponent returns a legal result", () => {
    const c = G.newClub("t");
    const opp = G.aiOpponent(65, 3);
    const m = v2.playMatchV2(G.mySetup(c), opp.setup, 42);
    expect(Math.max(m.state.score.A, m.state.score.B)).toBeGreaterThanOrEqual(13);
  });
  it("default CT positions use each of the 5 spots once", () => {
    expect(new Set(G.clubCtPos(G.newClub("t"))).size).toBe(5);
  });
});
