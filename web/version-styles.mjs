import { readFile, writeFile } from 'node:fs/promises';

// Blazor publishes the scoped bundle under a stable file name on nginx.
// Use the same revision as release.json so a change to any component also
// changes the URL requested by browsers that still have an older worker.
const [input, releaseFile, output] = process.argv.slice(2);
const { revision } = JSON.parse(await readFile(releaseFile, 'utf8'));
if (typeof revision !== 'string' || !/^[a-f0-9]{64}$/.test(revision)) {
  throw new Error('Invalid web release revision.');
}

const html = await readFile(input, 'utf8');
const href = /href="Mercantec\.Tech\.Web\.styles\.css(?:\?v=[\w.-]+)?"/g;
if (html.match(href)?.length !== 1) {
  throw new Error('Expected exactly one Blazor component stylesheet in index.html.');
}
await writeFile(output, html.replace(href, `href="Mercantec.Tech.Web.styles.css?v=${revision}"`));
