// Lista classes do client.exe (RTTI do MSVC, 32 bits) e o RVA da vtable de cada uma.
// Serve para achar de novo os endereços da memória quando o jogo atualiza.
// Uso: node ferramentas/rtti.js "<pasta do jogo>\client.exe" [filtro-regex]
const fs = require("fs");
const [arq, filtro] = process.argv.slice(2);
if (!arq) { console.error("uso: node rtti.js client.exe [filtro]"); process.exit(1); }
const b = fs.readFileSync(arq);
const pe = b.readUInt32LE(0x3c), nsec = b.readUInt16LE(pe + 6), opt = pe + 24;
const imageBase = b.readUInt32LE(opt + 28);
const secs = [];
for (let i = 0, s = opt + b.readUInt16LE(pe + 20); i < nsec; i++, s += 40)
  secs.push({ nome: b.toString("latin1", s, s + 8).replace(/\0.*/, ""), va: b.readUInt32LE(s + 12), tam: b.readUInt32LE(s + 16), raw: b.readUInt32LE(s + 20) });
const rva2off = r => { for (const s of secs) if (r >= s.va && r < s.va + s.tam) return r - s.va + s.raw; return -1; };
const off2rva = o => { for (const s of secs) if (o >= s.raw && o < s.raw + s.tam) return o - s.raw + s.va; return -1; };

// descritores de tipo: [vtable de type_info][spare][".?AV...@@"]
const re = filtro ? new RegExp(filtro, "i") : null;
const tipos = new Map(); // VA do descritor -> nome
const txt = b.toString("latin1");
for (let i = txt.indexOf(".?A"); i >= 0; i = txt.indexOf(".?A", i + 3)) {
  const fim = txt.indexOf("\0", i); if (fim < 0 || fim - i > 400) continue;
  const nome = txt.slice(i, fim); if (re && !re.test(nome)) continue;
  const rva = off2rva(i - 8); if (rva >= 0) tipos.set(imageBase + rva, nome);
}
// localizadores (COL): [assinatura 0][offset][cdOffset][descritor][hierarquia]; a vtable vem logo depois de um ponteiro para o COL
const cols = new Map(); // VA do COL -> nome
for (let o = 0; o + 20 <= b.length; o += 4) {
  if (b.readUInt32LE(o) !== 0 || b.readUInt32LE(o + 4) !== 0) continue;
  const n = tipos.get(b.readUInt32LE(o + 12)); if (!n) continue;
  const rva = off2rva(o); if (rva >= 0) cols.set(imageBase + rva, n);
}
const saida = [];
for (let o = 0; o + 4 <= b.length; o += 4) {
  const n = cols.get(b.readUInt32LE(o)); if (!n) continue;
  const rva = off2rva(o + 4); if (rva >= 0) saida.push(["0x" + rva.toString(16).toUpperCase(), n]);
}
saida.sort((a, c) => a[1].localeCompare(c[1]));
for (const [r, n] of saida) console.log(r.padEnd(10), n);
