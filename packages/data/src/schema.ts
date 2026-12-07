import { z } from "zod";

export const ROLES = ["Entry", "AWPer", "Support", "Lurker", "IGL"] as const;
export const ATTRIBUTES = ["AIM", "REFLEX", "UTILITY", "GAMESENSE", "CLUTCH", "LEADERSHIP"] as const;
export const RARITIES = ["Bronze", "Argent", "Or"] as const;

export const Role = z.enum(ROLES);
export type Role = z.infer<typeof Role>;
export type Attribute = (typeof ATTRIBUTES)[number];

const attr = z.number().int().min(1).max(99);

export const PlayerCard = z.object({
  id: z.string().regex(/^J\d{2,}$/),
  pseudo: z.string().min(2),
  role: Role,
  role2: Role,
  team: z.string(),
  region: z.enum(["Europe", "CIS", "Amériques", "Asie", "Océanie"]),
  nation: z.string(),
  rarity: z.enum(RARITIES),
  ovr: z.number().int().min(1).max(99),
  AIM: attr, REFLEX: attr, UTILITY: attr, GAMESENSE: attr, CLUTCH: attr, LEADERSHIP: attr,
}).refine((p) => p.role !== p.role2, "role2 must differ from role");
export type PlayerCard = z.infer<typeof PlayerCard>;

export const StaffCard = z.object({
  id: z.string().regex(/^S\d{2,}$/),
  nom: z.string(),
  type: z.enum(["Coach", "Analyste", "Mental"]),
  style: z.string(),
  bonus: z.number().int().min(0).max(5),
  rarity: z.enum(RARITIES),
});
export type StaffCard = z.infer<typeof StaffCard>;

export const SimParams = z.object({
  scale: z.number().positive(), ct_adv: z.number(), eco_pen: z.number(), force_pen: z.number(),
  lead_k: z.number(), util_k: z.number(), clutch_k: z.number(), entry_first: z.number().positive(),
  form_sd: z.number().nonnegative(), full: z.number().int(), force: z.number().int(),
});
export type SimParams = z.infer<typeof SimParams>;

const weightRow = z.object({ AIM: z.number(), REFLEX: z.number(), UTILITY: z.number(), GAMESENSE: z.number(), CLUTCH: z.number(), LEADERSHIP: z.number() });

export const Rules = z.object({
  roles: z.array(Role).length(5),
  attributes: z.array(z.string()).length(6),
  weights: z.record(Role, weightRow),
  chemEffect: z.object({ "0": z.number(), "1": z.number(), "2": z.number(), "3": z.number() }),
  sim: SimParams,
});
export type Rules = z.infer<typeof Rules>;
