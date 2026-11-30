// Ferramenta de buffs do Bloodpedia Overlay.
//   - O app aprende sozinho cada efeito que aparece no personagem (ao usar uma magia de buff, por exemplo):
//     grava o id, o ícone que acha certo (o da lista com o mesmo número) e a duração vista.
//   - Aqui a pessoa confere: troca o ícone pelo correto (a descrição da lista ajuda), e marca se é buff (aparece)
//     ou status (fica escondido, como "área segura"). Nada muda até tocar em Salvar.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows.Forms;

namespace BloodpediaRemoto
{
    /** o que a pessoa configurou para um efeito do jogo (pelo id que o jogo usa) */
    class EfeitoCfg
    {
        public int id;
        public int icone = -1;          // número do ícone na lista "Efeitos do jogo" (-1 = nenhum)
        public bool mostrar = true;     // buff (aparece no overlay) ou status (escondido)
        public long duracao;            // maior duração vista, em ms (0 = sem tempo)
        public bool conferido;          // a pessoa já conferiu e salvou
        public string classe = "";      // classe em que foi configurado ("" = sem classe)
        public EfeitoCfg Copia() { return (EfeitoCfg)MemberwiseClone(); }
    }

    static class Efeitos
    {
        // efeitos que são estado do personagem e não buff (na lista do jogo): batalha PvE/PvP e área segura
        static readonly int[] STATUS = { 54, 55, 56 };
        public static readonly string[] CLASSES = { "Arqueiro", "Bárbaro", "Cavaleiro", "Mago", "Xamã" };

        /** palpite para um efeito visto pela primeira vez */
        public static EfeitoCfg Palpite(int id, long total)
        {
            bool temIcone = Dados.IconeEfeito(id) != null;
            return new EfeitoCfg { id = id, icone = temIcone ? id : -1, duracao = total, mostrar = total > 0 && temIcone && !STATUS.Contains(id) };
        }
        public static string Duracao(long ms)
        {
            if (ms <= 0) return "sem tempo";
            long s = ms / 1000;
            if (s < 60) return s + "s";
            if (s < 3600) return s % 60 == 0 ? (s / 60) + "m" : (s / 60) + "m " + (s % 60) + "s";
            return (s / 3600) + "h" + (s % 3600 / 60 > 0 ? " " + (s % 3600 / 60) + "m" : "");
        }
    }

    class JanelaBuffs : FormEscuro
    {
        readonly Aplicativo app;
        List<EfeitoCfg> copia;           // o que está sendo editado (só vale ao salvar)
        EfeitoCfg atual;
        readonly Cartoes lista = new Cartoes();
        readonly Grade icones = new Grade();
        readonly Seg segMostrar = new Seg { Opcoes = new[] { "Buff · mostrar", "Status · esconder" } };
        readonly Rotulo nome = new Rotulo { Fonte = Tema.Titulo }, desc = new Rotulo { Cor = Tema.Mudo, Quebra = true }, info = new Rotulo { Cor = Tema.Mudo, Fonte = Tema.Pequena };
        readonly Rotulo vazio = new Rotulo { Cor = Tema.Mudo, Quebra = true };
        readonly IconeGrande grande = new IconeGrande();
        readonly Botao btSalvar = new Botao { Text = "Salvar", Estilo = Botao.Tipo.Pri }, btRemover = new Botao { Text = "Tirar da lista", Estilo = Botao.Tipo.Perigo };
        readonly List<Control> detalhe = new List<Control>();
        readonly Chips chipsClasse = new Chips();
        string classe = "";              // lista de qual classe está na tela ("" = todas)
        IEnumerable<EfeitoCfg> Visiveis() { return copia.Where(x => classe == "" || x.classe == classe); }
        readonly TextBox busca = new TextBox { BorderStyle = BorderStyle.None, BackColor = Tema.Painel2, ForeColor = Tema.Texto, Font = new Font("Segoe UI", 10f) };
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        /** texto sem acento e em minúsculas, para a busca */
        static string Simples(string t)
        {
            var sb = new StringBuilder();
            foreach (var ch in (t ?? "").Normalize(NormalizationForm.FormD))
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }

