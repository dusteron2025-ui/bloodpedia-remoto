// Bloodpedia Overlay: barras de magias e buffs por cima do Bloodstone no próprio PC.
//   - Cada grupo é uma janelinha transparente, sempre por cima, que não rouba o foco do jogo.
//   - Magias: escolhidas da barra real do jogo; o clique aperta a mesma tecla no jogo; a recarga é a do jogo (memória).
//   - Buffs: efeitos ativos no personagem, com o tempo que falta (1h, 5m, 30s).
//   - Leitura do jogo SÓ leitura (Barra.cs e Efeitos.cs). Configuração em %LOCALAPPDATA%\BloodpediaOverlay\config.json.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BloodpediaRemoto
{
    // ---------------- configuração ----------------
    class ItemMagia { public int magia; public string tecla = ""; public string mod = ""; }
    class Grupo
    {
        public string id = Guid.NewGuid().ToString("N");
        public string tipo = "magias";           // "magias" ou "buffs"
        public List<ItemMagia> itens = new List<ItemMagia>();
        public bool vertical = false, fundo = true, tecla = true;
        public int opIcone = 100, opTempo = 100;  // opacidade (%) dos ícones (com fundo e tecla) e do número do tempo
        public bool clicavel = false;
        public int espacos = 3;                   // equipamento: 1 = amuleto, 2 = anel direito, 3 = os dois            // magias: o clique usa a magia; senão o mouse atravessa até o jogo (mira das magias)
        public int tamanho = 40, x = -1, y = -1;
        public List<int> ocultos = new List<int>(); // buffs que o usuário não quer ver
        public List<int> mostrar = new List<int>(); // efeitos sem ícone que o usuário quer ver (sem ícone ficam escondidos)
    }
    /** preset: uma arrumação inteira salva com um nome (grupos, formato, posições e a barra do jogo) */
    class Preset { public string nome = ""; public List<Grupo> grupos = new List<Grupo>(); public int conjunto = -1; }
    class Config
    {
        public List<Preset> presets = new List<Preset>();
        public List<EfeitoCfg> efeitos = new List<EfeitoCfg>();
        public string classeBuffs = "";          // classe aberta por último na ferramenta de buffs ("*" = todas) // efeitos vistos no jogo e como mostrar (ferramenta de buffs)
        public string presetAtual = "";          // último preset salvo ou carregado
        public List<Grupo> grupos = new List<Grupo>();
        public bool soComJogo = true;
        public string cliente = "";
        public int conjunto = -1;                // barra do jogo de onde escolher as magias (-1 = a primeira)               // personagem escolhido ("" = automático: o cliente que estiver na frente)            // esconder quando o jogo não está em primeiro plano

        static string Pasta { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaOverlay" + Sufixo); } }
#if TESTE
        public const string Sufixo = "-teste";
#else
        public const string Sufixo = "";
#endif
        static string Arquivo { get { return Path.Combine(Pasta, "config.json"); } }
        public static Config Ler()
        {
            try { if (File.Exists(Arquivo)) return new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(Arquivo)) ?? Nova(); } catch { }
            return Nova();
        }
        static Config Nova()
        {
            var c = new Config();
            c.grupos.Add(new Grupo { tipo = "buffs", fundo = false, tamanho = 34 });
            return c;
        }
        public void Salvar()
        {
            try { Directory.CreateDirectory(Pasta); File.WriteAllText(Arquivo + ".tmp", new JavaScriptSerializer().Serialize(this)); File.Copy(Arquivo + ".tmp", Arquivo, true); File.Delete(Arquivo + ".tmp"); } catch { }
        }
    }

    // ---------------- dados do jogo (ícones e nomes) ----------------
    static class Dados
    {
        static Dictionary<string, Dictionary<string, object>> magias;
        static Dictionary<string, string> iconesMagias;
        static Dictionary<string, Dictionary<string, object>> itens;
        static Dictionary<string, Dictionary<string, object>> efeitos;
        static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>();

        static string Recurso(string nome)
        {
            using (var s = typeof(Dados).Assembly.GetManifestResourceStream(nome))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s)) return r.ReadToEnd();
            }
        }
        static void Carregar()
        {
            if (magias != null) return;
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            magias = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(Recurso("magias.json") ?? "{}");
            iconesMagias = js.Deserialize<Dictionary<string, string>>(Recurso("icones-magias.json") ?? "{}");
            itens = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(Recurso("itens.json") ?? "{}");
            efeitos = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(Recurso("efeitos.json") ?? "{}");
        }
        public static string NomeMagia(int id)
        {
            Carregar(); Dictionary<string, object> d;
            return magias.TryGetValue(id.ToString(), out d) ? d["nome"] as string : "Magia " + id;
        }
        /** classes que usam a magia (da Wiki); vazio = não se sabe */
        public static List<string> Classes(int id)
        {
            Carregar(); Dictionary<string, object> d; object c;
            if (!magias.TryGetValue(id.ToString(), out d) || !d.TryGetValue("classes", out c) || !(c is System.Collections.IEnumerable)) return new List<string>();
            return ((System.Collections.IEnumerable)c).Cast<object>().Select(x => x.ToString()).ToList();
        }
        /** classe de uma barra: a que aparece em mais magias dela (ignora as magias de todas as classes) */
        public static string ClasseDaBarra(IEnumerable<int> magias)
        {
            var conta = new Dictionary<string, int>();
            foreach (var m in magias)
            {
                var cs = Classes(m); if (cs.Count == 0 || cs.Count >= 4) continue;
                foreach (var c in cs) { int n; conta.TryGetValue(c, out n); conta[c] = n + 1; }
            }
            return conta.Count == 0 ? null : conta.OrderByDescending(k => k.Value).First().Key;
        }
