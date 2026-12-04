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
            bool novo; using (var m = new Mutex(true, "BloodpediaOverlay" + Config.Sufixo, out novo))
            {
                if (!novo) { MessageBox.Show("O Bloodpedia Overlay já está aberto (ícone perto do relógio).", "Bloodpedia Overlay"); return; }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                ToolStripManager.Renderer = new MenuEscuro(); // menus no mesmo visual do remoto
                Application.Run(new Aplicativo());
            }
        }

        public readonly Config cfg = Config.Ler();
        readonly List<JanelaGrupo> janelas = new List<JanelaGrupo>();
        readonly NotifyIcon bandeja;
        readonly System.Windows.Forms.Timer relogio;
        readonly ToolStripMenuItem miOrganizar, miSoJogo;
        JanelaConfig config;
        readonly PilulaOrganizar pilula;
        public Rectangle AreaJogo { get; private set; }
        object barraVista;
        public bool Organizando { get; private set; }

        public Aplicativo()
        {
            Leitor.escolhido = cfg.cliente ?? "";
            Leitor.Iniciar();
            var menu = new ContextMenuStrip(); MenuEscuro.Aplicar(menu);
            var miCliente = new ToolStripMenuItem("Cliente do jogo");
            miCliente.DropDownItems.Add("(procurando…)");
            menu.Items.Add(miCliente);
            var miPresets = new ToolStripMenuItem("Presets");
            miPresets.DropDownItems.Add("(nenhum)");
            menu.Items.Add(miPresets);
            menu.Opening += (a, b) => { MontarClientes(miCliente); miPresets.DropDownItems.Clear(); MontarPresets(miPresets.DropDownItems, null); };
            menu.Items.Add("Configurar…", null, (a, b) => AbrirConfig(null));
            menu.Items.Add("Configurar buffs…", null, (a, b) => AbrirBuffs());
            miOrganizar = new ToolStripMenuItem("Mover e organizar na tela", null, (a, b) => Organizar(!Organizando));
            menu.Items.Add(miOrganizar);
            miSoJogo = new ToolStripMenuItem("Mostrar só com o jogo na frente", null, (a, b) => { cfg.soComJogo = !cfg.soComJogo; miSoJogo.Checked = cfg.soComJogo; Salvar(); }) { Checked = cfg.soComJogo };
            menu.Items.Add(miSoJogo);
            menu.Items.Add("Diagnóstico do equipamento", null, (a, b) => DiagEquipamento());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Sair", null, (a, b) => Sair());
            pilula = new PilulaOrganizar(this);
            Icon ic; try { ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { ic = SystemIcons.Application; }
            bandeja = new NotifyIcon { Icon = ic, Text = "Bloodpedia Overlay", ContextMenuStrip = menu, Visible = true };
            bandeja.DoubleClick += (a, b) => AbrirConfig(null);

            foreach (var g in cfg.grupos) Criar(g);
            relogio = new System.Windows.Forms.Timer { Interval = 100 };
            relogio.Tick += (a, b) => Passo();
            relogio.Start();

#if TESTE
            AbrirConfig(null);
#endif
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
// ---------------- presets: a arrumação inteira salva com um nome ----------------
        static List<Grupo> Copia(List<Grupo> l)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer();
            var c = js.Deserialize<List<Grupo>>(js.Serialize(l)) ?? new List<Grupo>();
            foreach (var g in c) g.id = Guid.NewGuid().ToString("N");
            return c;
        }
        public Preset PresetAtual { get { return cfg.presets.FirstOrDefault(x => string.Equals(x.nome, cfg.presetAtual, StringComparison.OrdinalIgnoreCase)); } }

        public void SalvarPreset(string nome)
        {
            cfg.presets.RemoveAll(x => string.Equals(x.nome, nome, StringComparison.OrdinalIgnoreCase));
            cfg.presets.Add(new Preset { nome = nome, grupos = Copia(cfg.grupos), conjunto = cfg.conjunto });
            cfg.presets = cfg.presets.OrderBy(x => x.nome, StringComparer.CurrentCultureIgnoreCase).ToList();
            cfg.presetAtual = nome; Salvar();
            bandeja.ShowBalloonTip(2500, "Preset salvo", "\"" + nome + "\" guardado.", ToolTipIcon.None);
            if (config != null) config.Atualizar();
        }

        public void CarregarPreset(Preset p)
        {
            foreach (var j in janelas.ToList()) j.Close();
            janelas.Clear();
            cfg.grupos = Copia(p.grupos); cfg.conjunto = p.conjunto; cfg.presetAtual = p.nome;
            foreach (var g in cfg.grupos) Criar(g);
            Salvar();
            if (config != null) config.Selecionar(cfg.grupos.FirstOrDefault());
        }

        public void ExcluirPreset(Preset p, IWin32Window dono)
        {
            if (!Tema.Confirmar(dono, "Excluir preset", "O preset \"" + p.nome + "\" deixa de existir. O que está na tela agora não muda.", "Excluir", true)) return;
            cfg.presets.Remove(p);
            if (string.Equals(cfg.presetAtual, p.nome, StringComparison.OrdinalIgnoreCase)) cfg.presetAtual = "";
            Salvar(); if (config != null) config.Atualizar();
        }

        public void PedirNovoPreset(IWin32Window dono)
        {
            var nome = Tema.Pedir(dono, "Salvar preset", "Guarda os grupos como estão agora (formato, tamanho, posição e a barra do jogo). Ex.: Arqueiro.", "", "Salvar");
            if (nome == null) return;
            if (cfg.presets.Any(x => string.Equals(x.nome, nome, StringComparison.OrdinalIgnoreCase))
                && !Tema.Confirmar(dono, "Substituir preset", "Já existe um preset \"" + nome + "\". Substituir pelo que está na tela agora?", "Substituir", false)) return;
            SalvarPreset(nome);
        }

        /** itens do menu de presets (na bandeja e no botão da configuração) */
        public void MontarPresets(ToolStripItemCollection itens, IWin32Window dono)
        {
            if (cfg.presets.Count == 0) itens.Add(new ToolStripMenuItem("Nenhum preset salvo ainda") { Enabled = false });
            foreach (var p in cfg.presets)
            {
                var pp = p;
                itens.Add(new ToolStripMenuItem(p.nome + "   ·  " + (p.grupos.Count == 1 ? "1 grupo" : p.grupos.Count + " grupos"), null, (a, b) => CarregarPreset(pp))
                { Checked = string.Equals(p.nome, cfg.presetAtual, StringComparison.OrdinalIgnoreCase) });
            }
            itens.Add(new ToolStripSeparator());
            var atual = PresetAtual;
            if (atual != null) itens.Add(new ToolStripMenuItem("Salvar mudanças em \"" + atual.nome + "\"", null, (a, b) => SalvarPreset(atual.nome)));
            itens.Add(new ToolStripMenuItem("Salvar como novo preset…", null, (a, b) => PedirNovoPreset(dono)));
            if (atual != null) itens.Add(new ToolStripMenuItem("Excluir \"" + atual.nome + "\"", null, (a, b) => ExcluirPreset(atual, dono)) { ForeColor = Tema.Vermelho });
        }

// ---------------- efeitos: o que foi aprendido e configurado na ferramenta de buffs ----------------
        JanelaBuffs ferramentaBuffs;
/** classe que está jogando: a da barra do jogo escolhida (pelas magias dela) */
        public string ClasseAtual()
        {
            var barras = Leitor.Barras(); if (barras.Count == 0) return classeVista;
            var b = barras.FirstOrDefault(x => x.Key == cfg.conjunto); if (b.Value == null) b = barras[0];
            var c = Dados.ClasseDaBarra(b.Value); if (!string.IsNullOrEmpty(c)) classeVista = c;
            return classeVista;
        }
        string classeVista = "";
        // o efeito na lista da classe atual; senão o sem classe; senão o de qualquer classe
        EfeitoCfg Cfg(int id)
        {
            var cl = classeVista;
            return cfg.efeitos.FirstOrDefault(x => x.id == id && x.classe == cl) ?? cfg.efeitos.FirstOrDefault(x => x.id == id && string.IsNullOrEmpty(x.classe))
                ?? cfg.efeitos.FirstOrDefault(x => x.id == id);
        }
        public bool MostrarEfeito(Grupo g, int id)
        {
            if (g.ocultos.Contains(id)) return false;
            var e = Cfg(id); return e != null && e.mostrar;
        }
        public Image IconeDoEfeito(int id) { var e = Cfg(id); return Dados.IconeEfeito(e != null ? e.icone : id); }
        public string NomeDoEfeito(int id) { var e = Cfg(id); return e != null && e.icone >= 0 ? Dados.NomeEfeito(e.icone) : "Efeito " + id; }
        /** grava cada efeito novo que aparece no personagem (com o palpite de ícone) e a maior duração vista */
        // um efeito entra na lista quando COMEÇA no jogo (ao usar o buff); o que já estava ativo quando o app abriu
        // ou o que a pessoa tirou da lista só volta se começar de novo
        HashSet<int> ativosAntes; int leiturasVistas = -1;
        public event Action<int, long> EfeitoComecou;   // id, duração total (0 = sem tempo)
        void Aprender()
        {
            int lidas = Leitor.leituras;
            if (lidas == leiturasVistas) return;
            var agora = Leitor.efeitos; var ids = new HashSet<int>(agora.Select(x => x.id));
            if (ativosAntes == null || lidas < leiturasVistas || leiturasVistas <= 0) { ativosAntes = ids; leiturasVistas = lidas; return; } // primeira leitura (ou outro cliente)
            leiturasVistas = lidas;
            bool mudou = false;
            foreach (var e in agora)
            {
                long total = e.fim > 0 ? e.total : 0;
                // cada classe guarda a SUA duração (o mesmo buff pode durar 10m numa classe e 5m em outra),
                // a vista na última vez que o buff começou (acompanha o nível da magia)
                var cl = classeVista;
                var mesma = cfg.efeitos.FirstOrDefault(x => x.id == e.id && x.classe == cl);
                if (!ativosAntes.Contains(e.id))
                {
                    Leitor.Diag("efeito começou " + e.id + " (" + Efeitos.Duracao(total) + ")" + (cl != "" ? " · " + cl : ""));
                    if (EfeitoComecou != null) EfeitoComecou(e.id, total);
                    if (ferramentaBuffs != null) continue; // com a ferramenta aberta, ela cuida (e grava ao salvar)
                    if (mesma == null)
                    {
                        var c = Cfg(e.id); // já configurado em outra classe: aproveita só o ícone e o mostrar
                        var n = c != null ? c.Copia() : Efeitos.Palpite(e.id, total);
                        n.classe = cl; n.duracao = total; n.conferido = c != null && c.conferido;
                        cfg.efeitos.Add(n); mudou = true;
                    }
                    else if (total > 0 && mesma.duracao != total) { mesma.duracao = total; mudou = true; }
                }
                else if (ferramentaBuffs == null && mesma != null && mesma.duracao == 0 && total > 0) { mesma.duracao = total; mudou = true; }
            }
            ativosAntes = ids;
            if (mudou) Salvar();
        }
        public void SalvarEfeitos(List<EfeitoCfg> l)
        {
            cfg.efeitos = l; Salvar();
            foreach (var j in janelas) j.Atualizar(true);
            if (config != null) config.Atualizar();
        }
        public void AbrirBuffs()
        {
            if (ferramentaBuffs == null || ferramentaBuffs.IsDisposed) { ferramentaBuffs = new JanelaBuffs(this); ferramentaBuffs.FormClosed += (a, b) => ferramentaBuffs = null; ferramentaBuffs.Show(); }
            ferramentaBuffs.Activate();
        }

/** grava em equipamento.txt os itens achados perto do personagem e os atributos de cada um (só leitura) */
        void DiagEquipamento()
        {
            new Thread(() =>
            {
                string t; try { t = Barra.DiagEquipamento(); } catch (Exception e) { t = "erro: " + e.Message; }
                try
                {
                    var arq = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaOverlay", "equipamento.txt");
                    System.IO.File.AppendAllText(arq, "===== " + DateTime.Now.ToString("dd/MM HH:mm:ss") + " =====" + Environment.NewLine + t + Environment.NewLine);
                }
                catch { }
                bandeja.ShowBalloonTip(3000, "Diagnóstico salvo", "Itens do personagem gravados em equipamento.txt.", ToolTipIcon.None);
            }) { IsBackground = true }.Start();
        }

        public void EscolherCliente(string nome)
        {
            cfg.cliente = nome; Leitor.escolhido = nome; Salvar();
            if (config != null) config.Atualizar();
        }

        JanelaGrupo Criar(Grupo g) { var j = new JanelaGrupo(this, g); janelas.Add(j); return j; }

        void Passo()
        {
            ClasseAtual();
            Aprender();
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
            if (temJogo) { Borda(jogo, out rj); Origem = new Point(rj.L, rj.T); AreaJogo = Rectangle.FromLTRB(rj.L, rj.T, rj.R, rj.B); }
            else { var t = Screen.PrimaryScreen.WorkingArea; Origem = t.Location; AreaJogo = t; jogo = IntPtr.Zero; }
#if TESTE
            bool ver = true;
#else
            bool ver = Organizando || (temJogo && (!cfg.soComJogo || Teclado.JogoNaFrente() || DoProprio()));
#endif
            bool porCima = jogo == IntPtr.Zero || Teclado.JogoNaFrente() || Organizando;
            foreach (var j in janelas) { if (ver) j.Prender(jogo, Origem, porCima); j.Mostrar(ver); if (ver) j.Atualizar(false); }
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
            if (sim) { pilula.Location = new Point(AreaJogo.Left + (AreaJogo.Width - pilula.Width) / 2, AreaJogo.Top + 40); pilula.Show(); }
            else pilula.Hide();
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
            var g = new Grupo { tipo = "magias", fundo = de.g.fundo, tecla = de.g.tecla, tamanho = de.g.tamanho, x = de.g.x + 30, y = de.g.y + de.Height + 12 };
            g.itens.Add(it); cfg.grupos.Add(g);
            Criar(g).Mostrar(true); de.Atualizar(true); Salvar();
        }

        public void Excluir(JanelaGrupo j)
        {
            if (!Tema.Confirmar(null, "Excluir grupo", "Este grupo sai da tela. As magias continuam na barra do jogo.", "Excluir", true)) return;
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

    // ---------------- janela de configuração (mesmo visual do remoto) ----------------
    class JanelaConfig : FormEscuro
    {
        readonly Aplicativo app;
        readonly Cartoes cartoes = new Cartoes();
        readonly Grade grade = new Grade();
        readonly Chips chips = new Chips();
        readonly Secao secDireita = new Secao(), secAparencia = new Secao { Text = "Aparência" };
        readonly Rotulo dica = new Rotulo { Cor = Tema.Mudo, Quebra = true }, status = new Rotulo { Cor = Tema.Mudo, Fonte = Tema.Pequena };
        readonly Seg segOrient = new Seg { Opcoes = new[] { "Horizontal", "Vertical" } }, segFundo = new Seg { Opcoes = new[] { "Com fundo", "Sem fundo" } };
        readonly Seg segTecla = new Seg { Opcoes = new[] { "Com tecla", "Sem tecla" } };
        readonly Passo opIcone = new Passo { Rotulo = "Ícones %", Min = 10, Max = 100, Pulo = 10 }, opTempo = new Passo { Rotulo = "Tempo %", Min = 10, Max = 100, Pulo = 10 };
        readonly Seg segClique = new Seg { Opcoes = new[] { "Clique usa a magia", "Mouse passa pro jogo (mira)" } };
        readonly Passo passo = new Passo { Rotulo = "Tamanho", Min = 20, Max = 128, Pulo = 4 };
        readonly Botao btOrganizar = new Botao { Estilo = Botao.Tipo.Pri }, btExcluir = new Botao { Text = "Excluir grupo", Estilo = Botao.Tipo.Perigo };
        readonly Seg segEspacos = new Seg { Opcoes = new[] { "Amuleto e anel", "Só amuleto", "Só anel direito" } };
        readonly Botao btPreset = new Botao();
        readonly Botao btCliente = new Botao(), btMostrarBuffs = new Botao { Text = "Voltar a mostrar os buffs escondidos" };
        Grupo atual;

        public JanelaConfig(Aplicativo app)
        {
            this.app = app;
            Text = "Bloodpedia Overlay"; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(800, 686);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var titulo = new Rotulo { Text = "Bloodpedia Overlay", Fonte = Tema.Titulo, Bounds = new Rectangle(24, 14, 400, 30) };
            var sub = new Rotulo { Text = "Barras de magias e buffs por cima do jogo", Cor = Tema.Mudo, Bounds = new Rectangle(24, 42, 500, 20) };
            var fechar = new Botao { Text = "✕", Estilo = Botao.Tipo.Icone, Bounds = new Rectangle(ClientSize.Width - 52, 16, 36, 36) };
            fechar.Click += (a, b) => Close();
            Tema.Arrastavel(this, this); Tema.Arrastavel(titulo, this); Tema.Arrastavel(sub, this);

            // coluna da esquerda: grupos e cliente
            var secGrupos = new Secao { Text = "Grupos na tela", Bounds = new Rectangle(24, 88, 260, 18) };
            cartoes.Bounds = new Rectangle(24, 112, 266, 224);
            var btMag = new Botao { Text = "+ Magias", Estilo = Botao.Tipo.Pri, Bounds = new Rectangle(24, 344, 84, 42) };
            var btBuf = new Botao { Text = "+ Buffs", Bounds = new Rectangle(112, 344, 84, 42) };
            var btEq = new Botao { Text = "+ Equip.", Bounds = new Rectangle(200, 344, 84, 42) };
            btEq.Click += (a, b) => { atual = app.NovoGrupo("equip"); Atualizar(); };
            segEspacos.Bounds = new Rectangle(316, 182, 460, 44);
            segEspacos.Mudou += (a, b) => Mudar(g => g.espacos = segEspacos.Indice == 1 ? 1 : segEspacos.Indice == 2 ? 2 : 3);
            var secPresets = new Secao { Text = "Presets", Bounds = new Rectangle(24, 402, 260, 18) };
            btPreset.Bounds = new Rectangle(24, 424, 260, 42);
            var secCliente = new Secao { Text = "Cliente do jogo", Bounds = new Rectangle(24, 480, 260, 18) };
            btCliente.Bounds = new Rectangle(24, 502, 260, 42);
            status.Bounds = new Rectangle(24, 644, 260, 22);
            btPreset.Click += (a, b) =>
            {
                var m = new ContextMenuStrip(); MenuEscuro.Aplicar(m); app.MontarPresets(m.Items, this);
                m.Show(btPreset, new Point(0, btPreset.Height + 4));
            };

            // coluna da direita: magias do grupo e aparência
            secDireita.Bounds = new Rectangle(316, 88, 460, 18);
            dica.Bounds = new Rectangle(316, 108, 460, 40);
            chips.Bounds = new Rectangle(316, 130, 466, 32);
            grade.Bounds = new Rectangle(316, 172, 466, 186);
            btMostrarBuffs.Bounds = new Rectangle(316, 160, 300, 42);
            secAparencia.Bounds = new Rectangle(316, 370, 460, 18);
            segOrient.Bounds = new Rectangle(316, 392, 224, 44); segFundo.Bounds = new Rectangle(552, 392, 224, 44);
            segTecla.Bounds = new Rectangle(316, 446, 224, 44); passo.Bounds = new Rectangle(552, 446, 224, 44);
            segClique.Bounds = new Rectangle(316, 500, 460, 44);
            opIcone.Bounds = new Rectangle(316, 554, 224, 44); opTempo.Bounds = new Rectangle(552, 554, 224, 44);
            btOrganizar.Bounds = new Rectangle(316, 622, 224, 44); btExcluir.Bounds = new Rectangle(552, 622, 224, 44);

            Controls.AddRange(new Control[] { titulo, sub, fechar, secGrupos, cartoes, btMag, btBuf, btEq, segEspacos, secPresets, btPreset, secCliente, btCliente, status,
                secDireita, dica, chips, grade, btMostrarBuffs, secAparencia, segOrient, segFundo, segTecla, passo, segClique, opIcone, opTempo, btOrganizar, btExcluir });

            cartoes.Escolheu += (a, b) => { var it = cartoes.Itens[cartoes.Selecionado]; atual = (Grupo)it.dado; Preencher(); };
            btMag.Click += (a, b) => { atual = app.NovoGrupo("magias"); Atualizar(); };
            btBuf.Click += (a, b) => { atual = app.NovoGrupo("buffs"); Atualizar(); };
            btExcluir.Click += (a, b) =>
            {
                if (atual == null || !Tema.Confirmar(this, "Excluir grupo", "Este grupo sai da tela. As magias continuam na barra do jogo.", "Excluir", true)) return;
                app.Excluir(atual); atual = null; Atualizar();
            };
            grade.Alternou += (a, i) => Alternar(i);
            chips.Escolheu += (a, b) => { app.cfg.conjunto = (int)chips.Itens[chips.Selecionado].dado; app.Salvar(); Preencher(); };
            segOrient.Mudou += (a, b) => Mudar(g => g.vertical = segOrient.Indice == 1);
            segFundo.Mudou += (a, b) => Mudar(g => g.fundo = segFundo.Indice == 0);
            segTecla.Mudou += (a, b) => Mudar(g => g.tecla = segTecla.Indice == 0);
            segClique.Mudou += (a, b) => Mudar(g => g.clicavel = segClique.Indice == 0);
            opIcone.Mudou += (a, b) => Mudar(g => g.opIcone = opIcone.Valor);
            opTempo.Mudou += (a, b) => Mudar(g => g.opTempo = opTempo.Valor);
            passo.Mudou += (a, b) => Mudar(g => g.tamanho = passo.Valor);
            btOrganizar.Click += (a, b) => app.Organizar(!app.Organizando);
            btMostrarBuffs.Click += (a, b) => app.AbrirBuffs();
            btCliente.Click += (a, b) => MenuClientes().Show(btCliente, new Point(0, btCliente.Height + 4));

            var t = new System.Windows.Forms.Timer { Interval = 1000 };
            t.Tick += (a, b) => { AtualizarStatus(); if (atual != null && atual.tipo == "buffs") { Cartoes(); Preencher(); } };
            t.Start(); FormClosed += (a, b) => t.Dispose();

            atual = app.cfg.grupos.FirstOrDefault(g => g.tipo == "magias") ?? app.cfg.grupos.FirstOrDefault();
            Atualizar();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Tema.Linha)) { e.Graphics.DrawLine(p, 0, 72, Width, 72); e.Graphics.DrawLine(p, 300, 88, 300, Height - 16); }
        }

        void AtualizarStatus()
        {
            string s = Leitor.erro;
            if (s == null) s = Leitor.barra == null ? "Lendo o jogo…" : "Lendo o jogo";
            status.Text = "● " + s; status.Cor = Leitor.erro == null && Leitor.barra != null ? Tema.Acc : Tema.Mudo; status.Invalidate();
            var c = Leitor.clientes.FirstOrDefault(x => x.pid == Leitor.pidJogo);
            string nome = string.IsNullOrEmpty(app.cfg.cliente) ? "Automático" + (c != null && c.nome != null ? " · " + c.nome : "") : app.cfg.cliente;
            var txt = nome + "   ▾"; if (btCliente.Text != txt) btCliente.Text = txt;
            var pa = app.PresetAtual;
            var tp = (pa != null ? pa.nome : app.cfg.presets.Count == 0 ? "Salvar como preset" : "Escolher preset") + "   ▾";
            if (btPreset.Text != tp) btPreset.Text = tp;
        }

        ContextMenuStrip MenuClientes()
        {
            var m = new ContextMenuStrip(); MenuEscuro.Aplicar(m);
            m.Items.Add(new ToolStripMenuItem("Automático (o cliente que estiver na frente)", null, (a, b) => app.EscolherCliente("")) { Checked = string.IsNullOrEmpty(app.cfg.cliente) });
            m.Items.Add(new ToolStripSeparator());
            if (Leitor.clientes.Count == 0) m.Items.Add(new ToolStripMenuItem("Nenhum cliente aberto") { Enabled = false });
            foreach (var c in Leitor.clientes)
            {
                var cc = c;
                m.Items.Add(new ToolStripMenuItem(c.ToString(), null, (a, b) => app.EscolherCliente(cc.nome ?? ""))
                { Enabled = c.nome != null, Checked = !string.IsNullOrEmpty(app.cfg.cliente) && string.Equals(app.cfg.cliente, c.nome, StringComparison.OrdinalIgnoreCase) });
            }
            return m;
        }

        public void Atualizar()
        {
            if (atual != null && !app.cfg.grupos.Contains(atual)) atual = null;
            if (atual == null) atual = app.cfg.grupos.FirstOrDefault();
            Cartoes(); Preencher(); AtualizarStatus();
            btOrganizar.Text = app.Organizando ? "Pronto" : "Mover na tela";
        }

        public void Selecionar(Grupo g) { atual = g; Atualizar(); }
        public void BarraLida() { if (atual != null && atual.tipo == "magias") Preencher(); }

        static string Tecla(string t, string m) { return string.IsNullOrEmpty(t) ? "" : (string.IsNullOrEmpty(m) ? "" : m.Substring(0, 1).ToUpper() + m.Substring(1) + "+") + t; }

        void Cartoes()
        {
            var l = new List<Cartoes.Item>(); int nm = 0, nb = 0, sel = -1;
            foreach (var g in app.cfg.grupos)
            {
                var it = new Cartoes.Item { dado = g };
                string forma = (g.vertical ? "vertical" : "horizontal") + (g.fundo ? " · com fundo" : "");
                if (g.tipo == "equip")
                {
                    it.titulo = "Equipamento";
                    it.sub = (g.espacos == 1 ? "Amuleto" : g.espacos == 2 ? "Anel direito" : "Amuleto e anel") + " · " + forma;
                    foreach (var e in Leitor.equipados.Where(x => (g.espacos & (1 << x.espaco)) != 0)) it.icones.Add(Dados.IconeItem(e.id));
                }
                else if (g.tipo == "buffs")
                {
                    it.titulo = "Buffs" + (app.cfg.grupos.Count(x => x.tipo == "buffs") > 1 ? " " + (++nb) : "");
                    it.sub = "Buffs ativos · " + forma;
                    foreach (var e in Leitor.efeitos.Where(x => app.MostrarEfeito(g, x.id)).Take(4)) it.icones.Add(app.IconeDoEfeito(e.id));
                }
                else
                {
                    it.titulo = "Magias " + (++nm);
                    it.sub = (g.itens.Count == 1 ? "1 magia" : g.itens.Count + " magias") + " · " + forma;
                    foreach (var m in g.itens.Take(4)) it.icones.Add(Dados.IconeMagia(m.magia));
                }
                if (g == atual) sel = l.Count;
                l.Add(it);
            }
            cartoes.Definir(l, sel);
        }

        void Preencher()
        {
            var g = atual; bool tem = g != null, mag = tem && g.tipo == "magias", eq = tem && g.tipo == "equip";
            segEspacos.Visible = eq;
            foreach (Control c in new Control[] { secAparencia, segOrient, segFundo, passo, opIcone, opTempo, btExcluir }) c.Visible = tem;
            segTecla.Visible = mag; segClique.Visible = mag; grade.Visible = mag; chips.Visible = mag; btMostrarBuffs.Visible = tem && !mag && !eq;
            grade.Bounds = mag ? new Rectangle(316, 172, 466, 186) : new Rectangle(316, 132, 466, 226);
            if (!tem)
            {
                secDireita.Text = "Comece aqui"; dica.Height = 80;
                dica.Text = "Crie um grupo à esquerda: \"+ Magias\" para uma barra com as magias da sua barra do jogo, ou \"+ Buffs\" para os buffs ativos com o tempo que falta.";
                secDireita.Invalidate(); dica.Invalidate(); return;
            }
            segOrient.Indice = g.vertical ? 1 : 0; segFundo.Indice = g.fundo ? 0 : 1; segTecla.Indice = g.tecla ? 0 : 1; segClique.Indice = g.clicavel ? 0 : 1; passo.Valor = g.tamanho; opIcone.Valor = g.opIcone; opTempo.Valor = g.opTempo;
            if (eq)
            {
                secDireita.Text = "Equipamento"; dica.Height = 66;
                segEspacos.Indice = g.espacos == 1 ? 1 : g.espacos == 2 ? 2 : 0;
                var l = Leitor.equipados;
                dica.Text = "Mostra o amuleto e o anel direito equipados, com o tempo (1h, 5m, 30s) ou as cargas que faltam. Troque o item no jogo e ele troca aqui."
                    + (l.Count == 0 ? "" : " Agora: " + string.Join(", ", l.Select(x => Dados.NomeItem(x.id) + (x.fim > 0 ? " (" + Tempo.Curto(x.fim - Leitor.Agora) + ")" : x.cargas >= 0 ? " (" + x.cargas + " cargas)" : ""))) + ".");
            }
            else if (!mag)
            {
                secDireita.Text = "Buffs"; dica.Height = 44;
                int n = app.cfg.efeitos.Count(x => x.mostrar), nc = app.cfg.efeitos.Count(x => !x.conferido);
                dica.Text = "Mostra os buffs ativos com o tempo que falta (1h, 5m, 30s). Quais aparecem e o ícone de cada um ficam na ferramenta de buffs"
                    + (app.cfg.efeitos.Count == 0 ? "." : ": " + n + (n == 1 ? " buff" : " buffs") + " para mostrar" + (nc > 0 ? ", " + nc + " para conferir." : "."));
                btMostrarBuffs.Text = "Abrir a ferramenta de buffs"; btMostrarBuffs.Estilo = Botao.Tipo.Pri; btMostrarBuffs.Enabled = true;
                btMostrarBuffs.Bounds = new Rectangle(316, 160, 300, 42);
            }
            else
            {
                secDireita.Text = "Magias da sua barra do jogo"; dica.Height = 20;
                // só a barra escolhida (a da classe que está jogando), como no remoto
                var barras = Leitor.Barras();
                int conj = app.cfg.conjunto;
                if (barras.Count > 0 && !barras.Any(x => x.Key == conj)) conj = barras[0].Key;
                var lc = new List<Chips.Item>(); int sel = -1;
                foreach (var kv in barras)
                {
                    var cl = Dados.ClasseDaBarra(kv.Value);
                    if (kv.Key == conj) sel = lc.Count;
                    lc.Add(new Chips.Item { texto = "Barra " + (kv.Key + 1), sub = cl != null ? " · " + cl : " · " + kv.Value.Count, dado = kv.Key });
                }
                chips.Definir(lc, sel);
                var barra = Leitor.MagiasDaBarra().Where(a => Convert.ToInt32(a["conjunto"]) == conj).ToList();
                dica.Text = barras.Count == 0 ? "Esperando a barra do jogo (entre com o personagem)…"
                    : barras.Count > 1 ? "Escolha a barra da sua classe e toque nas magias." : "Toque para pôr ou tirar deste grupo.";
                var l = new List<Grade.Item>(); var vistas = new HashSet<int>();
                foreach (var a in barra)
                {
                    int id = Convert.ToInt32(a["magia"]); if (!vistas.Add(id)) continue;
                    l.Add(new Grade.Item { nome = Dados.NomeMagia(id), icone = Dados.IconeMagia(id), tecla = Tecla(a["tecla"] as string, a["mod"] as string), on = g.itens.Any(x => x.magia == id), dado = a });
                }
                foreach (var it in g.itens)   // magias do grupo que não estão nesta barra (para poder tirar)
                    if (vistas.Add(it.magia))
                        l.Add(new Grade.Item { nome = Dados.NomeMagia(it.magia), icone = Dados.IconeMagia(it.magia), tecla = Tecla(it.tecla, it.mod), on = true,
                            dado = new Dictionary<string, object> { { "magia", it.magia }, { "tecla", it.tecla }, { "mod", it.mod } } });
                grade.Vazio = "Abra o jogo e entre com o personagem: as magias da sua barra aparecem aqui.";
                grade.Definir(l);
            }
            foreach (Control c in Controls) c.Invalidate();
        }

        void Alternar(int i)
        {
            var g = atual; if (g == null) return;
            if (g.tipo != "magias") return;
            var a = (Dictionary<string, object>)grade.Itens[i].dado; int id = Convert.ToInt32(a["magia"]);
            var ja = g.itens.FirstOrDefault(x => x.magia == id);
            if (ja != null) g.itens.Remove(ja);
            else g.itens.Add(new ItemMagia { magia = id, tecla = a["tecla"] as string ?? "", mod = a["mod"] as string ?? "" });
            grade.Itens[i].on = ja == null; grade.Invalidate();
            app.Salvar(); app.Redesenhar(g); Cartoes();
        }

        void Mudar(Action<Grupo> f)
        {
            var g = atual; if (g == null) return;
            f(g); app.Salvar(); app.Redesenhar(g); Cartoes(); if (g.tipo == "buffs") Preencher();
        }
    }

    // ---------------- aviso "organizando" por cima do jogo (como a barra #org do remoto) ----------------
    class PilulaOrganizar : FormEscuro
    {
        public PilulaOrganizar(Aplicativo app)
        {
            TopMost = true; StartPosition = FormStartPosition.Manual; ClientSize = new Size(540, 56);
            var t = new Rotulo { Text = "Organizando", Fonte = Tema.Negrito, Bounds = new Rectangle(18, 0, 100, 56) };
            var d = new Rotulo { Text = "Arraste · roda = tamanho · botão direito = opções", Cor = Tema.Mudo, Fonte = Tema.Pequena, Bounds = new Rectangle(116, 0, 316, 56) };
            var b = new Botao { Text = "Pronto", Estilo = Botao.Tipo.Pri, Bounds = new Rectangle(440, 9, 88, 38) };
            b.Click += (a, e) => app.Organizar(false);
            Controls.AddRange(new Control[] { t, d, b });
            Tema.Arrastavel(t, this); Tema.Arrastavel(d, this);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
    }
}
