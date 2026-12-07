import type { PlayerCard } from "@draft/data";
import type { CtPos, Lane, NodeId, Pt } from "./map.js";

export type Side = "A" | "B"; // team id (A = user in the client)
export type Camp = "CT" | "T";
export type TCall = "execA" | "execB" | "splitA" | "rushB" | "default" | "fakeAtoB";
export type CtSetup = "standard" | "stackA" | "stackB" | "aggressive";
export type BuyCall = "full" | "force" | "eco";
export type Weapon = "pistol" | "smg" | "rifle" | "awp";

export const T_CALLS: Record<TCall, string> = { execA: "Exécution A", execB: "Exécution B", splitA: "Split A (long + court)", rushB: "Rush B", default: "Default, décision à 1:10", fakeAtoB: "Feinte A, frappe B" };
export const CT_SETUPS: Record<CtSetup, string> = { standard: "Standard 2-1-2", stackA: "Stack A (3 sur A)", stackB: "Stack B (3 sur B)", aggressive: "Agressif : prise d'info long et mid" };
export const BUYS: Record<BuyCall, string> = { full: "Achat complet", force: "Force-buy", eco: "Eco" };
export const WEAPON_LABEL: Record<Weapon, string> = { pistol: "Pistolet", smg: "SMG", rifle: "Fusil", awp: "AWP" };

export interface PlayerState { money: number; weapon: Weapon; armor: boolean; kit: boolean; alive: boolean; kills: number; deaths: number; savedWeapon: Weapon | null; util: number }

export interface TeamSetup {
  name: string;
  players: PlayerCard[]; // in ROLES order
  /** per player duel rating before round modifiers (note au poste + chimie + bonus d'équipe) */
  baseR: number[];
  /** CT position of each player (index -> position) */
  ctPos: CtPos[];
  mental: number; // préparateur mental bonus
  teamChem: number;
  rating: number;
  /** AI personality: preferred T site (0..1 = share of A) */
  tendencyA: number;
}

export interface MatchState {
  seed: number;
  round: number; // 1-based, next round to play
  score: Record<Side, number>;
  ctSide: Side; // which team is CT this half
  players: Record<Side, PlayerState[]>;
  lossStreak: Record<Side, number>;
  timeouts: Record<Side, number>;
  tilt: Record<Side, number>;
  boost: Record<Side, number>; // timeout bonus rounds left
  familiarity: Record<Side, Partial<Record<TCall, number>>>;
  history: { round: number; tCall: TCall; ctSetup: CtSetup; tSite: "A" | "B" | null; winner: Side; reason: string; ctSide: Side }[];
  form: Record<Side, number>;
  over: boolean;
  overtime: number;
}

export interface RoundPlan { tCall: TCall; ctSetup: CtSetup; buy: Record<Side, BuyCall> }

export type RoundEvent =
  | { t: number; type: "move"; team: Side; idx: number; path: Pt[]; t1: number }
  | { t: number; type: "util"; kind: "smoke" | "flash" | "molly"; at: Pt; team: Side }
  | { t: number; type: "kill"; killer: { team: Side; idx: number }; victim: { team: Side; idx: number }; weapon: Weapon; at: NodeId; trade: boolean }
  | { t: number; type: "plant"; site: "A" | "B"; at: Pt }
  | { t: number; type: "defuse" }
  | { t: number; type: "info"; text: string }
  | { t: number; type: "end"; winner: Side; reason: string };

export type Decision =
  | { kind: "rotate"; team: Side; t: number; site: "A" | "B"; seen: number; prompt: string; options: ["rotate", "hold"] }
  | { kind: "site"; team: Side; t: number; prompt: string; options: ["A", "B"] }
  | { kind: "save"; team: Side; t: number; prompt: string; options: ["save", "play"] };
export type Answer = string;
export type Lanes = Partial<Record<Lane, number[]>>;
