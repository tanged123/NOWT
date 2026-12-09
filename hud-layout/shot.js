const { chromium } = require('playwright');
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ deviceScaleFactor: 2 });
  for (const [src, out] of process.argv.slice(2).reduce((a, v, i, arr) => (i % 2 ? a : a.concat([[v, arr[i + 1]]])), [])) {
    await p.goto('file://' + src); const el = await p.$('body');
    await el.screenshot({ path: out });
  }
  await b.close();
})();
