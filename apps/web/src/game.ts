import { players, staff, playerById, staffById, ROLES, type PlayerCard, type Role, type StaffCard } from "@draft/data";
import { evaluateRoster, type RosterEvaluation } from "@draft/club";
import { buildTeam, simulateMatch, Rng, type MatchResult, type SimTeam } from "@draft/sim";

export interface Club {
  name: string;
  credits: number;
  owned: Record<string, number>; // card id -> copies
  roster: (string | null)[]; // 5 slots, ROLES order
  staff: { Coach: string | null; Analyste: string | null; Mental: string | null };
  wins: number; losses: number; matches: number;
  firstGoldClaimed: boolean;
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

/** Squad Battles opponent: for each role, the card closest to the target rating. */
export function aiOpponent(target: number, seed: number): { name: string; team: SimTeam; ovr: number } {
  const r = new Rng(seed);
  const roster = ROLES.map((role) => {
    const cands = players.filter((p) => p.role === role).sort((a, b) => Math.abs(a.ovr - target) - Math.abs(b.ovr - target));
    return cands[Math.floor(r.next() * Math.min(2, cands.length))]!;
  });
  const name = AI_NAMES[Math.floor(r.next() * AI_NAMES.length)]!;
  const coach = staff.filter((s) => s.type === "Coach")[Math.floor(r.next() * 4)]!;
  const team = buildTeam({ name, players: roster, staff: [coach] });
  return { name, team, ovr: team.rating };
}

export function playMatch(club: Club, opp: SimTeam, seed: number): { me: SimTeam; result: MatchResult } {
  const me = buildTeam({ name: club.name, players: rosterCards(club) as PlayerCard[], staff: staffCards(club) });
  return { me, result: simulateMatch(me, opp, seed) };
}

export function mvp(team: SimTeam, result: MatchResult, side: "A" | "B") {
  const k = [0, 0, 0, 0, 0], d = [0, 0, 0, 0, 0];
  for (const r of result.rounds) for (const e of r.kills) {
    if (e.killer.side === side) k[e.killer.idx]!++;
    if (e.victim.side === side) d[e.victim.idx]!++;
  }
  const i = k.indexOf(Math.max(...k));
  return { player: team.players[i]!, kills: k, deaths: d };
}

/** One sentence that explains the result from the biggest measurable gap (GDD 4, match summary). */
export function explain(me: SimTeam, opp: SimTeam, won: boolean): string {
  const dr = me.rating - opp.rating, dc = me.teamChem - opp.teamChem;
  if (Math.abs(dc) >= 4) return dc > 0 ? `Votre chimie (${me.teamChem}/15 contre ${opp.teamChem}) a pesé dans les duels.` : `La chimie adverse (${opp.teamChem}/15 contre ${me.teamChem}) a fait la différence : cherchez des liens d'équipe ou de région.`;
  if (Math.abs(dr) >= 3) return dr > 0 ? `Votre roster était mieux noté de ${dr.toFixed(1)} points.` : `L'adversaire était mieux noté de ${(-dr).toFixed(1)} points : visez un pack Or.`;
  return won ? "Match serré, gagné sur la forme du jour et les clutchs." : "Match serré : la forme du jour a tourné en faveur de l'adversaire.";
}

const KEY = "draft-esport-club-v1" // kept so existing clubs survive the rename;
export function load(): Club | null { try { const s = localStorage.getItem(KEY); return s ? (JSON.parse(s) as Club) : null; } catch { return null; } }
export function save(c: Club) { try { localStorage.setItem(KEY, JSON.stringify(c)); } catch { /* storage unavailable: session-only */ } }
export function reset() { try { localStorage.removeItem(KEY); } catch { /* ignore */ } }
