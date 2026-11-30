// Bloodpedia Overlay: ícone na bandeja, janela de configuração e o laço que atualiza os grupos.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BloodpediaRemoto
{
    class Aplicativo : ApplicationContext
    {
        [STAThread]
        static void Main()
        {
            bool novo; using (var m = new Mutex(true, "BloodpediaOverlay", out novo))
            {
                if (!novo) { MessageBox.Show("O Bloodpedia Overlay já está aberto (ícone perto do relógio).", "Bloodpedia Overlay"); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Aplicativo());
            }
        }

        public readonly Config cfg = Config.Ler();
        readonly List<JanelaGrupo> janelas = new List<JanelaGrupo>();
        readonly NotifyIcon bandeja;
        readonly System.Windows.Forms.Timer relogio;
        readonly ToolStripMenuItem miOrganizar, miSoJogo;
        JanelaConfig config;
        object barraVista;
        public bool Organizando { get; private set; }

        public Aplicativo()
        {
            Leitor.escolhido = cfg.cliente ?? "";
            Leitor.Iniciar();
            var menu = new ContextMenuStrip();
            var miCliente = new ToolStripMenuItem("Cliente do jogo");
            miCliente.DropDownItems.Add("(procurando…)");
            menu.Items.Add(miCliente);
            menu.Opening += (a, b) => MontarClientes(miCliente);
            menu.Items.Add("Configurar…", null, (a, b) => AbrirConfig(null));
            miOrganizar = new ToolStripMenuItem("Mover e organizar na tela", null, (a, b) => Organizar(!Organizando));
            menu.Items.Add(miOrganizar);
            miSoJogo = new ToolStripMenuItem("Mostrar só com o jogo na frente", null, (a, b) => { cfg.soComJogo = !cfg.soComJogo; miSoJogo.Checked = cfg.soComJogo; Salvar(); }) { Checked = cfg.soComJogo };
            menu.Items.Add(miSoJogo);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, (a, b) => Sair());
            Icon ic; try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { ic = SystemIcons.Application; }
            bandeja = new NotifyIcon { Icon = ic, Text = "Bloodpedia Overlay", ContextMenuStrip = menu, Visible = true };
            bandeja.DoubleClick += (a, b) => AbrirConfig(null);

            foreach (var g in cfg.grupos) Criar(g);
            relogio = new System.Windows.Forms.Timer { Interval = 100 };
            relogio.Tick += (a, b) => Passo();
            relogio.Start();

            if (!cfg.grupos.Any(g => g.tipo == "magias"))
            {
                bandeja.ShowBalloonTip(5000, "Bloodpedia Overlay", "Escolha as magias da sua barra do jogo para mostrar na tela.", ToolTipIcon.Info);
                AbrirConfig(null);
            }
        }

        /** submenu para escolher qual cliente aberto a sobreposição acompanha (como no Analyzer) */
        void MontarClientes(ToolStripMenuItem mi)
        {
            mi.DropDownItems.Clear();
            var auto = new ToolStripMenuItem("Automático (o cliente que estiver na frente)", null, (a, b) => EscolherCliente("")) { Checked = string.IsNullOrEmpty(cfg.cliente) };
            mi.DropDownItems.Add(auto);
            mi.DropDownItems.Add(new ToolStripSeparator());
            var l = Leitor.clientes;
            if (l.Count == 0) mi.DropDownItems.Add(new ToolStripMenuItem("Nenhum cliente aberto") { Enabled = false });
            foreach (var c in l)
            {
                var cc = c;
                var it = new ToolStripMenuItem(c.ToString(), null, (a, b) => EscolherCliente(cc.nome ?? ""))
                { Checked = !string.IsNullOrEmpty(cfg.cliente) && string.Equals(cfg.cliente, c.nome, StringComparison.OrdinalIgnoreCase), Enabled = c.nome != null };
                if (c.pid == Leitor.pidJogo) it.Font = new Font(it.Font, FontStyle.Bold);
                mi.DropDownItems.Add(it);
            }
        }
        public void EscolherCliente(string nome)
        {
            cfg.cliente = nome; Leitor.escolhido = nome; Salvar();
            if (config != null) config.Atualizar();
        }

        JanelaGrupo Criar(Grupo g) { var j = new JanelaGrupo(this, g); janelas.Add(j); return j; }

        void Passo()
        {
            // as teclas dos atalhos acompanham a barra do jogo (se o jogador trocar uma tecla lá)
            var b = Leitor.barra;
            if (b != null && b != barraVista)
            {
                barraVista = b; bool mudou = false;
                var lista = Leitor.MagiasDaBarra();
                foreach (var g in cfg.grupos) foreach (var it in g.itens)
                {
                    var a = lista.FirstOrDefault(x => Convert.ToInt32(x["magia"]) == it.magia);
                    if (a == null) continue;
                    string t = a["tecla"] as string ?? "", m = a["mod"] as string ?? "";
                    if (t != it.tecla || m != it.mod) { it.tecla = t; it.mod = m; mudou = true; }
                }
                if (mudou) { Salvar(); foreach (var j in janelas) j.Atualizar(true); }
                if (config != null) config.BarraLida();
            }

                        // preso ao cliente escolhido: acompanha a janela do jogo e some com ela minimizada
            var jogo = Leitor.janelaJogo; RECT rj; bool temJogo = jogo != IntPtr.Zero && IsWindow(jogo) && !IsIconic(jogo) && Borda(jogo, out rj);
            if (temJogo) { Borda(jogo, out rj); Origem = new Point(rj.L, rj.T); }
            else { var t = Screen.PrimaryScreen.WorkingArea; Origem = t.Location; jogo = IntPtr.Zero; }
#if TESTE
            bool ver = true;
#else
            bool ver = Organizando || (temJogo && (!cfg.soComJogo || Teclado.JogoNaFrente() || DoProprio()));
#endif
            // || Teclado.JogoNaFrente() || DoProprio();
            foreach (var j in janelas) { if (ver) j.Prender(jogo, Origem, jogo == IntPtr.Zero); j.Mostrar(ver); if (ver) j.Atualizar(false); }
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int tam);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        static bool Borda(IntPtr h, out RECT r)
        {
            if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0) return true; // borda real, sem a sombra
            return GetWindowRect(h, out r);
        }
        /** canto de cima da janela do jogo (as posições dos grupos são relativas a ele) */
        public Point Origem { get; private set; }

        static bool DoProprio() { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid == (uint)Process.GetCurrentProcess().Id; }

        public void Salvar() { cfg.Salvar(); }

        public void Organizar(bool sim)
        {
            Organizando = sim; miOrganizar.Checked = sim;
            foreach (var j in janelas) j.Atualizar(true);
            if (sim) bandeja.ShowBalloonTip(4000, "Organizar", "Arraste os grupos. Roda do mouse muda o tamanho; botão direito tem mais opções. Desligue pelo ícone da bandeja.", ToolTipIcon.Info);
            if (config != null) config.Atualizar();
        }

        public Grupo NovoGrupo(string tipo)
        {
            var g = new Grupo { tipo = tipo, fundo = tipo == "magias", tamanho = tipo == "magias" ? 40 : 34 };
            cfg.grupos.Add(g); Criar(g).Mostrar(true); Salvar(); return g;
        }

        public void Separar(JanelaGrupo de, ItemMagia it)
        {
            de.g.itens.Remove(it);
            var g = new Grupo { tipo = "magias", fundo = de.g.fundo, tecla = de.g.tecla, tamanho = de.g.tamanho, x = de.Left + 30, y = de.Bottom + 12 };
            g.itens.Add(it); cfg.grupos.Add(g);
            Criar(g).Mostrar(true); de.Atualizar(true); Salvar();
        }

        public void Excluir(JanelaGrupo j)
        {
            if (MessageBox.Show("Excluir este grupo da tela?", "Bloodpedia Overlay", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            cfg.grupos.Remove(j.g); janelas.Remove(j); j.Close(); Salvar();
            if (config != null) config.Atualizar();
        }
        public void Excluir(Grupo g) { var j = janelas.FirstOrDefault(x => x.g == g); if (j != null) { cfg.grupos.Remove(g); janelas.Remove(j); j.Close(); Salvar(); } }
        public void Redesenhar(Grupo g) { var j = janelas.FirstOrDefault(x => x.g == g); if (j != null) j.Atualizar(true); }

        public void AbrirConfig(Grupo g)
        {
            if (config == null || config.IsDisposed) { config = new JanelaConfig(this); config.FormClosed += (a, b) => config = null; config.Show(); }
            config.Activate(); if (g != null) config.Selecionar(g);
        }

        void Sair()
        {
            Salvar(); bandeja.Visible = false;
            foreach (var j in janelas.ToList()) j.Close();
            ExitThread();
        }
    }

    // ---------------- janela de configuração ----------------
    class JanelaConfig : Form
    {
        readonly Aplicativo app;
        readonly ListBox lstGrupos = new ListBox();
        readonly CheckedListBox lstMagias = new CheckedListBox();
        readonly RadioButton rbHoriz = new RadioButton { Text = "Horizontal" }, rbVert = new RadioButton { Text = "Vertical" };
        readonly CheckBox ckFundo = new CheckBox { Text = "Com fundo" }, ckTecla = new CheckBox { Text = "Mostrar a tecla" };
        readonly NumericUpDown nuTam = new NumericUpDown { Minimum = 20, Maximum = 128 };
        readonly Label lbMagias = new Label(), lbStatus = new Label();
        readonly Button btOrganizar = new Button(), btMostrarBuffs = new Button { Text = "Voltar a mostrar os buffs escondidos" };
        readonly ComboBox cbCliente = new ComboBox();
        bool preenchendo;
        void MontarClientes()
        {
            cbCliente.Items.Clear(); cbCliente.Items.Add("Automático (o cliente que estiver na frente)");
            int sel = 0;
            foreach (var c in Leitor.clientes)
                if (c.nome != null) { int i = cbCliente.Items.Add(c); if (string.Equals(c.nome, app.cfg.cliente, StringComparison.OrdinalIgnoreCase)) sel = i; }
            if (sel == 0 && !string.IsNullOrEmpty(app.cfg.cliente)) sel = cbCliente.Items.Add(app.cfg.cliente + "  (fechado)");
            cbCliente.SelectedIndex = sel;
        }
        List<Dictionary<string, object>> magiasBarra = new List<Dictionary<string, object>>();

        public JanelaConfig(Aplicativo app)
        {
            this.app = app;
            Text = "Bloodpedia Overlay"; Font = new Font("Segoe UI", 9.5f); StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(640, 512); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var lb = new Label { Text = "Grupos na tela", Location = new Point(12, 10), AutoSize = true };
            lstGrupos.SetBounds(12, 32, 200, 300);
            var btMag = new Button { Text = "+ Barra de magias" }; btMag.SetBounds(12, 338, 200, 30);
            var btBuf = new Button { Text = "+ Barra de buffs" }; btBuf.SetBounds(12, 372, 200, 30);
            var btExc = new Button { Text = "Excluir grupo" }; btExc.SetBounds(12, 406, 200, 30);

            lbMagias.SetBounds(228, 10, 400, 20);
            lstMagias.SetBounds(228, 32, 400, 250); lstMagias.CheckOnClick = true;
            btMostrarBuffs.SetBounds(228, 32, 300, 30);
            rbHoriz.SetBounds(228, 292, 100, 24); rbVert.SetBounds(332, 292, 100, 24);
            ckFundo.SetBounds(228, 320, 120, 24); ckTecla.SetBounds(352, 320, 140, 24);
            var lt = new Label { Text = "Tamanho dos ícones", Location = new Point(228, 352), AutoSize = true };
            nuTam.SetBounds(372, 349, 70, 24);
            btOrganizar.SetBounds(228, 388, 250, 32);
            lbStatus.SetBounds(228, 428, 400, 36); lbStatus.ForeColor = Color.DimGray;

            var lc = new Label { Text = "Cliente do jogo", Location = new Point(12, 478), AutoSize = true };
            cbCliente.SetBounds(120, 474, 360, 26); cbCliente.DropDownStyle = ComboBoxStyle.DropDownList;
            cbCliente.DropDown += (a, b) => MontarClientes();
            cbCliente.SelectionChangeCommitted += (a, b) => { var c = cbCliente.SelectedItem as Leitor.Cliente; if (cbCliente.SelectedIndex == 0) app.EscolherCliente(""); else if (c != null) app.EscolherCliente(c.nome ?? ""); };
            Controls.Add(lc); Controls.Add(cbCliente);
            Controls.AddRange(new Control[] { lb, lstGrupos, btMag, btBuf, btExc, lbMagias, lstMagias, btMostrarBuffs, rbHoriz, rbVert, ckFundo, ckTecla, lt, nuTam, btOrganizar, lbStatus });

            lstGrupos.SelectedIndexChanged += (a, b) => Preencher();
            btMag.Click += (a, b) => { var g = app.NovoGrupo("magias"); Atualizar(); Selecionar(g); };
            btBuf.Click += (a, b) => { var g = app.NovoGrupo("buffs"); Atualizar(); Selecionar(g); };
            btExc.Click += (a, b) =>
            {
                var g = Atual(); if (g == null) return;
                if (MessageBox.Show("Excluir este grupo da tela?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                app.Excluir(g); Atualizar();
            };
            lstMagias.ItemCheck += (a, b) => BeginInvoke((Action)SalvarMagias);
            rbHoriz.CheckedChanged += (a, b) => Mudar(g => g.vertical = rbVert.Checked);
            ckFundo.CheckedChanged += (a, b) => Mudar(g => g.fundo = ckFundo.Checked);
            ckTecla.CheckedChanged += (a, b) => Mudar(g => g.tecla = ckTecla.Checked);
            nuTam.ValueChanged += (a, b) => Mudar(g => g.tamanho = (int)nuTam.Value);
            btOrganizar.Click += (a, b) => app.Organizar(!app.Organizando);
            btMostrarBuffs.Click += (a, b) => Mudar(g => g.ocultos.Clear());

            var t = new System.Windows.Forms.Timer { Interval = 1000 };
            t.Tick += (a, b) => lbStatus.Text = Leitor.erro ?? (Leitor.barra == null ? "Lendo o jogo…" : "Lendo o jogo: ok");
            t.Start(); FormClosed += (a, b) => t.Dispose();

            Atualizar();
            if (lstGrupos.Items.Count > 0) lstGrupos.SelectedIndex = 0;
        }

        class ItemLista { public Grupo g; public string texto; public override string ToString() { return texto; } }
        class ItemMag { public Dictionary<string, object> a; public override string ToString()
            {
                string t = a["tecla"] as string ?? "", m = a["mod"] as string ?? "";
                return (t == "" ? "(sem tecla)" : (m != "" ? m + "+" : "") + t) + "  ·  " + Dados.NomeMagia(Convert.ToInt32(a["magia"]));
            } }

        Grupo Atual() { var i = lstGrupos.SelectedItem as ItemLista; return i == null ? null : i.g; }

        public void Atualizar()
        {
            var sel = Atual();
            lstGrupos.Items.Clear(); int nm = 0, nb = 0;
            foreach (var g in app.cfg.grupos)
            {
                string nome = g.tipo == "buffs" ? "Buffs " + (++nb) : "Magias " + (++nm) + " (" + g.itens.Count + ")";
                lstGrupos.Items.Add(new ItemLista { g = g, texto = nome });
            }
            if (!cbCliente.DroppedDown) MontarClientes();
            btOrganizar.Text = app.Organizando ? "Terminar de organizar" : "Mover e organizar na tela";
            if (sel != null) Selecionar(sel); else Preencher();
        }

        public void Selecionar(Grupo g)
        {
            for (int i = 0; i < lstGrupos.Items.Count; i++) if (((ItemLista)lstGrupos.Items[i]).g == g) { lstGrupos.SelectedIndex = i; return; }
        }

        public void BarraLida() { if (Atual() != null && Atual().tipo == "magias" && lstMagias.Items.Count == 0) Preencher(); }

        void Preencher()
        {
            var g = Atual(); preenchendo = true;
            try
            {
                bool tem = g != null, mag = tem && g.tipo == "magias";
                foreach (Control c in new Control[] { rbHoriz, rbVert, ckFundo, nuTam }) c.Enabled = tem;
                ckTecla.Visible = mag; lstMagias.Visible = mag; btMostrarBuffs.Visible = tem && !mag;
                lstMagias.Items.Clear();
                if (!tem) { lbMagias.Text = "Crie um grupo à esquerda."; return; }
                rbHoriz.Checked = !g.vertical; rbVert.Checked = g.vertical; ckFundo.Checked = g.fundo; ckTecla.Checked = g.tecla;
                nuTam.Value = Math.Max(20, Math.Min(128, g.tamanho));
                if (!mag) { lbMagias.Text = "Mostra sozinho os buffs ativos, com o tempo que falta."; return; }

                magiasBarra = Leitor.MagiasDaBarra();
                lbMagias.Text = magiasBarra.Count == 0 ? "Esperando a barra do jogo (entre com o personagem)…" : "Marque as magias da sua barra do jogo para este grupo:";
                // as que já estão no grupo vêm primeiro, na ordem do grupo; depois as outras da barra
                var vistas = new HashSet<int>();
                foreach (var it in g.itens)
                {
                    var a = magiasBarra.FirstOrDefault(x => Convert.ToInt32(x["magia"]) == it.magia)
                            ?? new Dictionary<string, object> { { "magia", it.magia }, { "tecla", it.tecla }, { "mod", it.mod } };
                    lstMagias.Items.Add(new ItemMag { a = a }, true); vistas.Add(it.magia);
                }
                foreach (var a in magiasBarra)
                    if (vistas.Add(Convert.ToInt32(a["magia"]))) lstMagias.Items.Add(new ItemMag { a = a }, false);
            }
            finally { preenchendo = false; }
        }

        void SalvarMagias()
        {
            var g = Atual(); if (preenchendo || g == null || g.tipo != "magias") return;
            var novos = new List<ItemMagia>();
            foreach (ItemMag i in lstMagias.CheckedItems)
            {
                int id = Convert.ToInt32(i.a["magia"]);
                var velho = g.itens.FirstOrDefault(x => x.magia == id);
                novos.Add(velho ?? new ItemMagia { magia = id, tecla = i.a["tecla"] as string ?? "", mod = i.a["mod"] as string ?? "" });
            }
            g.itens = novos; app.Salvar(); app.Redesenhar(g);
            int idx = lstGrupos.SelectedIndex; Atualizar(); if (idx >= 0 && idx < lstGrupos.Items.Count) lstGrupos.SelectedIndex = idx;
        }

        void Mudar(Action<Grupo> f)
        {
            var g = Atual(); if (preenchendo || g == null) return;
            f(g); app.Salvar(); app.Redesenhar(g);
        }
    }
}
