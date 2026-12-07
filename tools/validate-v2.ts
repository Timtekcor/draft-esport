import { v2 } from "@draft/sim";
const N = Number(process.argv[2] ?? 1000);
const t0 = performance.now();
const res = v2.runCriteriaV2(N);
for (const c of res) console.log(`${c.ok ? "OK " : "KO "} ${c.id.padEnd(3)} ${c.label.padEnd(48)} ${c.value.toFixed(3)}  [${c.min} - ${c.max}]`);
console.log(`${((performance.now() - t0) / 1000).toFixed(1)} s`);
if (res.some((c) => !c.ok)) process.exit(1);
