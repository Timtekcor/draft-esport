/** Exports the Citadelle v3 layout (grid, areas, walls, boxes, spots, plant zones) as JSON for Blender and Unity.
 *  Run: pnpm exec tsx tools/export-map-v3.ts [out.json] */
import { writeFileSync } from "node:fs";
import { AREAS, WALLS, BOXES, PLANT, W, H, GU, openGrid } from "../packages/sim/src/v3/geo.js";
import { SPOT } from "../packages/sim/src/v3/strats.js";

const out = process.argv[2] ?? "art/citadelle/citadelle_layout.json";
const grid = Array.from(openGrid(), (v) => v);
writeFileSync(out, JSON.stringify({
  note: "1 map unit = 40 game units (about 1.016 m). Blender/Unity: X = x * cell, Z(up)=height, Y(north) = (H - y) * cell. CT spawn is north.",
  W, H, GU, cellMeters: 1.016,
  areas: AREAS, walls: WALLS, boxes: BOXES, plant: PLANT, spots: SPOT,
  open: grid.join(""),
}, null, 0));
console.log("wrote", out);
