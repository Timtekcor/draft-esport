import { players, staff, playerById, staffById, ROLES, type PlayerCard, type Role, type StaffCard } from "@draft/data";
import { evaluateRoster, type RosterEvaluation } from "@draft/club";
import { Rng, v2 } from "@draft/sim";

export interface Club {
  name: string;
  credits: number;
  owned: Record<string, number>; // card id -> copies
  roster: (string | null)[]; // 5 slots, ROLES order
  staff: { Coach: string | null; Analyste: string | null; Mental: string | null };
  wins: number; losses: number; matches: number;
  firstGoldClaimed: boolean;
  /** CT position of each roster slot (slice 0.2). Missing on older saves. */
  ctPos?: v2.CtPos[];
}

export const PACKS = {
  bronze: { label: "Pack Bronze", price: 750, size: 3 },
  or: { label: "Pack Or", price: 7500, size: 5 },
} as const;
export type PackKind = keyof typeof PACKS;

export const QUICK_SELL: Record<PlayerCard["rarity"], number> = { Bronze: 40, Argent: 120, Or: 600 };
export const REWARD = { win: 400, loss: 200 };

const pool = (r: PlayerCard["rarity"]) => players.filter((p) => p.rarity === r);
const rand = () => crypto.getRandomValues(new Uint32Array(1))[0]! / 2 ** 32;
const pick = <T>(xs: readonly T[], r = rand): T => xs[Math.floor(r() * xs.length)]!;

/** GDD 7: starter pack covers the 5 roles with Bronze/Silver cards, plus 2 extras and a Silver coach. */
export function newClub(name: string): Club {
  const owned: Record<string, number> = {};
  const roster: string[] = [];
  for (const role of ROLES) {
    const c = pick(players.filter((p) => p.role === role && p.rarity !== "Or"));
    owned[c.id] = 1; roster.push(c.id);
  }
  for (let i = 0; i < 2; i++) { const c = pick(players.filter((p) => p.rarity !== "Or" && !owned[p.id])); owned[c.id] = 1; }
  const coach = pick(staff.filter((s) => s.type === "Coach" && s.rarity === "Argent"));
  owned[coach.id] = 1;
  return { name, credits: 2000, owned, roster, staff: { Coach: coach.id, Analyste: null, Mental: null }, wins: 0, losses: 0, matches: 0, firstGoldClaimed: false };
}

export interface PackCard { card: PlayerCard; duplicate: boolean }

/** GDD 5: Or = 1 gold guaranteed then 30 % gold, else silver 60 % / bronze 40 %. Bronze = bronze, 10 % silver. */
export function rollPack(kind: PackKind, forceRole?: Role): PlayerCard[] {
  const out: PlayerCard[] = [];
  for (let i = 0; i < PACKS[kind].size; i++) {
    if (kind === "or") {
      if (i === 0) out.push(pick(forceRole ? pool("Or").filter((p) => p.role === forceRole) : pool("Or")));
      else out.push(pick(rand() < 0.3 ? pool("Or") : rand() < 0.6 ? pool("Argent") : pool("Bronze")));
    } else out.push(pick(rand() < 0.1 ? pool("Argent") : pool("Bronze")));
  }
  return out.sort((a, b) => a.ovr - b.ovr); // best card revealed last
}

export function addCards(club: Club, cards: PlayerCard[]): { club: Club; result: PackCard[]; sold: number } {
  const owned = { ...club.owned };
  let sold = 0;
  const result = cards.map((card) => {
    const duplicate = (owned[card.id] ?? 0) > 0;
    if (duplicate) sold += QUICK_SELL[card.rarity]; else owned[card.id] = 1;
    return { card, duplicate };
  });
  return { club: { ...club, owned, credits: club.credits + sold }, result, sold };
}

export function rosterCards(club: Club): (PlayerCard | null)[] { return club.roster.map((id) => (id ? playerById.get(id) ?? null : null)); }
export function staffCards(club: Club): StaffCard[] {
  return Object.values(club.staff).flatMap((id) => (id && staffById.get(id) ? [staffById.get(id)!] : []));
}
export function evaluate(club: Club): RosterEvaluation | null {
  const r = rosterCards(club);
  if (r.some((c) => !c)) return null;
  return evaluateRoster(r as PlayerCard[], ROLES, staffCards(club));
}
export function weakestRole(club: Club): Role {
  const ev = evaluate(club);
  if (!ev) return ROLES[0];
  return [...ev.slots].sort((a, b) => a.slotOvr - b.slotOvr)[0]!.slot;
}

export const DIFFICULTIES = [
  { id: "semi", label: "Semi-pro", delta: -4 },
  { id: "pro", label: "Pro", delta: 0 },
  { id: "elite", label: "Élite", delta: 4 },
] as const;

const AI_NAMES = ["Mistral Five", "Basalt", "Overclock", "Lynx Academy", "Red Harbor", "Glacier"];
const STYLES = [{ a: 0.75, label: "aime le site A" }, { a: 0.25, label: "aime le site B" }, { a: 0.5, label: "joue les deux sites" }];

export interface Opponent { name: string; setup: v2.TeamSetup; ovr: number; chem: number; style: string }

/** Squad Battles opponent: for each role, the card closest to the target rating, plus a coach and a T-side habit. */
export function aiOpponent(target: number, seed: number): Opponent {
  const r = new Rng(seed);
  const roster = ROLES.map((role) => {
    const cands = players.filter((p) => p.role === role).sort((a, b) => Math.abs(a.ovr - target) - Math.abs(b.ovr - target));
    return cands[Math.floor(r.next() * Math.min(2, cands.length))]!;
  });
  const name = AI_NAMES[Math.floor(r.next() * AI_NAMES.length)]!;
  const coach = staff.filter((s) => s.type === "Coach")[Math.floor(r.next() * 4)]!;
  const style = STYLES[Math.floor(r.next() * STYLES.length)]!;
  const setup = v2.makeSetup({ name, players: roster, staff: [coach], tendencyA: style.a });
  return { name, setup, ovr: setup.rating, chem: setup.teamChem, style: style.label };
}

export const clubCtPos = (club: Club): v2.CtPos[] => club.ctPos ?? [...v2.DEFAULT_CT_POS];
export function mySetup(club: Club): v2.TeamSetup {
  return v2.makeSetup({ name: club.name, players: rosterCards(club) as PlayerCard[], staff: staffCards(club), ctPos: clubCtPos(club) });
}

/** Pairs of starters from the same team: they trade each other better when they fight together. */
export function duos(ps: PlayerCard[]): [number, number][] {
  const out: [number, number][] = [];
  for (let i = 0; i < ps.length; i++) for (let j = i + 1; j < ps.length; j++) if (ps[i]!.team === ps[j]!.team) out.push([i, j]);
  return out;
}
export const isNatural = (p: PlayerCard, pos: v2.CtPos) => v2.NATURAL_POS[p.role]!.includes(pos);

const KEY = "draft-esport-club-v1" // kept so existing clubs survive the rename;
export function load(): Club | null { try { const s = localStorage.getItem(KEY); return s ? (JSON.parse(s) as Club) : null; } catch { return null; } }
export function save(c: Club) { try { localStorage.setItem(KEY, JSON.stringify(c)); } catch { /* storage unavailable: session-only */ } }
export function reset() { try { localStorage.removeItem(KEY); } catch { /* ignore */ } }
