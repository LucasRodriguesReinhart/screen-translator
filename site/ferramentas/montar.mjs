// Monta o site: node site/ferramentas/montar.mjs PASTA [versao.json]
// Copia site/, poe a versao, o tamanho e o endereco dos downloads, e faz as paginas de termos e privacidade a partir de dados/*.md,
// os mesmos textos que os aplicativos mostram. O segundo arquivo e o versao.json da ultima publicacao, quando ja existe uma.
import { cpSync, existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const read = path => readFileSync(join(root, path), 'utf8');
const [target, published] = process.argv.slice(2);
if (!target) { console.error('Uso: node site/ferramentas/montar.mjs PASTA [versao.json]'); process.exit(1); }
const out = resolve(target);
if (existsSync(out) && !existsSync(join(out, 'estilo.css'))) { console.error(`${out} existe e nao parece um site montado antes; escolha outra pasta.`); process.exit(1); }

const repository = 'https://github.com/' + (process.env.GITHUB_REPOSITORY || 'LucasRodriguesReinhart/screen-translator');
const [owner, name] = repository.split('/').slice(-2);
const address = process.env.SITE_ENDERECO || `https://${owner.toLowerCase()}.github.io/${name}/`;
const versions = JSON.parse(published && existsSync(published) ? readFileSync(published, 'utf8') : read('site/versao.json'));
const { computador, celular, celularOutro } = versions;

const link = file => `${repository}/releases/latest/download/${file}`;
const size = bytes => `${Math.round(bytes / 1e6)} MB`;
const escape = text => text.replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]);
const sums = [computador, celular, celularOutro].filter(f => f.sha256);
const values = {
  ENDERECO: address, REPOSITORIO: repository, ANO: new Date().getFullYear(),
  LN: read('src/TelaTradutor.App/Brand/Logo.cs').match(/Name = Frozen\("([^"]+)"/)[1],
  CELULAR_LINK: link(celular.arquivo), CELULAR_VERSAO: celular.versao, CELULAR_TAMANHO: size(celular.bytes),
  CELULAR_OUTRO_LINK: link(celularOutro.arquivo), CELULAR_OUTRO_TAMANHO: size(celularOutro.bytes),
  COMPUTADOR_LINK: link(computador.arquivo), COMPUTADOR_VERSAO: computador.versao, COMPUTADOR_TAMANHO: size(computador.bytes),
  SOMAS: sums.length ? `Se quiser conferir o arquivo, estas são as somas SHA-256: ${sums.map(f => `${f.arquivo} <code>${escape(f.sha256)}</code>`).join('; ')}.` : '',
};
const fill = (html, more = {}) => html.replace(/\{\{(\w+)\}\}/g, (_, key) => {
  const value = more[key] ?? values[key];
  if (value === undefined) throw new Error('Falta o valor de ' + key);
  return value;
});

/** O pouco de Markdown que os termos usam: titulos, listas e negrito. */
function markdown(text) {
  const inline = s => escape(s).replace(/\*\*(.+?)\*\*/g, '<b>$1</b>').replace(/\bgithub\.com\/[\w./-]*[\w/]/g, u => `<a href="https://${u}">${u}</a>`);
  return text.trim().split(/\n\s*\n/).map(block => {
    const title = block.match(/^(#+) (.+)$/);
    if (title) return `<h${title[1].length}>${inline(title[2])}</h${title[1].length}>`;
    if (block.startsWith('- ')) return `<ul>${block.split('\n').map(l => `<li>${inline(l.slice(2))}</li>`).join('')}</ul>`;
    return `<p>${inline(block.replace(/\n/g, ' '))}</p>`;
  }).join('\n');
}

rmSync(out, { recursive: true, force: true });
mkdirSync(out, { recursive: true });
for (const part of ['estilo.css', 'site.js', 'img', 'fontes']) cpSync(join(root, 'site', part), join(out, part), { recursive: true });
writeFileSync(join(out, 'index.html'), fill(read('site/index.html')));
for (const page of ['termos', 'privacidade']) {
  const text = read(`dados/${page}.md`).replace(/\r/g, '');
  writeFileSync(join(out, `${page}.html`), fill(read('site/regras.html'), { TITULO: text.match(/^# (.+)$/m)[1], ARQUIVO: `${page}.html`, TEXTO: markdown(text) }));
}
writeFileSync(join(out, 'robots.txt'), `User-agent: *\nAllow: /\nSitemap: ${address}sitemap.xml\n`);
writeFileSync(join(out, 'sitemap.xml'), `<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">${['', 'termos.html', 'privacidade.html'].map(p => `<url><loc>${address}${p}</loc></url>`).join('')}</urlset>\n`);
console.log(`Site em ${out}: computador ${computador.versao}, celular ${celular.versao}`);
