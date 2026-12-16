import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { simModel } from "./model.mjs";
import { steps } from "./story.mjs";
const reference = JSON.parse(readFileSync(new URL("./cases.json",import.meta.url)));
const solve = Function("return "+steps.at(-1).tryOut.checkSrc)();
for (const {join,customerId,rows} of reference.cases) {
  test(join+" / ordre 13 → "+customerId, () => {
    const sim=simModel({owner:customerId ?? 0},join.toLowerCase());
    assert.deepEqual(sim.rows.map(r=>[r.customer,r.order]),rows);
    assert.equal(sim.total,rows.length);
    assert.equal(sim.pairs,rows.filter(r=>!r.includes(null)).length);
    assert.equal(sim.missing,rows.length-sim.pairs);
    assert.ok(sim.runnable.includes("(13, "+(customerId ?? "NULL")+")"));
    assert.ok(sim.runnable.endsWith(sim.sql));
    assert.equal(solve(sim),join==="FULL" && customerId===3);
  });
}
