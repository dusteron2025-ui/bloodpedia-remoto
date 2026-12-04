// Leitura (somente leitura) da barra de atalhos do Bloodstone 1.49, para montar os botões do celular.
//   - Conjuntos de atalhos: objetos de shared_ptr (vtable do bloco de controle em base+0x291A90); objeto = bloco+0xC:
//       [u32 id][vector<shared_ptr<Atalho>> início, fim, capacidade] com 50 atalhos.
//   - Atalho (bloco de controle em base+0x291A7C, objeto = bloco+0xC):
//       [slot][magia][tecla Qt][0][item][(nível << 24) | modificadores][página/linha]
//   - Quantidade de um item que o personagem carrega: tipo do item (tabela em base+0x3680C4) + 0xA8.
// Os conjuntos são achados varrendo a memória uma vez; depois só são conferidos a cada leitura.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace BloodpediaRemoto
{
    static partial class Barra
    {
        const int VT_CONJUNTO = 0x291A90, VT_ATALHO = 0x291A7C, TABELA_ITENS = 0x3680C4, ITEM_TOTAL = 0xA8;
        const int VT_MAGIA = 0x294E6C, MAGIA_FIM = 0x40, MAGIA_TOTAL = 0x48;

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int acesso, bool herdar, int pid);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr end, byte[] buf, int n, out int lidos);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern int VirtualQueryEx(IntPtr h, IntPtr end, out MBI m, int tam);
        [StructLayout(LayoutKind.Sequential)] struct MBI { public IntPtr Base, AllocBase; public uint AllocProt; public IntPtr Size; public uint State, Protect, Type; }

        /** cliente do jogo a ler (0 = o primeiro aberto); com mais de um cliente, o Overlay escolhe */
        public static volatile int PidAlvo;
        static readonly object trava = new object();
        static IntPtr handle; static int pid; static long baseJogo;
        static Dictionary<uint, uint> conjuntos = new Dictionary<uint, uint>(); // id -> endereço do objeto

        static bool Conectar(out string erro)
        {
            erro = null;
            int alvo = PidAlvo;
            var todos = Process.GetProcessesByName("client");
            var p = alvo != 0 ? todos.FirstOrDefault(x => x.Id == alvo)
                : todos.FirstOrDefault(x => { try { return x.MainWindowTitle.IndexOf("BloodStone", StringComparison.OrdinalIgnoreCase) >= 0; } catch { return false; } });
            if (p == null) { erro = "O Bloodstone não está aberto"; Fechar(); return false; }
            if (handle != IntPtr.Zero && p.Id == pid) return true;
            Fechar();
            var h = OpenProcess(0x0010 | 0x0400, false, p.Id); // só leitura
            if (h == IntPtr.Zero) { erro = "Sem permissão para ler o jogo (erro " + Marshal.GetLastWin32Error() + ")"; return false; }
            try { baseJogo = p.MainModule.BaseAddress.ToInt64(); } catch (Exception e) { CloseHandle(h); erro = "Não achei o client.exe: " + e.Message; return false; }
            handle = h; pid = p.Id; conjuntos.Clear();
            return true;
        }
        static void Fechar() { if (handle != IntPtr.Zero) CloseHandle(handle); handle = IntPtr.Zero; pid = 0; conjuntos.Clear(); idPorTipo = null; magiasObj.Clear(); varridoEm = DateTime.MinValue; }

        static byte[] Ler(long end, int n)
        {
            if (end < 0x10000 || end > 0x7FFEFFFF || n <= 0) return null;
            var b = new byte[n]; int r;
            return ReadProcessMemory(handle, (IntPtr)end, b, n, out r) && r == n ? b : null;
        }
        static uint U32(long end) { var b = Ler(end, 4); return b == null ? 0 : BitConverter.ToUInt32(b, 0); }

        // confere se "obj" ainda é um conjunto válido; devolve os ponteiros dos atalhos
        static uint[] Atalhos(uint obj)
        {
            var b = Ler(obj - 0xC, 0xC + 16); if (b == null) return null;
            if (BitConverter.ToUInt32(b, 0) != (uint)(baseJogo + VT_CONJUNTO)) return null;
            uint ini = BitConverter.ToUInt32(b, 0xC + 4), fim = BitConverter.ToUInt32(b, 0xC + 8);
            if (fim <= ini || fim - ini > 8 * 100 || (fim - ini) % 8 != 0) return null;
            var v = Ler(ini, (int)(fim - ini)); if (v == null) return null;
            var r = new uint[v.Length / 8]; for (int i = 0; i < r.Length; i++) r[i] = BitConverter.ToUInt32(v, i * 8);
            return r;
        }

        static void Varrer()
        {
            var achados = new Dictionary<uint, KeyValuePair<uint, int>>(); // id -> (objeto, atalhos válidos)
            var mags = new Dictionary<uint, List<uint>>();                  // id da magia -> objetos
            uint alvo = (uint)(baseJogo + VT_CONJUNTO), alvoMagia = (uint)(baseJogo + VT_MAGIA);
            long a = 0x10000; MBI m; var buf = new byte[4 * 1024 * 1024];
            while (a < 0x7FFE0000 && VirtualQueryEx(handle, (IntPtr)a, out m, Marshal.SizeOf(typeof(MBI))) != 0)
            {
                long ini = m.Base.ToInt64(), tam = m.Size.ToInt64();
                if (m.State == 0x1000 && m.Type == 0x20000 && (m.Protect & 0x100) == 0 && (m.Protect & 0x44) != 0)
                    for (long p = ini; p < ini + tam; p += buf.Length)
                    {
                        int n = (int)Math.Min(buf.Length, ini + tam - p), r;
                        if (!ReadProcessMemory(handle, (IntPtr)p, buf, n, out r)) continue;
                        for (int i = 0; i + 4 <= r; i += 4)
                        {
                            uint w = BitConverter.ToUInt32(buf, i);
                            if (w == alvoMagia && i + 0x50 <= r)
                            {
                                uint mid = BitConverter.ToUInt32(buf, i + 0x10), tot = BitConverter.ToUInt32(buf, i + MAGIA_TOTAL);
                                if (mid >= 1 && mid <= 5000 && tot <= 3600000)
                                { List<uint> l; if (!mags.TryGetValue(mid, out l)) mags[mid] = l = new List<uint>(); l.Add((uint)(p + i)); }
                                continue;
                            }
                            if (w != alvo) continue;
                            uint obj = (uint)(p + i + 0xC); var at = Atalhos(obj); if (at == null) continue;
                            uint id = U32(obj); if (id > 64) continue;
                            int validos = at.Count(h => h != 0 && U32(h - 0xC) == (uint)(baseJogo + VT_ATALHO));
                            KeyValuePair<uint, int> ant;
                            if (!achados.TryGetValue(id, out ant) || validos > ant.Value) achados[id] = new KeyValuePair<uint, int>(obj, validos);
                        }
                    }
                a = ini + tam;
            }
            conjuntos = achados.ToDictionary(k => k.Key, k => k.Value.Key);
            magiasObj = mags; varridoEm = DateTime.Now;
        }

        // ---- recarga real das magias ----
        // Objeto da magia (vtable base+0x294E6C): +0x10 id; +0x40 fim da recarga (u64, ms desde 1970); +0x48 recarga total (ms).
        // É o mesmo tempo que aparece na barra de atalhos do jogo.
        static Dictionary<uint, List<uint>> magiasObj = new Dictionary<uint, List<uint>>();
        static DateTime varridoEm;

        /** magias em recarga agora: id -> [ms restantes, ms total] */
        // ids das magias que o jogo tem objeto de recarga (as magias do personagem), mesmo fora da barra
        public static List<uint> MagiasConhecidas(out string erro)
        {
            lock (trava)
            {
                if (!Conectar(out erro)) return new List<uint>();
                bool velho = magiasObj.Count == 0 || magiasObj.Values.First().All(o => U32(o) != (uint)(baseJogo + VT_MAGIA));
                if (velho) Varrer();
                return magiasObj.Keys.OrderBy(k => k).ToList();
            }
        }

        public static Dictionary<string, long[]> Recargas(out string erro)
        {
            lock (trava)
            {
                var r = new Dictionary<string, long[]>();
                if (!Conectar(out erro)) return r;
                bool velho = magiasObj.Count == 0 || magiasObj.Values.First().All(o => U32(o) != (uint)(baseJogo + VT_MAGIA));
                if (velho && (DateTime.Now - varridoEm).TotalSeconds > 15) Varrer();
                long agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                foreach (var kv in magiasObj)
                {
                    long resta = 0, total = 0;
                    foreach (var o in kv.Value)
                    {
                        var b = Ler(o, MAGIA_TOTAL + 4); if (b == null || BitConverter.ToUInt32(b, 0) != (uint)(baseJogo + VT_MAGIA)) continue;
                        long fim = BitConverter.ToInt64(b, MAGIA_FIM), t = BitConverter.ToUInt32(b, MAGIA_TOTAL);
                        if (fim - agora > resta && fim - agora < 7200000) { resta = fim - agora; total = t; }
                    }
                    if (resta > 0) r[kv.Key.ToString()] = new[] { resta, Math.Max(total, resta) };
                }
                return r;
            }
        }

        // tecla do Qt -> nome usado pelo celular
        static string Tecla(uint q)
        {
            if ((q >= 0x30 && q <= 0x39) || (q >= 0x41 && q <= 0x5A)) return ((char)q).ToString();
            if (q >= 0x01000030 && q <= 0x0100003B) return "F" + (q - 0x01000030 + 1);
            switch (q)
            {
                case 0x20: return "Space";
                case 0x01000001: return "Tab"; case 0x01000004: case 0x01000005: return "Enter";
                case 0x01000010: return "Home"; case 0x01000011: return "End"; case 0x01000016: return "PageUp"; case 0x01000017: return "PageDown";
            }
            return null;
        }

        static int Total(uint item)
        {
            uint qtd = U32(baseJogo + TABELA_ITENS), tab = U32(baseJogo + TABELA_ITENS + 4);
            if (item == 0 || item >= qtd || tab == 0) return -1;
            uint tipo = U32(tab + item * 4); if (tipo < 0x10000) return -1;
            var b = Ler(tipo + ITEM_TOTAL, 4); if (b == null) return -1;
            int v = BitConverter.ToInt32(b, 0); return v < 0 || v > 1000000 ? -1 : v;
        }

        /** todos os conjuntos de atalhos com seus atalhos (só os que têm magia ou item) */
        public static List<object> Conjuntos(out string erro)
        {
            lock (trava)
            {
                if (!Conectar(out erro)) return null;
                if (conjuntos.Count == 0 || !conjuntos.Values.All(o => Atalhos(o) != null)) Varrer();
                if (conjuntos.Count == 0) { erro = "Não achei a barra de atalhos (entre com um personagem no jogo)"; return null; }
                var lista = new List<object>();
                foreach (var c in conjuntos.OrderBy(k => k.Key))
                {
                    var at = Atalhos(c.Value); if (at == null) continue;
                    var itens = new List<object>();
                    for (int i = 0; i < at.Length; i++)
                    {
                        var h = at[i]; if (h == 0 || U32(h - 0xC) != (uint)(baseJogo + VT_ATALHO)) continue;
                        var b = Ler(h, 28); if (b == null) continue;
                        uint magia = BitConverter.ToUInt32(b, 4), q = BitConverter.ToUInt32(b, 8), item = BitConverter.ToUInt32(b, 16), nm = BitConverter.ToUInt32(b, 20);
                        if ((magia == 0 && item == 0) || magia > 100000 || item > 1000000) continue;
                        uint mods = nm & 0xFFFFFF;
                        string mod = (mods & 0x1) != 0 ? "ctrl" : (mods & 0x100) != 0 ? "shift" : (mods & 0x10000) != 0 ? "alt" : "";
                        itens.Add(new Dictionary<string, object> {
                            { "slot", i }, { "tecla", Tecla(q) }, { "mod", mod }, { "magia", (int)magia }, { "nivel", (int)(nm >> 24) },
                            { "item", (int)item }, { "qtd", item != 0 ? Total(item) : -1 } });
                    }
                    if (itens.Count > 0) lista.Add(new Dictionary<string, object> { { "id", (int)c.Key }, { "atalhos", itens } });
                }
                return lista;
            }
        }

        /** quantidades atuais de alguns itens (para a contagem nos botões) */
        public static Dictionary<string, int> Quantidades(IEnumerable<uint> itens, out string erro)
        {
            lock (trava)
            {
                var r = new Dictionary<string, int>();
                if (!Conectar(out erro)) return r;
                foreach (var i in itens.Distinct().Take(40)) r[i.ToString()] = Total(i);
                return r;
            }
        }
    }
}
