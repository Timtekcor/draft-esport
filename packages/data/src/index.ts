import { z } from "zod";
import cardsJson from "./cards.json";
import rulesJson from "./rules.json";
import { PlayerCard, StaffCard, Rules, ATTRIBUTES, type Role } from "./schema.js";

export * from "./schema.js";

/** Content is validated at load time: a broken data file fails fast, in CI and in the client. */
export const rules: Rules = Rules.parse(rulesJson);
export const players: PlayerCard[] = z.array(PlayerCard).parse(cardsJson.players);
export const staff: StaffCard[] = z.array(StaffCard).parse(cardsJson.staff);

/** Overall rating of a card in its primary role: weighted attributes, rounded half up. */
export function overall(card: Pick<PlayerCard, Exclude<keyof PlayerCard, "ovr">> | PlayerCard, role: Role = card.role): number {
  const w = rules.weights[role];
  const sum = ATTRIBUTES.reduce((acc, a) => acc + card[a] * w[a], 0);
  return Math.floor(sum + 0.5 + 1e-7);
}

export function rarityOf(ovr: number): PlayerCard["rarity"] {
  return ovr >= 75 ? "Or" : ovr >= 65 ? "Argent" : "Bronze";
}

export const playerById = new Map(players.map((p) => [p.id, p]));
export const staffById = new Map(staff.map((s) => [s.id, s]));
