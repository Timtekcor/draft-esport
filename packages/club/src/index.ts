import { rules, type PlayerCard, type Role, type StaffCard } from "@draft/data";

export type ChemPoints = 0 | 1 | 2 | 3;

export interface SlotResult {
  player: PlayerCard;
  slot: Role;
  /** 0 in primary role, -2 in secondary role, -8 out of role */
  rolePenalty: number;
  slotOvr: number;
  chem: ChemPoints;
  links: { team: number; region: number; nation: number; fiveRoles: number };
}

export interface RosterEvaluation {
  slots: SlotResult[];
  teamChem: number; // 0..15
  avgSlotOvr: number;
  staffBonus: number;
  effectiveRating: number;
}

const count = <T>(xs: T[]) => xs.reduce((m, x) => m.set(x, (m.get(x) ?? 0) + 1), new Map<T, number>());

/** Rules: GDD section "Chimie". Kept in one pure function so client and server share it. */
export function evaluateRoster(players: PlayerCard[], slots: readonly Role[], staff: StaffCard[] = []): RosterEvaluation {
  if (players.length !== 5 || slots.length !== 5) throw new Error("A roster has exactly 5 players and 5 slots");
  if (new Set(players.map((p) => p.id)).size !== 5) throw new Error("A player card can only be used once");
  const tc = count(players.map((p) => p.team));
  const rc = count(players.map((p) => p.region));
  const nc = count(players.map((p) => p.nation));
  const allInPrimary = new Set(slots).size === 5 && players.every((p, i) => p.role === slots[i]);

  const results: SlotResult[] = players.map((p, i) => {
    const slot = slots[i]!;
    const rolePenalty = p.role === slot ? 0 : p.role2 === slot ? -2 : -8;
    const slotOvr = p.ovr + rolePenalty;
    const t = tc.get(p.team)!;
    const r = rc.get(p.region)!;
    const links = {
      team: t >= 4 ? 3 : t === 3 ? 2 : t === 2 ? 1 : 0,
      region: (r >= 3 ? 1 : 0) + (r >= 5 ? 1 : 0),
      nation: nc.get(p.nation)! >= 3 ? 1 : 0,
      fiveRoles: allInPrimary ? 1 : 0,
    };
    const raw = links.team + links.region + links.nation + links.fiveRoles;
    const chem = (rolePenalty <= -8 ? 0 : Math.min(3, raw)) as ChemPoints;
    return { player: p, slot, rolePenalty, slotOvr, chem, links };
  });

  const coach = staff.filter((s) => s.type === "Coach").reduce((a, s) => a + s.bonus, 0);
  const analyst = staff.filter((s) => s.type === "Analyste").reduce((a, s) => a + s.bonus, 0);
  const staffBonus = coach * 0.6 + analyst * 0.5;
  const avgSlotOvr = results.reduce((a, s) => a + s.slotOvr, 0) / 5;
  const avgEff = results.reduce((a, s) => a + s.slotOvr + rules.chemEffect[String(s.chem) as "0"], 0) / 5;
  return {
    slots: results,
    teamChem: results.reduce((a, s) => a + s.chem, 0),
    avgSlotOvr: Math.round(avgSlotOvr * 10) / 10,
    staffBonus,
    effectiveRating: Math.round((avgEff + staffBonus) * 10) / 10,
  };
}
