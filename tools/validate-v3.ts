import { runCriteriaV3 } from "../packages/sim/src/v3/criteria.js";
const N = Number(process.argv[2] ?? 40);
const t0 = performance.now();
const res = runCriteriaV3(N);
for (const c of res) console.log(`${c.ok ? "OK " : "KO "} ${c.id.padEnd(4)} ${c.label.padEnd(52)} ${c.value.toFixed(3)}  [${c.min} - ${c.max}]`);
console.log(`${((performance.now() - t0) / 1000).toFixed(1)} s`);
if (res.some((c) => !c.ok)) process.exit(1);
