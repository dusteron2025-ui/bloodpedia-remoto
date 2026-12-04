// Monta web/itens.json com nome, tipo e ícone (base64) dos itens que costumam ir na barra de atalhos:
// usáveis (poções, elixires: categoria U), ferramentas (6), anéis (R), e os supplies do analyzer;
// e anéis esquerdos (N) e amuletos (A), para o equipamento do Overlay.
// Fonte: dados e ícones do Analyzer Bloodpedia (hunt-analyzer/app).
// Uso: node pacote-itens.js "<pasta hunt-analyzer\app>"
const fs = require("fs"), path = require("path");
const APP = process.argv[2] || path.join(__dirname, "..", "..", "hunt-analyzer", "app");
const supplies = new Set(JSON.parse(fs.readFileSync(path.join(APP, "dados", "supplies.json"))));
const out = {};
for (const l of fs.readFileSync(path.join(APP, "dados", "itens.tsv"), "utf8").split(/\r?\n/)) {
  const [nome, id, cat] = l.split("\t"); if (!id) continue;
  const tipo = /^(Poção|Elixir)/.test(nome) ? "pocao" : cat === "6" ? "ferramenta" : cat === "U" || cat === "R" || supplies.has(nome) ? "item" : cat === "A" || cat === "N" ? "equip" : null;
  if (!tipo) continue;
  const ic = path.join(APP, "icones", "itens", id + ".png");
  out[id] = { nome, tipo, icone: fs.existsSync(ic) ? fs.readFileSync(ic).toString("base64") : "" };
}
fs.writeFileSync(path.join(__dirname, "..", "web", "itens.json"), JSON.stringify(out));
const v = Object.values(out);
console.log("itens:", v.length, "· poções", v.filter((x) => x.tipo === "pocao").length, "· ferramentas", v.filter((x) => x.tipo === "ferramenta").length, "·", (fs.statSync(path.join(__dirname, "..", "web", "itens.json")).size / 1024).toFixed(0), "KB");