/** todos os efeitos conhecidos (da pasta "Efeitos do jogo") */
        public static List<int> IdsEfeitos() { Carregar(); return efeitos.Keys.Select(k => int.Parse(k)).OrderBy(k => k).ToList(); }
public static string DescricaoEfeito(int id)
        {
            Carregar(); Dictionary<string, object> d; object x;
            return efeitos.TryGetValue(id.ToString(), out d) && d.TryGetValue("descricao", out x) ? Convert.ToString(x) : "";
        }
        public static string NomeEfeito(int id)
        {
            Carregar(); Dictionary<string, object> d;
            return efeitos.TryGetValue(id.ToString(), out d) ? d["nome"] as string : "Efeito " + id;
        }
        static Image De64(string chave, string b64)
        {
            Image img;
            if (cache.TryGetValue(chave, out img)) return img;
            try { img = string.IsNullOrEmpty(b64) ? null : Image.FromStream(new MemoryStream(Convert.FromBase64String(b64))); } catch { img = null; }
            cache[chave] = img; return img;
        }
public static Image IconeItem(int id)
        {
            Carregar(); Dictionary<string, object> d;
            return De64("i" + id, itens.TryGetValue(id.ToString(), out d) ? d["icone"] as string : null);
        }
        public static string NomeItem(int id)
        {
            Carregar(); Dictionary<string, object> d;
            return itens.TryGetValue(id.ToString(), out d) ? d["nome"] as string : "Item " + id;
        }
        public static Image IconeMagia(int id)
        {
            Carregar(); Dictionary<string, object> d; string b64 = null;
            if (magias.TryGetValue(id.ToString(), out d) && d.ContainsKey("icone")) iconesMagias.TryGetValue(Convert.ToString(d["icone"]), out b64);
            return De64("m" + id, b64);
        }
