// Lê gamedata/bloodstone.spe (magias) e gera web/magias.json: { id: { nome, icone, niveis: [{ recargaMs, nivelMin }] } }
// Formato (big-endian): [u32 versão][u32 quantidade], e por magia:
//   [u32 id][u32 msg nome][u32 msg descrição] + cabeçalho de 17 bytes (ícone = u16 em +9, nº de níveis = u32 em +13)
//   + 28 bytes por nível: [u32 ?][u32 msg][u8][u16][u16][u32][u32 recarga em ms][u16 nível mínimo][5 bytes]
// Uso: node ler-magias.js "<pasta do jogo>"
const fs = require("fs"), path = require("path"), zlib = require("zlib");
const JOGO = process.argv[2];
const d = fs.readFileSync(path.join(JOGO, "gamedata", "bloodstone.spe"));
const msgRaw = fs.readFileSync(path.join(JOGO, "gamedata", "bloodstone.msg"));
let z = 0; while (!(msgRaw[z] === 0x78 && [1, 0x9c, 0xda].includes(msgRaw[z + 1]))) z++;
const msgs = new Map();
for (const blk of zlib.inflateSync(msgRaw.subarray(z)).toString("utf8").split(/\n\s*\n/)) {
  const l = blk.split("\n"); const id = +l[0].trim(); if (!Number.isInteger(id) || l.length < 2) continue;
  msgs.set(id, (l.slice(1).find((x) => x.length) || "").trim());
}
const n = d.readUInt32BE(4); let p = 8; const out = {};
for (let k = 0; k < n && p + 29 <= d.length; k++) {
  const id = d.readUInt32BE(p), nome = msgs.get(d.readUInt32BE(p + 4)) || "Magia " + id;
  const icone = d.readUInt16BE(p + 12 + 9), niv = d.readUInt32BE(p + 12 + 13);
  if (niv < 1 || niv > 20) { console.error("formato inesperado na magia", id, "posição", p); break; }
  const niveis = [];
  for (let j = 0; j < niv; j++) { const b = p + 29 + j * 28; niveis.push({ recargaMs: d.readUInt32BE(b + 17), nivelMin: d.readUInt16BE(b + 21) }); }
  out[id] = { nome, icone, niveis };
  p += 29 + niv * 28;
}
fs.writeFileSync(path.join(__dirname, "..", "web", "magias.json"), JSON.stringify(out));
console.log(Object.keys(out).length, "magias de", n, "· fim em", p, "de", d.length);
for (const id of [1, 468, 207, 87, 122, 118, 112, 90, 115, 114, 110, 4, 11]) { const m = out[id]; console.log(id, m ? `${m.nome} · ícone ${m.icone} · recarga ${m.niveis.map((x) => x.recargaMs / 1000 + "s").join("/")}` : "?"); }