        /** grade de ícones filtrada pela busca (o escolhido aparece sempre primeiro) */
        void GradeIcones()
        {
            if (atual == null) return;
            var f = Simples(busca.Text.Trim());
            var l = new List<Grade.Item>();
            foreach (var id in Dados.IdsEfeitos().OrderBy(x => x == atual.icone ? 0 : 1))
            {
                if (f != "" && id != atual.icone && !Simples(Dados.NomeEfeito(id)).Contains(f) && !Simples(Dados.DescricaoEfeito(id)).Contains(f) && id.ToString() != f) continue;
                l.Add(new Grade.Item { nome = Dados.NomeEfeito(id), icone = Dados.IconeEfeito(id), tecla = id.ToString(), on = id == atual.icone, dado = id });
            }
            icones.Vazio = "Nenhum ícone com \"" + busca.Text.Trim() + "\".";
            icones.Definir(l);
        }
        bool mudou;

        public JanelaBuffs(Aplicativo app)
        {
            this.app = app;
            Text = "Buffs · Bloodpedia Overlay"; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(880, 620);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            copia = app.cfg.efeitos.Select(e => e.Copia()).ToList();
            classe = !string.IsNullOrEmpty(app.cfg.classeBuffs) ? app.cfg.classeBuffs : (app.ClasseAtual() != "" ? app.ClasseAtual() : Efeitos.CLASSES[0]);
            if (classe == "*") classe = "";
            // buffs configurados antes das listas por classe: vão para a classe atual (só vale ao salvar)
            if (classe != "") foreach (var e in copia.Where(x => x.classe == "")) { e.classe = classe; mudou = true; }

            var titulo = new Rotulo { Text = "Buffs", Fonte = Tema.Titulo, Bounds = new Rectangle(24, 14, 400, 30) };
            var sub = new Rotulo { Text = "Escolha a classe e use uma magia de buff no jogo: quando o buff começa, ele entra na lista dessa classe. Confira e salve.", Cor = Tema.Mudo, Bounds = new Rectangle(24, 42, 780, 20) };
            var fechar = new Botao { Text = "✕", Estilo = Botao.Tipo.Icone, Bounds = new Rectangle(ClientSize.Width - 52, 16, 36, 36) };
            fechar.Click += (a, b) => Close();
            Tema.Arrastavel(this, this); Tema.Arrastavel(titulo, this); Tema.Arrastavel(sub, this);

            var secLista = new Secao { Text = "Buffs da classe", Bounds = new Rectangle(24, 88, 300, 18) };
            chipsClasse.Bounds = new Rectangle(24, 112, 306, 32);
            var lc = Efeitos.CLASSES.Select(c => new Chips.Item { texto = c, dado = c }).ToList();
            lc.Add(new Chips.Item { texto = "Todas", dado = "" });
            chipsClasse.Definir(lc, lc.FindIndex(x => (string)x.dado == classe));
            chipsClasse.Escolheu += (a, b) =>
            {
                classe = (string)chipsClasse.Itens[chipsClasse.Selecionado].dado;
                app.cfg.classeBuffs = classe == "" ? "*" : classe; app.Salvar();
                atual = Ordenados().FirstOrDefault(); Lista(); Mostrar();
            };
            lista.Bounds = new Rectangle(24, 154, 306, 390);
            var btExportar = new Botao { Text = "Exportar lista", Bounds = new Rectangle(24, 560, 146, 42) };
            var btZerar = new Botao { Text = "Zerar lista", Estilo = Botao.Tipo.Perigo, Bounds = new Rectangle(178, 560, 146, 42) };
            btZerar.Click += (a, b) =>
            {
                if (!Visiveis().Any()) return;
                if (!Tema.Confirmar(this, "Zerar a lista", (classe == "" ? "Os buffs de todas as classes saem da lista." : "Os buffs de " + classe + " saem da lista.")
                    + " Depois, cada buff que você usar no jogo entra de novo para você configurar. Só vale ao salvar.", "Zerar", true)) return;
                copia.RemoveAll(x => classe == "" || x.classe == classe); atual = null; mudou = true; Lista(); Mostrar();
            };
            btExportar.Click += (a, b) => Exportar();
            vazio.Bounds = new Rectangle(370, 120, 480, 80);
            vazio.Text = "Lista vazia. Use uma magia de buff no jogo: assim que o buff começar, ele aparece na lista ao lado para você conferir o ícone e marcar se mostra. Depois use o próximo, e assim por diante.";

            grande.Bounds = new Rectangle(356, 88, 64, 64);
            nome.Bounds = new Rectangle(434, 88, 420, 30);
            info.Bounds = new Rectangle(434, 118, 420, 20);
            desc.Bounds = new Rectangle(356, 160, 500, 40);
            var secMostrar = new Secao { Text = "No overlay", Bounds = new Rectangle(356, 210, 300, 18) };
            segMostrar.Bounds = new Rectangle(356, 232, 500, 42);
            var secIcone = new Secao { Text = "Ícone correto · toque no certo", Bounds = new Rectangle(356, 292, 240, 18) };
            // busca pelo nome (ou pela descrição), sem ligar para acentos
            var moldura = new Moldura { Bounds = new Rectangle(600, 282, 262, 36) };
            busca.Bounds = new Rectangle(34, 9, 220, 20);
            moldura.Controls.Add(busca);
            moldura.Paint += (a, e) =>
            {
                Tema.Preparar(e.Graphics);
                using (var c = new Pen(Tema.Mudo, 1.8f)) { e.Graphics.DrawEllipse(c, 12, 10, 12, 12); e.Graphics.DrawLine(c, 22, 20, 27, 25); }
            };
            busca.TextChanged += (a, b) => GradeIcones();
            busca.HandleCreated += (a, b) => SendMessage(busca.Handle, 0x1501, (IntPtr)1, "Buscar pelo nome…");
            icones.Bounds = new Rectangle(356, 326, 506, 218);
            btRemover.Bounds = new Rectangle(356, 560, 160, 42);
            var btCancelar = new Botao { Text = "Fechar", Bounds = new Rectangle(560, 560, 140, 42) };
            btSalvar.Bounds = new Rectangle(712, 560, 150, 42);
            btCancelar.Click += (a, b) => Close();
            btSalvar.Click += (a, b) => Salvar();

            detalhe.AddRange(new Control[] { grande, nome, info, desc, secMostrar, segMostrar, secIcone, moldura, icones, btRemover });
            Controls.AddRange(new Control[] { titulo, sub, fechar, secLista, chipsClasse, lista, vazio, btCancelar, btSalvar, btExportar, btZerar });
            Controls.AddRange(detalhe.ToArray());

            lista.Escolheu += (a, b) => { atual = (EfeitoCfg)lista.Itens[lista.Selecionado].dado; Mostrar(); };
            segMostrar.Mudou += (a, b) => { if (atual == null) return; atual.mostrar = segMostrar.Indice == 0; Marcar(); Lista(); };
            icones.Alternou += (a, i) =>
            {
                if (atual == null) return;
                atual.icone = (int)icones.Itens[i].dado; Marcar();
                foreach (var it in icones.Itens) it.on = (int)it.dado == atual.icone;
                icones.Invalidate(); Lista(); Mostrar();
            };
            btRemover.Click += (a, b) =>
            {
                if (atual == null) return;
                copia.Remove(atual); atual = null; mudou = true; Lista(); Mostrar();
            };
            FormClosing += (a, e) =>
            {
                if (mudou && !Tema.Confirmar(this, "Sair sem salvar?", "As mudanças nos buffs não foram salvas.", "Sair sem salvar", true)) e.Cancel = true;
            };

            // um efeito que COMEÇA no jogo (ao usar o buff) entra na lista; o tempo dos ativos corre
            Action<int, long> comecou = (id, total) =>
            {
                // entra na lista da classe escolhida (em "Todas", na classe da barra do jogo)
                string cl = classe != "" ? classe : app.ClasseAtual();
                var c = copia.FirstOrDefault(x => x.id == id && x.classe == cl);
                if (c == null)
                {
                    var outro = copia.FirstOrDefault(x => x.id == id) ?? app.cfg.efeitos.FirstOrDefault(x => x.id == id); // já configurado em outra classe: aproveita o ícone
                    c = outro != null ? outro.Copia() : Efeitos.Palpite(id, total);
                    c.classe = cl; c.duracao = total; c.conferido = outro != null && outro.conferido; // a duração é a desta classe, nunca a da outra
                    copia.Add(c); atual = c; mudou = true; Lista(); Mostrar();
                }
                else if (total > 0 && c.duracao != total) { c.duracao = total; mudou = true; Lista(); if (c == atual) Info(); }
            };
            app.EfeitoComecou += comecou;
            var t = new System.Windows.Forms.Timer { Interval = 1000 };
            t.Tick += (a, b) =>
            {
                foreach (var e in Leitor.efeitos)
                {
                    string cl = classe != "" ? classe : app.ClasseAtual(); long total = e.fim > 0 ? e.total : 0;
                    var c = copia.FirstOrDefault(x => x.id == e.id && x.classe == cl);
                    if (c != null && c.duracao == 0 && total > 0) { c.duracao = total; mudou = true; }
                }
                Lista(); if (atual != null) Info();
            };
            t.Start(); FormClosed += (a, b) => { t.Dispose(); app.EfeitoComecou -= comecou; };

            atual = Ordenados().FirstOrDefault();
            Lista(); Mostrar();
            Shown += (a, b) => chipsClasse.Definir(chipsClasse.Itens, chipsClasse.Selecionado); // rola até a classe escolhida
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Tema.Linha)) { e.Graphics.DrawLine(p, 0, 72, Width, 72); e.Graphics.DrawLine(p, 340, 88, 340, Height - 16); }
        }

        void Marcar() { mudou = true; if (atual != null) atual.conferido = true; }

        // ativos agora primeiro; depois os buffs; depois os status
        IEnumerable<EfeitoCfg> Ordenados()
        {
            var ativos = Leitor.efeitos;
            return Visiveis().OrderBy(x => ativos.Any(e => e.id == x.id) ? 0 : 1).ThenBy(x => x.mostrar ? 0 : 1).ThenBy(x => x.id);
        }

        string Nome(EfeitoCfg e) { return e.icone >= 0 ? Dados.NomeEfeito(e.icone) : "Efeito " + e.id; }

        void Lista()
        {
            var l = new List<Cartoes.Item>(); int sel = -1;
            var ativos = Leitor.efeitos; long agora = Leitor.Agora;
            foreach (var e in Ordenados())
            {
                var at = ativos.FirstOrDefault(x => x.id == e.id);
                string agoraTxt = at == null ? "" : " · ativo" + (at.fim > 0 ? " " + Tempo.Curto(at.fim - agora) : "");
                var it = new Cartoes.Item { titulo = Nome(e), sub = (classe == "" ? (e.classe == "" ? "Sem classe" : e.classe) + " · " : "") + (e.mostrar ? "Buff" : "Status") + " · " + Efeitos.Duracao(e.duracao) + agoraTxt + (e.conferido ? "" : " · confira"), dado = e };
                it.icones.Add(e.icone >= 0 ? Dados.IconeEfeito(e.icone) : null);
                if (e == atual) sel = l.Count;
                l.Add(it);
            }
            lista.Definir(l, sel);
        }

        void Info()
        {
            var at = Leitor.efeitos.FirstOrDefault(x => x.id == atual.id);
            info.Text = (atual.classe != "" ? atual.classe + "  ·  " : "") + "Número no jogo: " + atual.id + "  ·  duração vista: " + Efeitos.Duracao(atual.duracao)
                + (at != null ? "  ·  ativo agora" + (at.fim > 0 ? ", falta " + Tempo.Curto(at.fim - Leitor.Agora) : "") : "");
            info.Invalidate();
        }

        void Mostrar()
        {
            bool tem = atual != null;
            foreach (var c in detalhe) c.Visible = tem;
            vazio.Visible = !Visiveis().Any();
            vazio.Text = (classe == "" ? "Nenhum buff configurado ainda." : "Nenhum buff de " + classe + " ainda.")
                + " Use uma magia de buff no jogo: assim que o buff começar, ele aparece na lista ao lado para você conferir o ícone e marcar se mostra. Depois use o próximo, e assim por diante.";
            vazio.Invalidate();
            if (!tem) return;
            grande.Imagem = atual.icone >= 0 ? Dados.IconeEfeito(atual.icone) : null; grande.Invalidate();
            nome.Text = Nome(atual); nome.Invalidate();
            desc.Text = atual.icone >= 0 ? Dados.DescricaoEfeito(atual.icone) : "Sem ícone escolhido. Toque no ícone certo abaixo; a descrição da lista aparece aqui para ajudar.";
            desc.Invalidate();
            segMostrar.Indice = atual.mostrar ? 0 : 1;
            Info();
            GradeIcones();
        }

