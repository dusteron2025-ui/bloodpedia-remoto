// Gera web/efeitos.json (nome, descrição e ícone de cada efeito/buff) a partir da pasta "Efeitos do jogo"
// (_lista-efeitos.csv + "<id> - <nome>.png"). O arquivo gerado fica fora do git.
// Uso: node ferramentas/efeitos.js "<pasta Efeitos do jogo>"
const fs = require("fs"), path = require("path");
const pasta = process.argv[2];
if (!pasta) { console.error('uso: node ferramentas/efeitos.js "<pasta Efeitos do jogo>"'); process.exit(1); }
const linhas = fs.readFileSync(path.join(pasta, "_lista-efeitos.csv"), "utf8").replace(/^﻿/, "").split(/\r?\n/).filter(Boolean);
const cab = linhas.shift().split(";");
const col = n => cab.indexOf(n);
const saida = {};
for (const l of linhas) {
  const c = l.split(";"), id = parseInt(c[col("Id")], 10); if (!id) continue;
  const img = path.join(pasta, c[col("Imagem")] || "");
  saida[id] = { nome: c[col("Efeito")], descricao: c[col("Descrição")] || "", icone: fs.existsSync(img) && /\.png$/i.test(img) ? fs.readFileSync(img).toString("base64") : "" };
}
fs.writeFileSync(path.join(__dirname, "..", "web", "efeitos.json"), JSON.stringify(saida));
console.log(Object.keys(saida).length + " efeitos ->", "web/efeitos.json");
