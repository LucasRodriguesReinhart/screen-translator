// Gera src/TelaTradutor.App/app.ico a partir dos dois SVGs desta pasta: node tools/icone/gerar.js (precisa do Playwright).
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
(async () => {
  const browser = await chromium.launch(), images = [];
  for (const size of sizes) {
    const page = await browser.newPage({ viewport: { width: size, height: size }, deviceScaleFactor: 1 });
    const svg = fs.readFileSync(path.join(__dirname, size <= 24 ? 'icone-pequeno.svg' : 'icone.svg'), 'utf8');
    await page.setContent(`<style>*{margin:0}svg{display:block;width:${size}px;height:${size}px}</style>` + svg);
    images.push(await page.screenshot({ omitBackground: true }));
    await page.close();
  }
  await browser.close();
  // ICO com PNG dentro: cabecalho, uma entrada de 16 bytes por tamanho e as imagens em seguida.
  const head = Buffer.alloc(6 + 16 * sizes.length);
  head.writeUInt16LE(1, 2); head.writeUInt16LE(sizes.length, 4);
  let at = head.length;
  sizes.forEach((size, i) => {
    const entry = 6 + 16 * i;
    head[entry] = head[entry + 1] = size & 255;
    head.writeUInt16LE(1, entry + 4); head.writeUInt16LE(32, entry + 6);
    head.writeUInt32LE(images[i].length, entry + 8); head.writeUInt32LE(at, entry + 12);
    at += images[i].length;
  });
  fs.writeFileSync(path.join(__dirname, '../../src/TelaTradutor.App/app.ico'), Buffer.concat([head, ...images]));
})();
