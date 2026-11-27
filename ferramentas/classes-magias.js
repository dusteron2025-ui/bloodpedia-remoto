// Acrescenta a classe de cada magia em web/magias.json, pelos dados da Wiki (tabela Magias, campo Classes).
// Uso: node ferramentas/classes-magias.js "<pasta da wiki>/data/raw/cargo/Magias.json"
const fs = require("fs"), path = require("path");
const arq = path.join(__dirname, "..", "web", "magias.json");
const mg = JSON.parse(fs.readFileSync(arq, "utf8")), wiki = JSON.parse(fs.readFileSync(process.argv[2], "utf8")).rows;
const norm = (s) => String(s).normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, " ").trim();
const cls = new Map(wiki.map((r) => [norm(r.Name || r.page), String(r.Classes || "").split(/\s*,\s*/).filter(Boolean)]));
let ok = 0; const sem = [];
for (const [id, m] of Object.entries(mg)) { const c = cls.get(norm(m.nome)); if (c && c.length) { m.classes = c; ok++; } else { delete m.classes; sem.push(id + " " + m.nome); } }
fs.writeFileSync(arq, JSON.stringify(mg));
console.log("com classe:", ok, "sem:", sem.length); console.log(sem.join(" | "));
