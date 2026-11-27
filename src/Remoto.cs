// Bloodpedia Remoto (protótipo): jogar Bloodstone pelo celular.
//   - Servidor HTTP (porta 8787) que entrega a página do celular e a página "host" (só no próprio PC).
//   - A página host (aberta no Edge/Chrome do PC) captura a janela do jogo e envia o vídeo por WebRTC.
//   - Sinalização WebRTC por /sinal (POST) e /eventos (SSE). Tudo exige o PIN mostrado nesta janela.
//   - /entrada recebe toques e teclas do celular e aplica SÓ na janela do Bloodstone (SendInput).
// Roda como administrador porque o jogo roda como administrador (o Windows bloqueia entrada de um nível mais baixo).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace BloodpediaRemoto
{
    static class Programa
    {
#if TESTE
        const int PORTA = 8788; // teste: não briga com o programa de verdade
#else
        const int PORTA = 8787;
#endif
        static string PIN;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        // fila de mensagens de sinalização para cada lado ("host" = PC, "celular")
        static readonly Dictionary<string, BlockingCollection<string>> filas = new Dictionary<string, BlockingCollection<string>> {
            { "host", new BlockingCollection<string>() }, { "celular", new BlockingCollection<string>() } };
        static int errosPin;

        static void Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.Title = "Bloodpedia Remoto";
            var r = new byte[4]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(r);
            PIN = (BitConverter.ToUInt32(r, 0) % 900000 + 100000).ToString();
#if TESTE
            PIN = "123456"; // versão de teste: só localhost, sem administrador
#endif

            var http = new HttpListener();
#if TESTE
            http.Prefixes.Add("http://localhost:" + PORTA + "/");
#else
            http.Prefixes.Add("http://+:" + PORTA + "/");
#endif
            try { http.Start(); }
            catch (Exception e) { Console.WriteLine("Não deu para abrir a porta " + PORTA + ": " + e.Message + "\nAbra como administrador."); Console.ReadLine(); return; }

            Console.WriteLine("=== Bloodpedia Remoto (protótipo) ===\n");
            Console.WriteLine("PIN: " + PIN + "\n");
            var ips = IpsLocais().ToList();
            // Tailscale usa a faixa 100.64.0.0/10: é o endereço para jogar fora de casa
            var ts = ips.Where(EhTailscale).ToList();
            if (ts.Count > 0)
            {
                Console.WriteLine("Fora de casa (Tailscale ligado no celular), abra no Chrome:");
                foreach (var ip in ts) Console.WriteLine("   http://" + ip + ":" + PORTA + "/");
                Console.WriteLine();
            }
            else Console.WriteLine("(Tailscale não encontrado neste PC: só dá para conectar pela mesma rede Wi-Fi.)\n");
            Console.WriteLine("Na mesma rede Wi-Fi de casa:");
            foreach (var ip in ips.Where(x => !EhTailscale(x))) Console.WriteLine("   http://" + ip + ":" + PORTA + "/");
            Console.WriteLine("\nUma janela do Edge abre e transmite a janela do Bloodstone (abra o jogo antes).");
            Console.WriteLine("Para encerrar, feche esta janela.\n");
#if !TESTE
            LerCaptura();
            AbrirTransmissao("http://localhost:" + PORTA + "/host?pin=" + PIN + "&auto=1");
#endif

            while (true)
            {
                HttpListenerContext c;
                try { c = http.GetContext(); } catch { break; }
                ThreadPool.QueueUserWorkItem(_ => { try { Atender(c); } catch (Exception e) { Log("erro: " + e.Message); try { c.Response.Abort(); } catch { } } });
            }
        }

        static bool EhTailscale(string ip)
        {
            var p = ip.Split('.').Select(int.Parse).ToArray();
            return p[0] == 100 && p[1] >= 64 && p[1] <= 127;
        }

        // Abre um Edge só para a transmissão (perfil próprio), já com duas opções:
        //  - escolhe sozinho a janela cujo título tem "BloodStone" (não precisa clicar na lista de janelas);
        //  - mostra os endereços reais da rede no WebRTC (sem isso o vídeo não acha o caminho pela rede do Tailscale).
        // Captura: "janela" = só a janela do jogo (funciona mesmo coberta); "tela" = a tela inteira, que mostra também
        // as janelas separadas do jogo (bolsa, mapa, inventário, captcha), mas o jogo precisa estar visível no PC.
        public static string Captura = "janela";
        static string urlTransmissao;
        static string ArqCaptura { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaRemoto", "captura.txt"); } }
        static void LerCaptura() { try { var s = File.ReadAllText(ArqCaptura).Trim(); if (s == "tela" || s == "janela") Captura = s; } catch { } }
        static void TrocarCaptura(string modo)
        {
            Captura = modo;
            try { File.WriteAllText(ArqCaptura, modo); } catch { }
            // fecha o Edge da transmissão e abre de novo, já escolhendo a fonte certa
            // (a janela da transmissão tem o título da página host; fechar o processo dela fecha esse Edge inteiro)
            foreach (var p in Process.GetProcessesByName("msedge"))
                try { if (p.MainWindowTitle.IndexOf("Bloodpedia Remoto", StringComparison.OrdinalIgnoreCase) >= 0) p.Kill(); } catch { }
            Thread.Sleep(1500);
            AbrirTransmissao(urlTransmissao);
            Log("captura: " + modo);
        }

        static void AbrirTransmissao(string url)
        {
            urlTransmissao = url;
            var progs = new[] {
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe"),
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe"),
                Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Google\Chrome\Application\chrome.exe") };
            var exe = progs.FirstOrDefault(File.Exists);
            if (exe == null) { try { Process.Start(url); } catch { } Console.WriteLine("Edge não encontrado: escolha a janela do jogo na página que abriu."); return; }
            var perfil = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaRemoto", "navegador");
            Directory.CreateDirectory(perfil);
            // em inglês o nome da tela inteira é sempre "Entire screen" (assim a escolha automática funciona);
            // e a transmissão não pode desacelerar quando a janela do Edge fica escondida ou minimizada
            var fonte = Captura == "tela" ? "\"Entire screen\"" : "BloodStone";
            var args = "--user-data-dir=\"" + perfil + "\" --no-first-run --no-default-browser-check --lang=en-US" +
                       " --auto-select-desktop-capture-source=" + fonte + " --disable-features=WebRtcHideLocalIpsWithMdns,CalculateNativeWinOcclusion" +
                       " --disable-backgrounding-occluded-windows --disable-renderer-backgrounding --disable-background-timer-throttling" +
                       " --window-size=620,560 --app=\"" + url + (Captura == "tela" ? "&tela=1" : "") + "\"";
            try { Process.Start(exe, args); } catch (Exception e) { Console.WriteLine("Não deu para abrir o Edge: " + e.Message); }
            // na captura da tela inteira, a janelinha da transmissão apareceria no vídeo e cobriria o jogo: minimiza
            if (Captura == "tela")
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    for (int i = 0; i < 20; i++)
                    {
                        Thread.Sleep(1000);
                        foreach (var p in Process.GetProcessesByName("msedge"))
                            try { if (p.MainWindowTitle.IndexOf("Bloodpedia Remoto", StringComparison.OrdinalIgnoreCase) >= 0 && i >= 4) { ShowWindow(p.MainWindowHandle, 6); return; } } catch { }
                    }
                });
        }
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

        static IEnumerable<string> IpsLocais()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString());
        }
        static void Log(string s) { Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); }

        static void Atender(HttpListenerContext c)
        {
            var req = c.Request; var res = c.Response; var caminho = req.Url.AbsolutePath.TrimEnd('/');
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["X-Content-Type-Options"] = "nosniff";
            if (caminho == "" || caminho == "/celular") { Enviar(res, "text/html; charset=utf-8", Recurso("celular.html")); return; }
            if (caminho == "/manifest.webmanifest") { Enviar(res, "application/manifest+json", Recurso("manifest.webmanifest")); return; }
            if (caminho == "/icone.png") { EnviarBytes(res, "image/png", RecursoBytes("icone.png")); return; }

            // tudo daqui para baixo exige o PIN (no endereço ou no cabeçalho X-Pin)
            var pin = req.QueryString["pin"] ?? req.Headers["X-Pin"];
            if (pin != PIN && !Aparelhos.Valido(pin))
            {
                if (Interlocked.Increment(ref errosPin) > 30) Thread.Sleep(2000); // freia quem tenta adivinhar
                res.StatusCode = 401; Enviar(res, "text/plain; charset=utf-8", "PIN incorreto"); return;
            }
            if (caminho == "/parear" && req.HttpMethod == "POST")
            {
                // troca o PIN (que muda a cada abertura) por uma chave fixa deste aparelho: o celular não pede mais PIN
                if (pin != PIN) { res.StatusCode = 403; res.Close(); return; }
                var chave = Aparelhos.Novo(req.QueryString["nome"] ?? "celular");
                Log("aparelho pareado: " + (req.QueryString["nome"] ?? "celular"));
                EnviarJson(res, new Dictionary<string, object> { { "chave", chave } }); return;
            }
            if (caminho == "/host")
            {
                if (!IPAddress.IsLoopback(req.RemoteEndPoint.Address)) { res.StatusCode = 403; res.Close(); return; } // a transmissão só sai deste PC
                Enviar(res, "text/html; charset=utf-8", Recurso("host.html")); return;
            }
            if (caminho == "/sinal" && req.HttpMethod == "POST")
            {
                var para = req.QueryString["para"]; string corpo; using (var s = new StreamReader(req.InputStream, Encoding.UTF8)) corpo = s.ReadToEnd();
                if (para == null || !filas.ContainsKey(para) || corpo.Length > 200000) { res.StatusCode = 400; res.Close(); return; }
                lock (filas)
                {
                    var f = filas[para];
                    if (corpo.Contains("\"tipo\":\"oi\"")) { string x; while (f.TryTake(out x)) { } } // celular novo: limpa sinais velhos
                    if (f.Count < 200) f.Add(corpo);
                }
                res.StatusCode = 204; res.Close(); return;
            }
            if (caminho == "/eventos")
            {
                var papel = req.QueryString["papel"]; if (papel == null || !filas.ContainsKey(papel)) { res.StatusCode = 400; res.Close(); return; }
                res.ContentType = "text/event-stream"; res.SendChunked = true;
                var w = new StreamWriter(res.OutputStream, new UTF8Encoding(false)) { AutoFlush = true };
                // só a conexão mais nova de cada lado recebe: uma conexão antiga (celular que recarregou, trocou o PIN…)
                // não pode mais "roubar" as mensagens. Cada conexão tem sua fila; a nova herda o que estava pendente.
                var minha = new BlockingCollection<string>();
                lock (filas)
                {
                    var velha = filas[papel]; string x;
                    while (velha.TryTake(out x)) minha.Add(x);
                    velha.CompleteAdding(); filas[papel] = minha;
                }
                Log(papel + " conectado");
                try
                {
                    w.Write(": ok\n\n");
                    while (true)
                    {
                        string m;
                        if (minha.TryTake(out m, 15000))
                        {
                            try { w.Write("data: " + m.Replace("\n", "") + "\n\n"); }
                            catch { lock (filas) { var f = filas[papel]; if (!f.IsAddingCompleted) f.Add(m); } throw; } // não perde a mensagem
                        }
                        else if (minha.IsCompleted)
                        {
                            // outra conexão assumiu: avisa esta para ela não ficar reconectando e tomando de volta
                            try { w.Write("data: {\"tipo\":\"substituido\"}\n\n"); } catch { }
                            break;
                        }
                        else w.Write(": ping\n\n");
                    }
                    Log(papel + " substituído por uma conexão nova");
                }
                catch { Log(papel + " desconectado"); }
                try { res.Close(); } catch { }
                return;
            }
            if (caminho == "/entrada" && req.HttpMethod == "POST")
            {
                string corpo; using (var s = new StreamReader(req.InputStream, Encoding.UTF8)) corpo = s.ReadToEnd();
                if (corpo.Length < 20000)
                {
                    var lista = Json.Deserialize<List<Dictionary<string, object>>>(corpo);
                    foreach (var e in lista) Entrada.Aplicar(e);
                }
                res.StatusCode = 204; res.Close(); return;
            }
            if (caminho == "/barra") { EnviarJson(res, MontarBarra()); return; }
            if (caminho == "/recargas")
            {
                // recarga real (a mesma da barra do jogo): { id da magia: [ms restantes, ms total] }
                string erro; var rc = Barra.Recargas(out erro);
                EnviarJson(res, new Dictionary<string, object> { { "ok", erro == null }, { "rec", rc } }); return;
            }
            if (caminho == "/diag" && req.HttpMethod == "POST")
            {
                // diagnóstico da conexão: o celular conta cada passo (sinal aberto, oferta, vídeo, erros) e fica em diag.txt
                string corpo; using (var s = new StreamReader(req.InputStream, Encoding.UTF8)) corpo = s.ReadToEnd();
                if (corpo.Length > 4000) corpo = corpo.Substring(0, 4000);
                var arq = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaRemoto", "diag.txt");
                lock (filas)
                {
                    try { if (File.Exists(arq) && new FileInfo(arq).Length > 300000) File.Delete(arq); } catch { }
                    File.AppendAllText(arq, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + corpo.Replace("\r", " ").Replace("\n", " ") + "\r\n", new UTF8Encoding(false));
                }
                res.StatusCode = 204; res.Close(); return;
            }
            if (caminho == "/captura")
            {
                // GET: modo atual · POST ?modo=tela|janela: troca e reabre a transmissão
                var modo = req.QueryString["modo"];
                if (req.HttpMethod == "POST" && (modo == "tela" || modo == "janela") && modo != Captura)
                    ThreadPool.QueueUserWorkItem(_ => TrocarCaptura(modo));
                EnviarJson(res, new Dictionary<string, object> { { "ok", true }, { "modo", req.HttpMethod == "POST" && (modo == "tela" || modo == "janela") ? modo : Captura } }); return;
            }
            if (caminho == "/magias")
            {
                // magias do personagem (inclusive as que não estão na barra): [{ magia, nome, icone, recargas }]
                Dados(); string erro; var ids = Barra.MagiasConhecidas(out erro);
                var l = new List<object>();
                foreach (var id in ids)
                {
                    Dictionary<string, object> d; if (!magias.TryGetValue(id.ToString(), out d)) continue;
                    l.Add(new Dictionary<string, object> { { "magia", (int)id }, { "nome", d["nome"] }, { "icone", "/ic/m" + d["icone"] }, { "classes", d.ContainsKey("classes") ? d["classes"] : new object[0] },
                        { "recargas", ((System.Collections.ArrayList)d["niveis"]).Cast<Dictionary<string, object>>().Select(x => x["recargaMs"]).ToList() } });
                }
                EnviarJson(res, new Dictionary<string, object> { { "ok", erro == null }, { "magias", l } }); return;
            }
            if (caminho == "/qtd")
            {
                var ids = (req.QueryString["itens"] ?? "").Split(',').Select(s => { uint v; return uint.TryParse(s, out v) ? v : 0; }).Where(v => v > 0);
                string erro; var q = Barra.Quantidades(ids, out erro);
                EnviarJson(res, new Dictionary<string, object> { { "ok", erro == null }, { "qtd", q } }); return;
            }
            if (caminho.StartsWith("/ic/"))
            {
                // ícones: /ic/m<número do ícone da magia> ou /ic/i<id do item>
                var nome = caminho.Substring(4); string b64 = null; int n;
                if (nome.Length > 1 && int.TryParse(nome.Substring(1), out n))
                {
                    Dados();
                    if (nome[0] == 'm') iconesMagias.TryGetValue(n.ToString(), out b64);
                    else if (nome[0] == 'i') { Dictionary<string, object> it; if (itens.TryGetValue(n.ToString(), out it)) b64 = it["icone"] as string; }
                }
                if (string.IsNullOrEmpty(b64)) { res.StatusCode = 404; res.Close(); return; }
                res.Headers["Cache-Control"] = "private, max-age=86400";
                EnviarBytes(res, "image/png", Convert.FromBase64String(b64)); return;
            }
            res.StatusCode = 404; res.Close();
        }

        // ---------------- barra de atalhos do jogo ----------------
        static Dictionary<string, Dictionary<string, object>> magias, itens; static Dictionary<string, string> iconesMagias;
        static readonly object travaDados = new object();
        static void Dados()
        {
            lock (travaDados)
            {
                if (magias != null) return;
                var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                magias = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(Recurso("magias.json"));
                itens = js.Deserialize<Dictionary<string, Dictionary<string, object>>>(Recurso("itens.json"));
                iconesMagias = js.Deserialize<Dictionary<string, string>>(Recurso("icones-magias.json"));
            }
        }
        // conjuntos de atalhos com nome, ícone e tempo de recarga de cada atalho
        static object MontarBarra()
        {
            Dados();
            string erro; var lista = Barra.Conjuntos(out erro);
            if (lista == null) return new Dictionary<string, object> { { "ok", false }, { "erro", erro } };
            foreach (Dictionary<string, object> c in lista)
                foreach (Dictionary<string, object> a in (List<object>)c["atalhos"])
                {
                    int mg = (int)a["magia"], it = (int)a["item"];
                    Dictionary<string, object> d;
                    if (mg != 0 && magias.TryGetValue(mg.ToString(), out d))
                    {
                        a["nome"] = d["nome"]; a["tipo"] = "magia"; a["icone"] = "/ic/m" + d["icone"];
                        a["recargas"] = ((System.Collections.ArrayList)d["niveis"]).Cast<Dictionary<string, object>>().Select(x => x["recargaMs"]).ToList();
                    }
                    else if (it != 0)
                    {
                        a["tipo"] = "item"; a["nome"] = "Item " + it;
                        if (itens.TryGetValue(it.ToString(), out d)) { a["nome"] = d["nome"]; a["tipo"] = d["tipo"]; if (!string.IsNullOrEmpty(d["icone"] as string)) a["icone"] = "/ic/i" + it; }
                    }
                    else { a["tipo"] = "magia"; a["nome"] = "Magia " + mg; }
                }
            return new Dictionary<string, object> { { "ok", true }, { "conjuntos", lista } };
        }
        static void EnviarJson(HttpListenerResponse r, object o) { Enviar(r, "application/json; charset=utf-8", new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o)); }

        static string Recurso(string nome) { return Encoding.UTF8.GetString(RecursoBytes(nome)); }
        static byte[] RecursoBytes(string nome)
        {
            using (var s = typeof(Programa).Assembly.GetManifestResourceStream(nome)) using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }
        static void Enviar(HttpListenerResponse r, string tipo, string texto) { EnviarBytes(r, tipo, Encoding.UTF8.GetBytes(texto)); }
        static void EnviarBytes(HttpListenerResponse r, string tipo, byte[] b) { r.ContentType = tipo; r.ContentLength64 = b.Length; r.OutputStream.Write(b, 0, b.Length); r.Close(); }
    }

    // ---------------- aparelhos pareados ----------------
    // Chaves aleatórias (32 bytes) guardadas em %LOCALAPPDATA%\BloodpediaRemoto\aparelhos.txt: "chave<TAB>nome<TAB>data".
    // Para desparear todos, apague esse arquivo.
    static class Aparelhos
    {
        static readonly string arq = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BloodpediaRemoto", "aparelhos.txt");
        static HashSet<string> chaves;
        static readonly object trava = new object();
        static void Carregar()
        {
            if (chaves != null) return;
            chaves = new HashSet<string>();
            try { foreach (var l in File.ReadAllLines(arq)) { var c = l.Split('\t')[0].Trim(); if (c.Length == 64) chaves.Add(c); } } catch { }
        }
        public static bool Valido(string c)
        {
            if (string.IsNullOrEmpty(c) || c.Length != 64) return false;
            lock (trava) { Carregar(); return chaves.Contains(c); }
        }
        public static string Novo(string nome)
        {
            var b = new byte[32]; using (var g = RandomNumberGenerator.Create()) g.GetBytes(b);
            var c = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
            nome = Regex.Replace(nome ?? "", @"[\t\r\n]", " "); if (nome.Length > 40) nome = nome.Substring(0, 40);
            lock (trava)
            {
                Carregar(); chaves.Add(c);
                Directory.CreateDirectory(Path.GetDirectoryName(arq));
                File.AppendAllText(arq, c + "\t" + nome + "\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + Environment.NewLine);
            }
            return c;
        }
    }

    // ---------------- entrada no jogo ----------------
    // Eventos do celular (coordenadas de 0 a 1 em relação à janela capturada):
    //   { t:"clique", x, y, botao:"esq"|"dir" }   { t:"arrastar", x, y, x2, y2 }   { t:"mover", x, y }
    //   { t:"tecla", tecla:"F1"|"1"|"Up"…, mod:"ctrl"|"shift"|"alt"|"", acao:"tocar"|"baixo"|"cima" }   { t:"texto", s:"oi" }
    static class Entrada
    {
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int tam);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int tam);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNIAO { [FieldOffset(0)] public MOUSEINPUT m; [FieldOffset(0)] public KEYBDINPUT k; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint tipo; public UNIAO u; }
        const uint MOVE = 0x1, ESQ_D = 0x2, ESQ_C = 0x4, DIR_D = 0x8, DIR_C = 0x10, ABS = 0x8000, VDESK = 0x4000;
        const uint K_CIMA = 0x2, K_UNI = 0x4, K_EXT = 0x1;

        static IntPtr janela; static DateTime procurada;

        static IntPtr Jogo()
        {
            if (janela != IntPtr.Zero && IsWindow(janela)) return janela;
            if ((DateTime.Now - procurada).TotalSeconds < 2) return IntPtr.Zero;
            procurada = DateTime.Now;
            var p = Process.GetProcessesByName("client").FirstOrDefault(x => { try { return x.MainWindowTitle.IndexOf("BloodStone", StringComparison.OrdinalIgnoreCase) >= 0; } catch { return false; } });
            janela = p != null ? p.MainWindowHandle : IntPtr.Zero;
            return janela;
        }
        static void Focar(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            // não puxa a janela principal por cima de uma janela separada do jogo (bolsa, mapa, captcha)
            if (!DoJogo(h))
            {
                // o Windows só deixa trazer para frente depois de uma tecla: um Alt solto destrava isso
                Teclas(new[] { K(0x12, 0), K(0x12, K_CIMA) });
                SetForegroundWindow(h);
            }
        }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONINFO i);
        [StructLayout(LayoutKind.Sequential)] struct MONINFO { public int tam; public RECT tela, util; public uint flags; }
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        static RECT Area(IntPtr h)
        {
            if (Programa.Captura == "tela")
            {
                // o vídeo é a tela inteira (o monitor onde o jogo está): o toque vale para qualquer janela ali, até o captcha
                var mi = new MONINFO { tam = Marshal.SizeOf(typeof(MONINFO)) };
                if (GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return mi.tela;
            }
            RECT r; if (DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf(typeof(RECT))) != 0) GetWindowRect(h, out r); // 9 = borda real (sem sombra)
            return r;
        }
        // a janela em primeiro plano já é do jogo (a principal ou uma janela separada dele, como bolsa ou captcha)?
        static bool DoJogo(IntPtr h)
        {
            var f = GetForegroundWindow(); if (f == h) return true;
            uint a, b; GetWindowThreadProcessId(f, out a); GetWindowThreadProcessId(h, out b);
            return a != 0 && a == b;
        }
        // de (0..1, 0..1) na janela para a coordenada absoluta do SendInput (0..65535 na área de trabalho virtual)
        static void Ponto(IntPtr h, double fx, double fy, out int ax, out int ay)
        {
            var r = Area(h);
            fx = Math.Max(0, Math.Min(1, fx)); fy = Math.Max(0, Math.Min(1, fy));
            double px = r.L + fx * (r.R - r.L - 1), py = r.T + fy * (r.B - r.T - 1);
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
            ax = (int)Math.Round((px - vx) * 65535.0 / (vw - 1)); ay = (int)Math.Round((py - vy) * 65535.0 / (vh - 1));
        }
        static INPUT M(int x, int y, uint f) { return new INPUT { tipo = 0, u = new UNIAO { m = new MOUSEINPUT { dx = x, dy = y, flags = f | ABS | VDESK } } }; }
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint codigo, uint tipo);
        static INPUT K(ushort vk, uint f) { return new INPUT { tipo = 1, u = new UNIAO { k = new KEYBDINPUT { vk = vk, scan = (ushort)MapVirtualKey(vk, 0), flags = f } } }; }
        static INPUT U(char ch, uint f) { return new INPUT { tipo = 1, u = new UNIAO { k = new KEYBDINPUT { scan = ch, flags = f | K_UNI } } }; }
        static void Teclas(INPUT[] i) { SendInput((uint)i.Length, i, Marshal.SizeOf(typeof(INPUT))); }
        static double D(Dictionary<string, object> e, string k) { object o; return e.TryGetValue(k, out o) && o != null ? Convert.ToDouble(o) : 0; }
        static string S(Dictionary<string, object> e, string k) { object o; return e.TryGetValue(k, out o) && o != null ? o.ToString() : ""; }

        public static void Aplicar(Dictionary<string, object> e)
        {
            var h = Jogo(); if (h == IntPtr.Zero) return;
            Focar(h);
            int x, y, x2, y2;
            switch (S(e, "t"))
            {
                case "clique":
                    Ponto(h, D(e, "x"), D(e, "y"), out x, out y);
                    bool dir = S(e, "botao") == "dir";
                    Teclas(new[] { M(x, y, MOVE), M(x, y, dir ? DIR_D : ESQ_D), M(x, y, dir ? DIR_C : ESQ_C) });
                    break;
                case "mover":
                    Ponto(h, D(e, "x"), D(e, "y"), out x, out y); Teclas(new[] { M(x, y, MOVE) });
                    break;
                case "arrastar": // mover item: aperta na origem, passa pelo caminho e solta no destino
                    Ponto(h, D(e, "x"), D(e, "y"), out x, out y); Ponto(h, D(e, "x2"), D(e, "y2"), out x2, out y2);
                    Teclas(new[] { M(x, y, MOVE), M(x, y, ESQ_D) }); Thread.Sleep(40);
                    for (int i = 1; i <= 6; i++) { Teclas(new[] { M(x + (x2 - x) * i / 6, y + (y2 - y) * i / 6, MOVE) }); Thread.Sleep(12); }
                    Thread.Sleep(30); Teclas(new[] { M(x2, y2, ESQ_C) });
                    break;
                case "tecla":
                    ushort vk = Vk(S(e, "tecla")); if (vk == 0) return;
                    var mods = S(e, "mod").Split('+').Select(Vk).Where(v => v != 0).ToList();
                    var acao = S(e, "acao"); uint ext = (vk >= 0x21 && vk <= 0x28) ? K_EXT : 0;
                    // como um teclado de verdade: código de varredura junto, modificador antes, tecla segurada um instante
                    // (o jogo não percebe uma tecla apertada e solta no mesmo instante)
                    if (acao != "cima")
                    {
                        if (mods.Count > 0) { Teclas(mods.Select(m => K(m, 0)).ToArray()); Thread.Sleep(15); }
                        Teclas(new[] { K(vk, ext) });
                    }
                    if (acao == "tocar") Thread.Sleep(45);
                    if (acao != "baixo")
                    {
                        Teclas(new[] { K(vk, ext | K_CIMA) });
                        if (mods.Count > 0) { Thread.Sleep(15); Teclas(Enumerable.Reverse(mods).Select(m => K(m, K_CIMA)).ToArray()); }
                    }
                    break;
                case "texto":
                    var t = S(e, "s"); if (t.Length > 200) t = t.Substring(0, 200);
                    var li = new List<INPUT>(); foreach (var ch in t) { li.Add(U(ch, 0)); li.Add(U(ch, K_CIMA)); }
                    Teclas(li.ToArray());
                    break;
            }
        }
        // teclas aceitas (as de uso do jogo); qualquer outra é ignorada
        static ushort Vk(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant(); if (n.Length == 0) return 0;
            if (n.Length == 1 && n[0] >= '0' && n[0] <= '9') return (ushort)n[0];
            if (n.Length == 1 && n[0] >= 'a' && n[0] <= 'z') return (ushort)char.ToUpperInvariant(n[0]);
            var f = Regex.Match(n, @"^f(\d{1,2})$"); if (f.Success) { int k = int.Parse(f.Groups[1].Value); if (k >= 1 && k <= 12) return (ushort)(0x6F + k); }
            switch (n)
            {
                case "up": return 0x26; case "down": return 0x28; case "left": return 0x25; case "right": return 0x27;
                case "enter": return 0x0D; case "esc": return 0x1B; case "space": return 0x20; case "tab": return 0x09; case "backspace": return 0x08;
                case "ctrl": return 0x11; case "shift": return 0x10; case "alt": return 0x12;
                case "home": return 0x24; case "end": return 0x23; case "pageup": return 0x21; case "pagedown": return 0x22;
            }
            return 0;
        }
    }
}
