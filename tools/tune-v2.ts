import { v2 } from "@draft/sim";
const over = JSON.parse(process.argv[2] ?? "{}");
const N = Number(process.argv[3] ?? 300);
const P = { ...v2.V2, ...over };
const res = v2.runCriteriaV2(N, P);
console.log(JSON.stringify(over), res.map((c) => `${c.ok ? "" : "!"}${c.id}=${c.value.toFixed(2)}`).join(" "));
