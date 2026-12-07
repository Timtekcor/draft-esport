import { players, staff, ROLES, ATTRIBUTES, type PlayerCard } from "@draft/data";
import { buildTeam, simulateSeries } from "./index.js";

/** Design targets of the match engine (Concept gate, 2026-12-07). Each runs N matches. */
export interface Criterion { id: string; label: string; value: number; min: number; max: number; ok: boolean }

const tier = (ovr: number) => ROLES.map((r) => players.find((p) => p.role === r && p.ovr === ovr)!);
const shift = (ps: PlayerCard[], d: number): PlayerCard[] =>
  ps.map((p) => { const q = { ...p, ovr: p.ovr + d }; for (const a of ATTRIBUTES) q[a] = p[a] + d; return q; });

export function runCriteria(N = 10000): Criterion[] {
  const out: Criterion[] = [];
  const add = (id: string, label: string, value: number, min: number, max: number) => out.push({ id, label, value, min, max, ok: value >= min && value <= max });
  const base = tier(72);
  const B = buildTeam({ name: "B", players: base, chemOverride: 2 });
  const eq = simulateSeries(buildTeam({ name: "A", players: base, chemOverride: 2 }), B, N, 101);
  add("C2", "Rounds moyens, équipes égales", eq.avgRounds, 20, 22.5);
  add("C3", "Taux de prolongations, équipes égales", eq.overtimeRate, 0.06, 0.12);
  add("C3b", "Scores écrasants (≤3 rounds perdus)", eq.blowoutRate, 0.03, 0.15);
  add("C1", "Victoires roster +5", simulateSeries(buildTeam({ name: "A", players: shift(base, 5), chemOverride: 2 }), B, N, 102).winRateA, 0.65, 0.75);
  add("C6", "Victoires outsider -10", 1 - simulateSeries(buildTeam({ name: "A", players: shift(base, 10), chemOverride: 2 }), B, N, 103).winRateA, 0.08, 0.25);
  add("C4", "Chimie 15 contre 5", simulateSeries(buildTeam({ name: "A", players: base, chemOverride: 3 }), buildTeam({ name: "B", players: base, chemOverride: 1 }), N, 104).winRateA, 0.58, 0.66);
  const stack = [...players.filter((p) => (p.role === "AWPer" || p.role === "Entry") && p.ovr >= 81), players.find((p) => p.role === "AWPer" && p.ovr === 76)!];
  add("C5", "Stars hors rôle contre équilibré 76", simulateSeries(buildTeam({ name: "S", players: stack }), buildTeam({ name: "E", players: tier(76) }), N, 105).winRateA, 0.35, 0.45);
  const gold = staff.filter((s) => s.rarity === "Or");
  add("C7", "Staff Or contre sans staff", simulateSeries(buildTeam({ name: "A", players: base, staff: [gold[0]!, gold[2]!, gold[3]!], chemOverride: 2 }), B, N, 106).winRateA, 0.55, 0.68);
  return out;
}
