// Desenha o cartao que aparece quando alguem manda o link do site (img/cartao.jpg) e o icone da tela inicial (img/icone-180.png).
import { chromium } from 'playwright';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const site = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const data = (file, type) => `data:${type};base64,${readFileSync(`${site}/${file}`).toString('base64')}`;
const icon = data('img/icone.svg', 'image/svg+xml');
const browser = await chromium.launch(), page = await browser.newPage({ viewport: { width: 1200, height: 630 } });
const ready = () => page.evaluate(() => Promise.all([document.fonts.ready, ...[...document.images].map(i => i.decode())]));

await page.setContent(`<style>
@font-face{font-family:Inter;src:url(${data('fontes/inter.woff2', 'font/woff2')});font-weight:100 900}
*{box-sizing:border-box}
body{margin:0;height:630px;overflow:hidden;background:#fff;font-family:Inter;position:relative}
div{position:absolute;left:64px;top:150px;width:520px}
div img{width:92px;display:block;margin-bottom:30px}
h1{font-size:82px;line-height:1;letter-spacing:-.045em;font-weight:690;margin:0 0 22px;color:#0B0B0F}
p{font-size:31px;letter-spacing:-.02em;margin:0;color:#5C5C66}
section{position:absolute;left:610px;top:88px;width:900px;border:15px solid #0b0b0e;border-radius:28px;overflow:hidden;box-shadow:0 40px 80px -20px rgba(6,19,63,.45)}
section img{display:block;width:106%}
</style><div><img src="${icon}"><h1>Leia o mundo em português.</h1><p>Grátis para Android e Windows</p></div>
<section><img src="${data('img/quadrinho-pc-portugues.webp', 'image/webp')}"></section>`);
await ready();
await page.screenshot({ path: `${site}/img/cartao.jpg`, type: 'jpeg', quality: 88 });

await page.setViewportSize({ width: 180, height: 180 });
await page.setContent(`<style>body{margin:0;background:#0A4FD8}img{display:block;width:180px}</style><img src="${icon}">`);
await ready();
await page.screenshot({ path: `${site}/img/icone-180.png` });
await browser.close();