/** PNG do ícone de um efeito (para exportar) */
        public static byte[] PngEfeito(int id)
        {
            Carregar(); Dictionary<string, object> d;
            var b64 = efeitos.TryGetValue(id.ToString(), out d) ? d["icone"] as string : null;
            try { return string.IsNullOrEmpty(b64) ? null : Convert.FromBase64String(b64); } catch { return null; }
        }
        public static Image IconeEfeito(int id)
        {
            Carregar(); Dictionary<string, object> d;
            return De64("e" + id, efeitos.TryGetValue(id.ToString(), out d) ? d["icone"] as string : null);
        }
    }

    // ---------------- leitura do jogo em segundo plano ----------------
    static class Leitor
    {
        public class Recarga { public long fim, total; }          // fim em ms deste PC (Environment.TickCount64 não existe no .NET 4)
        public class Efeito { public int id; public long fim, total; } // fim = 0: sem tempo conhecido
        public static volatile Dictionary<int, Recarga> recargas = new Dictionary<int, Recarga>();
        public static volatile List<Efeito> efeitos = new List<Efeito>();
        public class Equip { public int espaco, id, cargas; public long fim; }   // fim = 0: sem tempo
        public static volatile List<Equip> equipados = new List<Equip>();
        public static volatile List<object> barra;                  // conjuntos de atalhos do jogo (Barra.Conjuntos)
        public static volatile string erro;
        public static volatile int pidJogo;
        public static volatile int leituras;                       // quantas vezes os efeitos já foram lidos (deste cliente)
        public static IntPtr janelaJogo;                             // janela principal do cliente escolhido
        public class Cliente { public int pid; public string nome; public IntPtr janela; public override string ToString() { return (nome ?? "Personagem não lido") + "  (PID " + pid + ")"; } }
        public static volatile List<Cliente> clientes = new List<Cliente>();
        public static volatile string escolhido = "";                // nome do personagem escolhido; "" = automático (o cliente que estiver na frente)

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        static string ultimoDiag = "";
        /** diagnóstico: %LOCALAPPDATA%BloodpediaOverlaydiag.txt (o que foi lido do jogo, para conferir) */
        public static void Diag(string s)
        {
            try
            {
                var arq = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaOverlay", "diag.txt");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(arq));
                if (System.IO.File.Exists(arq) && new System.IO.FileInfo(arq).Length > 512 * 1024) System.IO.File.Delete(arq);
                System.IO.File.AppendAllText(arq, DateTime.Now.ToString("dd/MM HH:mm:ss") + "  " + s + Environment.NewLine);
            }
            catch { }
        }

        static void ListarClientes()
        {
            var l = new List<Cliente>();
            foreach (var p in Process.GetProcessesByName("client").OrderBy(x => { try { return x.StartTime; } catch { return DateTime.MaxValue; } }))
            {
                IntPtr j; try { j = p.MainWindowHandle; } catch { j = IntPtr.Zero; }
                if (j == IntPtr.Zero) continue;
                var velho = clientes.FirstOrDefault(x => x.pid == p.Id);
                string nome = Barra.NomePersonagem(p.Id) ?? (velho != null ? velho.nome : null);
                l.Add(new Cliente { pid = p.Id, nome = nome, janela = j });
            }
            var sig = string.Join("; ", l.Select(x => x.ToString()));
            if (sig != string.Join("; ", clientes.Select(x => x.ToString()))) Diag("clientes: " + (sig == "" ? "nenhum" : sig));
            clientes = l;
        }

        static Cliente Escolher()
        {
            var l = clientes; if (l.Count == 0) return null;
            var nome = escolhido;
            if (!string.IsNullOrEmpty(nome))
                return l.FirstOrDefault(x => string.Equals(x.nome, nome, StringComparison.OrdinalIgnoreCase)) ?? l.FirstOrDefault(x => x.pid == pidJogo && x.nome == null);
            // automático: o cliente que estiver na frente; senão continua no atual; senão o primeiro
            uint pf; GetWindowThreadProcessId(GetForegroundWindow(), out pf);
            return l.FirstOrDefault(x => x.pid == pf) ?? l.FirstOrDefault(x => x.pid == pidJogo) ?? l[0];
        }
        static readonly Stopwatch relogio = Stopwatch.StartNew();
        public static long Agora { get { return relogio.ElapsedMilliseconds; } }

        public static void Iniciar()
        {
            var t = new Thread(Laco) { IsBackground = true, Name = "leitor" };
            t.Start();
        }
        static void Laco()
        {
#if TESTE
            Teste(); return;
#endif
            long proxBarra = 0, proxLista = 0;
            while (true)
            {
                try
                {
                    long ag = Agora;
                    if (ag >= proxLista) { ListarClientes(); proxLista = ag + 3000; }
                    var c = Escolher();
                    if (c == null)
                    {
                        pidJogo = 0; janelaJogo = IntPtr.Zero; erro = "O Bloodstone não está aberto";
                        recargas = new Dictionary<int, Recarga>(); efeitos = new List<Efeito>(); barra = null;
                        Thread.Sleep(500); proxLista = 0; continue;
                    }
                    if (c.pid != pidJogo) { barra = null; proxBarra = 0; leituras = 0; efeitos = new List<Efeito>(); }
                    pidJogo = c.pid; janelaJogo = c.janela; Barra.PidAlvo = c.pid;

                    string e; long agora = Agora;
                    var r = Barra.Recargas(out e);
                    var nr = new Dictionary<int, Recarga>();
                    foreach (var kv in r) nr[int.Parse(kv.Key)] = new Recarga { fim = agora + kv.Value[0], total = kv.Value[1] };
                    recargas = nr; erro = e;

                    var ef = Barra.Efeitos(out e);
                    var ne = new List<Efeito>();
                    foreach (var x in ef) ne.Add(new Efeito { id = (int)x[0], fim = x[1] > 0 ? agora + x[1] : 0, total = x[2] });
                    efeitos = ne; leituras++;
                    var eq = new List<Equip>();
                    foreach (var x in Barra.Equipados(out e)) eq.Add(new Equip { espaco = (int)x[0], id = (int)x[1], cargas = (int)x[2], fim = x[3] > 0 ? agora + x[3] : 0 });
                    equipados = eq;
                    var sigEf = string.Join(",", ne.Select(x => x.id)) + "|" + pidJogo;
                    if (sigEf != ultimoDiag) { ultimoDiag = sigEf; Diag("cliente " + pidJogo + (e != null ? " (" + e + ")" : "") + " · efeitos: " + string.Join(", ", ef.Select(x => x[0] + "=" + Tempo.Curto(x[1]) + "/" + x[2] + "ms"))); }

                    if (agora >= proxBarra) { var b = Barra.Conjuntos(out e); if (b != null) barra = b; proxBarra = agora + 5000; }
                }
                catch (Exception ex) { erro = ex.Message; }
                Thread.Sleep(120);
            }
        }

#if TESTE
        // versão de teste: barra, recargas e buffs de mentira, para ver o desenho sem o jogo
        static void Teste()
        {
            var at = new List<object>();
            int[] ms = { 2, 3, 4, 5, 6, 7 }; string[] ts = { "F1", "F2", "F3", "F4", "1", "2" };
            for (int i = 0; i < ms.Length; i++) at.Add(new Dictionary<string, object> { { "slot", i }, { "tecla", ts[i] }, { "mod", i == 5 ? "shift" : "" }, { "magia", ms[i] }, { "nivel", 1 }, { "item", 0 }, { "qtd", -1 } });
            var at2 = new List<object>();
            int[] ms2 = { 40, 41, 42, 43 };
            for (int i = 0; i < ms2.Length; i++) at2.Add(new Dictionary<string, object> { { "slot", i }, { "tecla", "F" + (i + 5) }, { "mod", "" }, { "magia", ms2[i] }, { "nivel", 1 }, { "item", 0 }, { "qtd", -1 } });
            barra = new List<object> { new Dictionary<string, object> { { "id", 0 }, { "atalhos", at } }, new Dictionary<string, object> { { "id", 3 }, { "atalhos", at2 } } };
            erro = "Versão de teste (sem o jogo)";
            while (true)
            {
                long agora = Agora, c = agora % 20000;
                recargas = new Dictionary<int, Recarga> {
                    { 2, new Recarga { fim = agora - c + 6000, total = 6000 } },
                    { 4, new Recarga { fim = agora - c + 19000, total = 19000 } } };
                efeitos = new List<Efeito> {
                    new Efeito { id = 17, fim = agora + 95000 - (agora % 95000), total = 95000 },
                    new Efeito { id = 41, fim = agora + 1800000 - (agora % 60000), total = 1800000 },
                    new Efeito { id = 8, fim = 0 },
                    new Efeito { id = 128, fim = agora + 10000 - (agora % 10000), total = 10000 } };
                if (agora % 20000 > 12000) efeitos = efeitos.Where(x => x.id != 128).ToList(); // a Barreira Arcana vai e volta
                leituras++;
                equipados = new List<Equip> { new Equip { espaco = 0, id = 13258, cargas = 821 - (int)(agora / 3000 % 50) }, new Equip { espaco = 1, id = 13319, fim = agora + 120000 - (agora % 120000) } };
                if (agora % 8000 > 4000) equipados = equipados.Where(x => x.espaco != 1).ToList();
                Thread.Sleep(120);
            }
        }
#endif

/** barras de atalhos do jogo: id -> magias (na ordem da barra) */
        public static List<KeyValuePair<int, List<int>>> Barras()
        {
            var l = new List<KeyValuePair<int, List<int>>>(); var b = barra; if (b == null) return l;
            foreach (Dictionary<string, object> c in b)
            {
                var ms = new List<int>();
                foreach (Dictionary<string, object> a in (System.Collections.IEnumerable)c["atalhos"]) { int m = Convert.ToInt32(a["magia"]); if (m > 0 && !ms.Contains(m)) ms.Add(m); }
                if (ms.Count > 0) l.Add(new KeyValuePair<int, List<int>>(Convert.ToInt32(c["id"]), ms));
            }
            return l;
        }

        /** magias da barra do jogo: (conjunto, slot, magia, tecla, mod) na ordem da barra */
        public static List<Dictionary<string, object>> MagiasDaBarra()
        {
            var l = new List<Dictionary<string, object>>(); var b = barra; if (b == null) return l;
            foreach (Dictionary<string, object> c in b)
                foreach (Dictionary<string, object> a in (System.Collections.IEnumerable)c["atalhos"])
                    if (Convert.ToInt32(a["magia"]) > 0) { var d = new Dictionary<string, object>(a); d["conjunto"] = c["id"]; l.Add(d); }
            return l;
        }
    }

    // ---------------- teclas para o jogo ----------------
    static class Teclado
    {
        [DllImport("user32.dll")] static extern uint SendInput(uint n, INPUT[] i, int tam);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint codigo, uint tipo);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; public int pad1, pad2; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint tipo; public KEYBDINPUT k; }
        const uint CIMA = 0x2, EXT = 0x1;

        static INPUT K(ushort vk, uint f) { return new INPUT { tipo = 1, k = new KEYBDINPUT { vk = vk, scan = (ushort)MapVirtualKey(vk, 0), flags = f } }; }
        static void Enviar(params INPUT[] i) { SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(INPUT))); }

        public static bool JogoNaFrente()
        {
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pid != 0 && pid == Leitor.pidJogo;
        }

        static ushort Vk(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant(); if (n.Length == 0) return 0;
            if (n.Length == 1 && n[0] >= '0' && n[0] <= '9') return (ushort)n[0];
            if (n.Length == 1 && n[0] >= 'a' && n[0] <= 'z') return (ushort)char.ToUpperInvariant(n[0]);
            if (n.Length >= 2 && n[0] == 'f') { int k; if (int.TryParse(n.Substring(1), out k) && k >= 1 && k <= 12) return (ushort)(0x6F + k); }
            switch (n)
            {
                case "space": return 0x20; case "tab": return 0x09; case "enter": return 0x0D;
                case "home": return 0x24; case "end": return 0x23; case "pageup": return 0x21; case "pagedown": return 0x22;
                case "ctrl": return 0x11; case "shift": return 0x10; case "alt": return 0x12;
            }
            return 0;
        }

        /** aperta a tecla do atalho no jogo como um teclado de verdade (segura 45 ms) */
        public static void Tocar(string tecla, string mod)
        {
            ushort vk = Vk(tecla); if (vk == 0) return;
            ushort m = Vk(mod);
            if (!JogoNaFrente())
            {
                var j = Leitor.janelaJogo; if (j == IntPtr.Zero) return;
                Enviar(K(0x12, 0), K(0x12, CIMA)); // destrava o SetForegroundWindow
                SetForegroundWindow(j);
                Thread.Sleep(30);
            }
            uint ext = (vk >= 0x21 && vk <= 0x28) ? EXT : 0;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (m != 0) { Enviar(K(m, 0)); Thread.Sleep(15); }
                Enviar(K(vk, ext)); Thread.Sleep(45); Enviar(K(vk, ext | CIMA));
                if (m != 0) { Thread.Sleep(15); Enviar(K(m, CIMA)); }
            });
        }
    }

    // ---------------- tempo curto: 1h, 5m, 30s ----------------
    static class Tempo
    {
/** cargas em formato curto: 821, 4.9k */
        public static string Cargas(int n) { return n < 10000 ? n.ToString() : (n / 1000) + "k"; }
        public static string Curto(long ms)
        {
            if (ms <= 0) return "";
            long s = (ms + 999) / 1000;               // 0,4 s mostra 1s; nunca mostra 0s
            if (s < 60) return s + "s";
            if (s < 3600) return (s / 60) + "m";      // 1m59s ainda é 1m; 59s já mostra segundos
            return (s / 3600) + "h";
        }
    }

    // ---------------- janela de um grupo ----------------
    class JanelaGrupo : Form
    {
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcTela, ref PONTO pos, ref TAM tam, IntPtr dcFonte, ref PONTO org, int chave, ref MISTURA m, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct PONTO { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct TAM { public int w, h; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct MISTURA { public byte op, flags, alfa, formato; }

        public readonly Grupo g;
        readonly Aplicativo app;
        List<Rectangle> caixas = new List<Rectangle>();  // onde está cada ícone (para o clique)
        List<int> idsDesenhados = new List<int>();        // magia ou efeito de cada caixa
        string assinatura = "";                           // evita redesenhar sem mudança

        public JanelaGrupo(Aplicativo app, Grupo g)
        {
            this.app = app; this.g = g;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            Text = "Bloodpedia Overlay";
            if (g.x < 0 || g.y < 0) { g.x = 60; g.y = 60; } // posição relativa ao canto da janela do jogo
            MouseDown += AoApertar; MouseWheel += AoRolar;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var c = base.CreateParams;
                c.ExStyle |= 0x80000 | 0x8000000 | 0x80; // camadas, não ativa, janela de ferramenta (fica por cima do jogo por ser "dona" dele)
                return c;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE -> não ativar (o jogo continua com o foco)
            base.WndProc(ref m);
        }

        // ---- desenho ----
        // mouse atravessando a janela (WS_EX_TRANSPARENT): o jogo continua vendo o cursor em cima dele,
        // então magias com mira funcionam com o mouse sobre um ícone. Ao organizar, a janela pega o mouse para arrastar.
        [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        bool? atravessando;
        void AjustarMouse()
        {
            bool passar = !app.Organizando && (g.tipo != "magias" || !g.clicavel);
            if (!IsHandleCreated || atravessando == passar) return;
            long ex = GetWindowLongPtr(Handle, -20).ToInt64();
            ex = passar ? ex | 0x20 : ex & ~0x20L;
            SetWindowLongPtr(Handle, -20, (IntPtr)ex);
            atravessando = passar;
        }

        public void Atualizar(bool forcar)
        {
            AjustarMouse();
            int S = Math.Max(20, Math.Min(128, g.tamanho)), gap = Math.Max(2, S / 10), pad = g.fundo ? Math.Max(4, S / 7) : 0;
            bool org = app.Organizando;
            long agora = Leitor.Agora;

            var ids = new List<int>(); var textos = new List<string>(); var fracoes = new List<double>();
            if (g.tipo == "buffs")
            {
                foreach (var e in Leitor.efeitos)
                {
                    if (!app.MostrarEfeito(g, e.id)) continue;
                    long resta = e.fim > 0 ? e.fim - agora : 0;
                    ids.Add(e.id); textos.Add(Tempo.Curto(resta)); fracoes.Add(0);
                }
            }
            else if (g.tipo == "equip")
            {
                var eqs = Leitor.equipados;
                for (int esp = 0; esp < 2; esp++)
                {
                    if ((g.espacos & (1 << esp)) == 0) continue;
                    var e = eqs.FirstOrDefault(x => x.espaco == esp);
                    if (e == null) { ids.Add(-(esp + 1)); textos.Add(""); fracoes.Add(0); continue; } // nada equipado neste espaço
                    string t = e.fim > 0 ? Tempo.Curto(e.fim - agora) : e.cargas >= 0 ? Tempo.Cargas(e.cargas) : "";
                    ids.Add(e.id); textos.Add(t); fracoes.Add(0);
                }
            }
            else
            {
                var rec = Leitor.recargas;
                foreach (var it in g.itens)
                {
                    Leitor.Recarga r; long resta = 0; double f = 0;
                    if (rec.TryGetValue(it.magia, out r)) { resta = r.fim - agora; if (resta > 0 && r.total > 0) f = Math.Min(1, resta / (double)r.total); }
                    ids.Add(it.magia); textos.Add(resta > 0 ? Tempo.Curto(resta) : ""); fracoes.Add(resta > 0 ? f : 0);
                }
            }

            int n = ids.Count, vis = Math.Max(n, org ? 1 : 0);
            string sig = string.Join(",", ids) + "|" + string.Join(",", textos) + "|" + string.Join(",", fracoes.Select(f => Math.Round(f * 60))) + "|" + org + S + g.vertical + g.fundo + g.tecla + g.opIcone + "/" + g.opTempo;
            if (!forcar && sig == assinatura) return;
            assinatura = sig;

            int w = vis == 0 ? 1 : pad * 2 + (g.vertical ? S : vis * S + (vis - 1) * gap);
            int h = vis == 0 ? 1 : pad * 2 + (g.vertical ? vis * S + (vis - 1) * gap : S);
            if (org) { w = Math.Max(w, 60); h = Math.Max(h, 24); }

            using (var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var gr = Graphics.FromImage(bmp))
            using (var bmpT = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var grT = Graphics.FromImage(bmpT))
            using (var fim = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var grF = Graphics.FromImage(fim))
            {
                foreach (var x in new[] { gr, grT, grF })
                {
                    x.SmoothingMode = SmoothingMode.AntiAlias; x.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    x.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; x.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    x.Clear(Color.Transparent);
                }

                if (g.fundo && vis > 0)
                    using (var p = Redondo(new Rectangle(0, 0, w - 1, h - 1), Math.Max(6, S / 4)))
                    using (var b = new SolidBrush(Color.FromArgb(200, 14, 16, 12)))
                    using (var c = new Pen(Color.FromArgb(70, 198, 240, 74), 1))
                    { gr.FillPath(b, p); gr.DrawPath(c, p); }

                caixas = new List<Rectangle>(); idsDesenhados = ids;
                for (int i = 0; i < n; i++)
                {
                    var cx = g.vertical ? new Rectangle(pad, pad + i * (S + gap), S, S) : new Rectangle(pad + i * (S + gap), pad, S, S);
                    caixas.Add(cx);
                    Icone(gr, grT, cx, ids[i], textos[i], fracoes[i], S);
                }

                Camada(grF, bmp, g.opIcone); Camada(grF, bmpT, g.opTempo);
                // o contorno de organizar fica sempre visível
                if (org)
                {
                    using (var p = new Pen(Color.FromArgb(230, 198, 240, 74), 2) { DashStyle = DashStyle.Dash })
                        grF.DrawRectangle(p, 1, 1, w - 3, h - 3);
                    if (n == 0)
                        using (var f = new Font("Segoe UI", 8f, FontStyle.Bold))
                        using (var b = new SolidBrush(Color.FromArgb(230, 198, 240, 74)))
                            grF.DrawString(g.tipo == "buffs" ? "Buffs" : g.tipo == "equip" ? "Equip." : "Magias", f, b, 6, 5);
                }
                Pintar(fim);
            }
        }

        /** desenha uma camada com a opacidade pedida (10% a 100%) */
        static void Camada(Graphics g, Bitmap b, int op)
        {
            op = Math.Max(10, Math.Min(100, op));
            if (op >= 100) { g.DrawImageUnscaled(b, 0, 0); return; }
            var m = new System.Drawing.Imaging.ColorMatrix { Matrix33 = op / 100f };
            using (var a = new System.Drawing.Imaging.ImageAttributes())
            {
                a.SetColorMatrix(m);
                g.DrawImage(b, new Rectangle(0, 0, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, a);
            }
        }

        void Icone(Graphics gr, Graphics grT, Rectangle cx, int id, string texto, double fracao, int S)
        {
            int raio = Math.Max(4, S / 6);
            if (g.tipo == "equip")
            {
                // quadro escuro atrás do item, como o espaço do inventário (o ícone se destaca sobre o jogo)
                using (var p = Redondo(cx, raio))
                using (var b = new SolidBrush(Color.FromArgb(240, 8, 9, 7)))
                    gr.FillPath(b, p);
                if (id < 0)
                {
                    // nada equipado: borda vermelha, ✕ e o nome do espaço, bem visível
                    var dentro = Rectangle.Inflate(cx, -1, -1);
                    using (var p = Redondo(dentro, raio))
                    using (var b = new SolidBrush(Color.FromArgb(70, 255, 60, 60)))
                    using (var c = new Pen(Color.FromArgb(255, 255, 80, 80), Math.Max(2f, S / 18f)))
                    { gr.FillPath(b, p); gr.DrawPath(c, p); }
                    float m = S * 0.30f; var cxm = new PointF(cx.X + cx.Width / 2f, cx.Y + cx.Height * 0.40f);
                    using (var c = new Pen(Color.FromArgb(255, 255, 90, 90), Math.Max(2.5f, S / 12f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        gr.DrawLine(c, cxm.X - m / 2, cxm.Y - m / 2, cxm.X + m / 2, cxm.Y + m / 2);
                        gr.DrawLine(c, cxm.X + m / 2, cxm.Y - m / 2, cxm.X - m / 2, cxm.Y + m / 2);
                    }
                    Contorno(grT, id == -1 ? "sem amul." : "sem anel", new Rectangle(cx.X - 6, cx.Y + cx.Height / 2, cx.Width + 12, cx.Height / 2), S * 0.21f, ContentAlignment.MiddleCenter, Color.FromArgb(255, 255, 120, 120));
                    return;
                }
            }
            using (var forma = Redondo(cx, raio))
            {
                var img = g.tipo == "buffs" ? app.IconeDoEfeito(id) : g.tipo == "equip" ? Dados.IconeItem(id) : Dados.IconeMagia(id);
                var antes = gr.Clip; gr.SetClip(forma);
                if (img != null) gr.DrawImage(img, cx);
                else using (var b = new SolidBrush(Color.FromArgb(230, 36, 40, 32))) gr.FillRectangle(b, cx);
                // recarga: escurece a parte que falta, como no jogo
                if (fracao > 0)
                    using (var b = new SolidBrush(Color.FromArgb(165, 0, 0, 0)))
                        gr.FillPie(b, cx.X - S / 2, cx.Y - S / 2, S * 2, S * 2, -90, (float)(360 * fracao));
                gr.Clip = antes;
                using (var p = new Pen(Color.FromArgb(150, 0, 0, 0), 1)) gr.DrawPath(p, forma);
            }
            if (g.tipo == "magias" && g.tecla)
            {
                var it = g.itens.FirstOrDefault(x => x.magia == id);
                if (it != null && it.tecla != "") Contorno(gr, (it.mod != "" ? it.mod.Substring(0, 1).ToUpper() + "+" : "") + it.tecla, cx, S * 0.24f, ContentAlignment.BottomRight, Color.FromArgb(235, 235, 235));
            }
            if (texto != "") Contorno(grT, texto, cx, g.tipo == "buffs" ? S * 0.34f : g.tipo == "equip" ? S * 0.30f : S * 0.38f, ContentAlignment.MiddleCenter, Color.White);
        }

        static void Contorno(Graphics gr, string s, Rectangle cx, float px, ContentAlignment onde, Color cor)
        {
            using (var p = new GraphicsPath())
            using (var fam = new FontFamily("Segoe UI"))
            {
                var fmt = new StringFormat();
                fmt.Alignment = onde == ContentAlignment.BottomRight ? StringAlignment.Far : StringAlignment.Center;
                fmt.LineAlignment = onde == ContentAlignment.BottomRight ? StringAlignment.Far : StringAlignment.Center;
                var r = new RectangleF(cx.X + 1, cx.Y, cx.Width - 3, cx.Height - 1);
                p.AddString(s, fam, (int)FontStyle.Bold, Math.Max(7f, px), r, fmt);
                using (var c = new Pen(Color.FromArgb(230, 0, 0, 0), Math.Max(2.2f, px / 5f)) { LineJoin = LineJoin.Round }) gr.DrawPath(c, p);
                using (var b = new SolidBrush(cor)) gr.FillPath(b, p);
            }
        }

        static GraphicsPath Redondo(Rectangle r, int raio)
        {
            var p = new GraphicsPath(); int d = raio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        void Pintar(Bitmap bmp)
        {
            IntPtr tela = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(tela), hb = bmp.GetHbitmap(Color.FromArgb(0)), velho = SelectObject(mem, hb);
            try
            {
                var tam = new TAM { w = bmp.Width, h = bmp.Height }; var org = new PONTO(); var pos = new PONTO { x = Left, y = Top };
                var mis = new MISTURA { op = 0, flags = 0, alfa = 255, formato = 1 };
                UpdateLayeredWindow(Handle, tela, ref pos, ref tam, mem, ref org, 0, ref mis, 2);
            }
            finally { SelectObject(mem, velho); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, tela); }
        }

        // ---- mouse ----
        int Indice(Point p) { for (int i = 0; i < caixas.Count; i++) if (caixas[i].Contains(p)) return i; return -1; }

        void AoApertar(object s, MouseEventArgs e)
        {
            int i = Indice(e.Location);
            if (app.Organizando)
            {
                if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); var o = app.Origem; g.x = Left - o.X; g.y = Top - o.Y; app.Salvar(); }
                else if (e.Button == MouseButtons.Right) MenuGrupo(i).Show(this, e.Location);
                return;
            }
            if (e.Button != MouseButtons.Left || i < 0 || g.tipo != "magias" || i >= g.itens.Count) return;
            var it = g.itens[i];
            Teclado.Tocar(it.tecla, it.mod);
        }

        void AoRolar(object s, MouseEventArgs e)
        {
            if (!app.Organizando) return;
            g.tamanho = Math.Max(20, Math.Min(128, g.tamanho + (e.Delta > 0 ? 2 : -2)));
            app.Salvar(); Atualizar(true);
        }

        ContextMenuStrip MenuGrupo(int i)
        {
            var m = new ContextMenuStrip(); MenuEscuro.Aplicar(m);
            m.Items.Add(g.vertical ? "Deixar na horizontal" : "Deixar na vertical", null, (a, b) => { g.vertical = !g.vertical; app.Salvar(); Atualizar(true); });
            m.Items.Add(g.fundo ? "Tirar o fundo" : "Pôr fundo", null, (a, b) => { g.fundo = !g.fundo; app.Salvar(); Atualizar(true); });
            if (g.tipo == "magias")
            {
                m.Items.Add(g.tecla ? "Esconder as teclas" : "Mostrar as teclas", null, (a, b) => { g.tecla = !g.tecla; app.Salvar(); Atualizar(true); });
                m.Items.Add(new ToolStripMenuItem("Clique no ícone usa a magia", null, (a, b) => { g.clicavel = !g.clicavel; app.Salvar(); Atualizar(true); }) { Checked = g.clicavel });
                if (i >= 0 && i < g.itens.Count && g.itens.Count > 1)
                {
                    var it = g.itens[i];
                    m.Items.Add("Separar \"" + Dados.NomeMagia(it.magia) + "\"", null, (a, b) => app.Separar(this, it));
                    m.Items.Add("Tirar \"" + Dados.NomeMagia(it.magia) + "\"", null, (a, b) => { g.itens.Remove(it); app.Salvar(); Atualizar(true); });
                }
            }
            else if (g.tipo == "buffs" && i >= 0 && i < idsDesenhados.Count)
            {
                int id = idsDesenhados[i];
                m.Items.Add("Não mostrar \"" + app.NomeDoEfeito(id) + "\"", null, (a, b) => { g.ocultos.Add(id); app.Salvar(); Atualizar(true); });
            }
            m.Items.Add("Tamanho: role a roda do mouse em cima").Enabled = false;
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Configurar…", null, (a, b) => app.AbrirConfig(g));
            m.Items.Add(new ToolStripMenuItem("Excluir este grupo", null, (a, b) => app.Excluir(this)) { ForeColor = Tema.Vermelho });
            return m;
        }

        [DllImport("user32.dll")] static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int hh, uint f);
        IntPtr dono = IntPtr.Zero;
        bool? topo; // por cima de tudo enquanto o jogo está na frente (o jogo tem mais de uma janela: a dona sozinha não basta)
        /** prende ao cliente do jogo: a janela do jogo vira a "dona" (fica logo acima dela) e a posição acompanha o jogo */
        public void Prender(IntPtr jogo, Point origem, bool sempreTopo)
        {
            if (!IsHandleCreated) CreateHandle();
            if (jogo != dono) { SetWindowLongPtr(Handle, -8, jogo); dono = jogo; }
            int x = origem.X + g.x, y = origem.Y + g.y;
            const uint SEM_TAM = 0x1, SEM_MOVER = 0x2, SEM_ORDEM = 0x4, SEM_ATIVAR = 0x10;
            if (topo != sempreTopo) { SetWindowPos(Handle, (IntPtr)(sempreTopo ? -1 : -2), 0, 0, 0, 0, SEM_TAM | SEM_MOVER | SEM_ATIVAR); topo = sempreTopo; }
            if (Left != x || Top != y) SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, SEM_TAM | SEM_ORDEM | SEM_ATIVAR);
        }
        public void Mostrar(bool sim)
        {
            if (sim && !Visible) { Show(); Atualizar(true); }
            else if (!sim && Visible) Hide();
        }
    }
}