/** exporta para uma pasta: um CSV por classe, um com todas as classes e os ícones (formato da _lista-efeitos.csv) */
        void Exportar()
        {
            if (copia.Count == 0) { Tema.Confirmar(this, "Nada para exportar", "Use suas magias de buff no jogo para os efeitos aparecerem na lista.", "Ok", false); return; }
            try
            {
                var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Bloodpedia Overlay", "buffs " + DateTime.Now.ToString("yyyy-MM-dd HH-mm"));
                Directory.CreateDirectory(pasta);
                Func<string, string> campo = x => (x ?? "").Replace(";", ",").Replace("\r", " ").Replace("\n", " ");
                Func<EfeitoCfg, string> imagem = e =>
                {
                    if (e.icone < 0) return "";
                    var png = Dados.PngEfeito(e.icone); if (png == null) return "";
                    var nomeArq = e.icone.ToString("000") + " - " + string.Concat(Dados.NomeEfeito(e.icone).Split(Path.GetInvalidFileNameChars())) + ".png";
                    var arq = Path.Combine(pasta, "icones", nomeArq);
                    if (!File.Exists(arq)) { Directory.CreateDirectory(Path.GetDirectoryName(arq)); File.WriteAllBytes(arq, png); }
                    return "icones/" + nomeArq;
                };
                Func<IEnumerable<EfeitoCfg>, bool, string> csv = (l, comClasse) =>
                {
                    var sb = new StringBuilder();
                    sb.AppendLine((comClasse ? "Classe;" : "") + "Id no jogo;Efeito;Descrição;Duração;Duração (ms);Tipo;Ícone;Imagem");
                    foreach (var e in l)
                        sb.AppendLine((comClasse ? (e.classe == "" ? "Sem classe" : e.classe) + ";" : "") + string.Join(";", new[] { e.id.ToString(), campo(Nome(e)),
                            campo(e.icone >= 0 ? Dados.DescricaoEfeito(e.icone) : ""), Efeitos.Duracao(e.duracao), e.duracao.ToString(), e.mostrar ? "Buff" : "Status",
                            e.icone >= 0 ? e.icone.ToString() : "", imagem(e) }));
                    return sb.ToString();
                };
                var ordem = Efeitos.CLASSES.ToList(); ordem.Add("");
                foreach (var cl in ordem)
                {
                    var l = copia.Where(x => x.classe == cl).OrderBy(x => x.mostrar ? 0 : 1).ThenBy(x => Nome(x)).ToList();
                    if (l.Count > 0) File.WriteAllText(Path.Combine(pasta, "buffs - " + (cl == "" ? "sem classe" : cl) + ".csv"), csv(l, false), new UTF8Encoding(true));
                }
                var todas = copia.OrderBy(x => x.classe == "" ? 99 : Array.IndexOf(Efeitos.CLASSES, x.classe)).ThenBy(x => x.mostrar ? 0 : 1).ThenBy(x => Nome(x));
                File.WriteAllText(Path.Combine(pasta, "buffs - todas as classes.csv"), csv(todas, true), new UTF8Encoding(true));
                Process.Start("explorer.exe", "\"" + pasta + "\"");
            }
            catch (Exception ex) { Tema.Confirmar(this, "Não deu para exportar", ex.Message, "Ok", false); }
        }

        void Salvar()
        {
            // grava e continua aberta (para não perder o que já foi feito)
            foreach (var e in copia) e.conferido = true;
            app.SalvarEfeitos(copia.Select(e => e.Copia()).ToList());
            mudou = false; Lista();
            btSalvar.Text = "Salvo ✓";
            var t = new System.Windows.Forms.Timer { Interval = 1600 };
            t.Tick += (a, b) => { t.Dispose(); if (!IsDisposed) btSalvar.Text = "Salvar"; };
            t.Start();
        }
    }

    /** ícone grande do efeito escolhido */
    class IconeGrande : Ctl
    {
        public Image Imagem;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            using (var p = Tema.Redondo(new RectangleF(0, 0, Width - 1, Height - 1), 14))
            {
                using (var b = new SolidBrush(Color.Black)) g.FillPath(b, p);
                if (Imagem != null) { var antes = g.Clip; g.SetClip(p); g.DrawImage(Imagem, 0, 0, Width, Height); g.Clip = antes; }
                else Tema.Escrever(g, "?", Tema.Titulo, Tema.Mudo, ClientRectangle);
                using (var c = new Pen(Tema.Linha2)) g.DrawPath(c, p);
            }
        }
    }
}
