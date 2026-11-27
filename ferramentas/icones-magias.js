// Extrai do gamedata/bloodstone.oi os ícones das magias para web/icones-magias.json ({icone: png base64}).
// .oi (ícone N = imagem N-1) = [u32 versão][u32 quantidade] + quantidade × u32 posição; em cada posição: [u32 tamanho][u16 larg][u16 alt] + PNG.
// Uso: node icones-magias.js "<pasta do jogo>"
const fs = require("fs"), path = require("path");
const d = fs.readFileSync(path.join(process.argv[2], "gamedata", "bloodstone.oi"));
const n = d.readUInt32BE(4);
const png = (k) => { const p = d.readUInt32BE(8 + k * 4); return d.subarray(p + 8, p + 8 + d.readUInt32BE(p)); };
const magias = JSON.parse(fs.readFileSync(path.join(__dirname, "..", "web", "magias.json")));
const out = {}; const falta = [];
for (const [id, m] of Object.entries(magias)) {
  if (!m.icone || m.icone > n) { falta.push(id); continue; }
  const b = png(m.icone - 1); if (b.readUInt32BE(0) !== 0x89504e47) { falta.push(id); continue; }
  out[m.icone] = b.toString("base64");
}
fs.writeFileSync(path.join(__dirname, "..", "web", "icones-magias.json"), JSON.stringify(out));
console.log("ícones:", Object.keys(out).length, "· magias sem ícone:", falta.join(" ") || "nenhuma", "·", (fs.statSync(path.join(__dirname, "..", "web", "icones-magias.json")).size / 1024).toFixed(0), "KB");
