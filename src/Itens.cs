// Leitura (somente leitura) dos itens equipados e dos atributos de cada item (carga, tempo) do Bloodstone 1.49.
//   - Item (vtable base+0x27A624): +0x10 tipo do item (ponteiro na tabela de tipos); +0x14 quantidade (u16);
//     +0x18 std::map<u8 atributo, shared_ptr<ItemAttribute>> (cabeça; +0x1C quantidade).
//   - Nó do mapa: [esq][pai][dir][cor][é_nil +0xD][chave u8 +0x10][valor* +0x14][controle* +0x18]; o valor fica no início do objeto.
//   - Atributos de tempo (FUN_005d9540): o servidor manda 0x48 = ms que faltam; o jogo guarda 0x69 = fim (ms desde 1970).
//   - Equipamento no personagem ([estado+0x1F4]): shared_ptr<Item> a cada 8 bytes; amuleto em +0x298, anel direito em +0x2D8
//     (achado com o diagnóstico: Amuleto Vulcano I, Anel da Regeneração de Vida).
//   - Cargas (itens que gastam por golpe dado/recebido): atributo 0x08 (int). Tempo: 0x69 (u64, fim em ms desde 1970).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace BloodpediaRemoto
{
    static partial class Barra
    {
        const int VT_ITEM = 0x27A624, EQUIP_AMULETO = 0x298, EQUIP_ANEL_DIR = 0x2D8, ATR_CARGAS = 0x08, ATR_FIM = 0x69;

        /** amuleto e anel direito equipados: [espaço (0 amuleto, 1 anel), id do item, cargas (-1 = não tem), ms que faltam (-1 = sem tempo)] */
        public static List<long[]> Equipados(out string erro)
        {
            lock (trava)
            {
                var r = new List<long[]>();
                if (!Conectar(out erro)) return r;
                uint est = U32(baseJogo + ESTADO_JOGO); if (est < 0x10000) return r;
                uint pers = U32(est + PERSONAGEM); if (pers < 0x10000) return r;
                long agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                int espaco = 0;
                foreach (var off in new[] { EQUIP_AMULETO, EQUIP_ANEL_DIR })
                {
                    uint it = U32(pers + off);
                    if (EhItem(it))
                    {
                        var b = Ler(it, 0x20);
                        if (b != null)
                        {
                            int id = IdDoItem(BitConverter.ToUInt32(b, 0x10)); long cargas = -1, resta = -1;
                            foreach (var a in Atributos(it))
                            {
                                if (a.Item1 == ATR_CARGAS && a.Item2 == "int") cargas = (int)a.Item3;
                                if (a.Item1 == ATR_FIM && a.Item2 == "u64" && a.Item3 > 1500000000000UL) resta = Math.Max(0, (long)a.Item3 - agora);
                            }
                            r.Add(new long[] { espaco, id, cargas, resta });
                        }
                    }
                    espaco++;
                }
                return r;
            }
        }
        static readonly Dictionary<int, string> VT_ATRIBUTO = new Dictionary<int, string> {
            { 0x27A6A0, "u64" }, { 0x2946B0, "int" }, { 0x27A6B4, "uint" }, { 0x294688, "texto" }, { 0x29469C, "gema" } };
        static Dictionary<uint, int> idPorTipo;

        static bool EhItem(uint p) { return p >= 0x10000 && U32(p) == (uint)(baseJogo + VT_ITEM); }

        static int IdDoItem(uint tipo)
        {
            if (idPorTipo == null)
            {
                idPorTipo = new Dictionary<uint, int>();
                uint qtd = U32(baseJogo + TABELA_ITENS), tab = U32(baseJogo + TABELA_ITENS + 4);
                if (qtd > 0 && qtd < 200000 && tab > 0x10000)
                {
                    var b = Ler(tab, (int)qtd * 4);
                    if (b != null) for (int i = 0; i < qtd; i++) { uint t = BitConverter.ToUInt32(b, i * 4); if (t > 0x10000 && !idPorTipo.ContainsKey(t)) idPorTipo[t] = i; }
                }
            }
            int id; return idPorTipo.TryGetValue(tipo, out id) ? id : -1;
        }

        /** atributos de um item: chave -> (tipo, valor bruto u64) */
        static List<Tuple<int, string, ulong>> Atributos(uint item)
        {
            var l = new List<Tuple<int, string, ulong>>();
            uint cab = U32(item + 0x18); if (cab < 0x10000) return l;
            var pilha = new Stack<uint>(); uint raiz = U32(cab + 4); if (raiz >= 0x10000 && raiz != cab) pilha.Push(raiz);
            int n = 0;
            while (pilha.Count > 0 && n++ < 128)
            {
                uint no = pilha.Pop(); var b = Ler(no, 0x1C); if (b == null || b[0xD] != 0) continue;
                uint esq = BitConverter.ToUInt32(b, 0), dir = BitConverter.ToUInt32(b, 8), val = BitConverter.ToUInt32(b, 0x14), ctl = BitConverter.ToUInt32(b, 0x18);
                if (esq >= 0x10000 && esq != cab) pilha.Push(esq);
                if (dir >= 0x10000 && dir != cab) pilha.Push(dir);
                string tipo; if (!VT_ATRIBUTO.TryGetValue((int)(U32(ctl) - (uint)baseJogo), out tipo)) tipo = "?";
                var v = val >= 0x10000 ? Ler(val, 8) : null;
                l.Add(Tuple.Create((int)b[0x10], tipo, v == null ? 0UL : BitConverter.ToUInt64(v, 0)));
            }
            return l.OrderBy(x => x.Item1).ToList();
        }

        static string Descrever(uint item)
        {
            var b = Ler(item, 0x20); if (b == null) return "?";
            int id = IdDoItem(BitConverter.ToUInt32(b, 0x10)); int qtd = BitConverter.ToUInt16(b, 0x14);
            long agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var sb = new StringBuilder("item " + id + " x" + qtd);
            foreach (var a in Atributos(item))
            {
                sb.Append("  [0x" + a.Item1.ToString("X2") + " " + a.Item2 + " = " + (a.Item2 == "int" ? ((int)a.Item3).ToString() : a.Item2 == "uint" ? ((uint)a.Item3).ToString() : a.Item3.ToString()));
                if (a.Item2 == "u64" && a.Item3 > 1500000000000UL && a.Item3 < 4000000000000UL) sb.Append(" (fim em " + (((long)a.Item3 - agora) / 1000) + "s)");
                sb.Append("]");
            }
            return sb.ToString();
        }

        /** diagnóstico: procura itens pendurados no estado do jogo e no personagem (até 2 níveis) e descreve cada um */
        public static string DiagEquipamento()
        {
            lock (trava)
            {
                string erro; if (!Conectar(out erro)) return erro;
                idPorTipo = null;
                var sb = new StringBuilder();
                uint est = U32(baseJogo + ESTADO_JOGO), pers = U32(est + PERSONAGEM), jogo = U32(est + JOGO);
                sb.AppendLine("estado 0x" + est.ToString("X") + " · personagem 0x" + pers.ToString("X") + " · jogo 0x" + jogo.ToString("X"));
                var vistos = new HashSet<uint>();
                foreach (var raiz in new[] { Tuple.Create("personagem", pers, 0x1000), Tuple.Create("estado", est, 0x800), Tuple.Create("jogo", jogo, 0x800) })
                {
                    if (raiz.Item2 < 0x10000) continue;
                    var b = Ler(raiz.Item2, raiz.Item3); if (b == null) { sb.AppendLine(raiz.Item1 + ": não deu para ler"); continue; }
                    for (int o = 0; o + 4 <= b.Length; o += 4)
                    {
                        uint p = BitConverter.ToUInt32(b, o); if (p < 0x10000) continue;
                        if (EhItem(p)) { if (vistos.Add(p)) sb.AppendLine(raiz.Item1 + "+0x" + o.ToString("X") + ": " + Descrever(p)); continue; }
                        // um nível abaixo: objeto ou vetor com itens (ponteiros a cada 4 ou 8 bytes)
                        var b2 = Ler(p, 0x100); if (b2 == null) continue;
                        for (int o2 = 0; o2 + 4 <= b2.Length; o2 += 4)
                        {
                            uint q = BitConverter.ToUInt32(b2, o2);
                            if (EhItem(q) && vistos.Add(q)) sb.AppendLine(raiz.Item1 + "+0x" + o.ToString("X") + " -> +0x" + o2.ToString("X") + ": " + Descrever(q));
                        }
                    }
                }
                if (vistos.Count == 0) sb.AppendLine("nenhum item achado perto do personagem");
                return sb.ToString();
            }
        }
    }
}
