// Leitura (somente leitura) dos efeitos ativos no personagem (buffs e condições) do Bloodstone 1.49,
// e do nome do personagem de cada cliente aberto (para escolher o cliente).
//   - Estado do jogo: [base+0x3779C8]. Personagem: [estado+0x1F4].
//   - Efeitos: std::unordered_map<u8 id, shared_ptr<Condition>> no personagem; a lista do mapa começa em +0x138
//     (cabeça) e +0x13C (quantidade). Nó da lista: [próximo][anterior][id u8][Condition*][controle].
//   - Condition: +0x00 id (u8); +0x04 duração em ms; +0x18 QElapsedTimer (início, no contador de alta resolução do
//     Windows). Tempo que falta = duração - (agora - início). Achado em FUN_0044c590 / FUN_005f3f50 (Ghidra).
//   - Nome do personagem (o mesmo do Analyzer): [estado+0x1F0] -> jogo; jogo+0x1F0 -> mapa de jogadores; raiz+0x74 = QString.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BloodpediaRemoto
{
    static partial class Barra
    {
        const int ESTADO_JOGO = 0x3779C8, PERSONAGEM = 0x1F4, EFEITOS = 0x138, COND_DURACAO = 0x04, COND_INICIO = 0x18;
        const int JOGO = 0x1F0, MAPA_JOGADORES = 0x1F0, NOME = 0x74;

        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long v);
        [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long v);

        /** efeitos ativos agora: [id do efeito, ms que faltam (0 = sem tempo conhecido), ms total] */
        public static List<long[]> Efeitos(out string erro)
        {
            lock (trava)
            {
                var r = new List<long[]>();
                if (!Conectar(out erro)) return r;
                uint est = U32(baseJogo + ESTADO_JOGO); if (est < 0x10000) return r;
                uint pers = U32(est + PERSONAGEM); if (pers < 0x10000) return r;
                var h = Ler(pers + EFEITOS, 8); if (h == null) return r;
                uint cabeca = BitConverter.ToUInt32(h, 0), qtd = BitConverter.ToUInt32(h, 4);
                if (cabeca < 0x10000 || qtd > 64) return r;
                long agora, freq; QueryPerformanceCounter(out agora); QueryPerformanceFrequency(out freq);
                uint no = U32(cabeca);
                for (int i = 0; i < 70 && no != cabeca && no >= 0x10000; i++)
                {
                    var n = Ler(no, 0x14); if (n == null) break;
                    uint prox = BitConverter.ToUInt32(n, 0), cond = BitConverter.ToUInt32(n, 0xC); int id = n[8];
                    var c = cond >= 0x10000 ? Ler(cond, 0x20) : null;
                    if (c != null && c[0] == id && id > 0)
                    {
                        long dur = BitConverter.ToUInt32(c, COND_DURACAO), ini = BitConverter.ToInt64(c, COND_INICIO), resta = 0;
                        if (dur > 0 && dur < 24L * 3600 * 1000 && ini > 0 && freq > 0) // 24h exatas = o jogo usa para "sem tempo"
                        {
                            long passou = (long)((agora - ini) * 1000.0 / freq);
                            if (passou >= 0) resta = Math.Max(0, dur - passou);
                            if (resta == 0) dur = 0; // já devia ter acabado: mostra sem tempo até o servidor tirar
                        }
                        else dur = 0;
                        r.Add(new long[] { id, resta, dur });
                    }
                    no = prox;
                }
                return r;
            }
        }

        /** nome do personagem de um cliente (abre o processo só para ler e fecha) */
        public static string NomePersonagem(int pid)
        {
            var h = OpenProcess(0x0010 | 0x0400, false, pid); if (h == IntPtr.Zero) return null;
            try
            {
                long b; try { b = Process.GetProcessById(pid).MainModule.BaseAddress.ToInt64(); } catch { return null; }
                Func<long, uint> u32 = a => { var x = new byte[4]; int lidos; return a > 0x10000 && ReadProcessMemory(h, (IntPtr)a, x, 4, out lidos) ? BitConverter.ToUInt32(x, 0) : 0; };
                uint est = u32(b + ESTADO_JOGO), jogo = u32(est + JOGO), cab = u32(jogo + MAPA_JOGADORES), raiz = u32(cab + 4);
                if (raiz < 0x10000 || raiz == cab) return null;
                uint d = u32(raiz + NOME); if (d < 0x10000) return null;
                var hd = new byte[16]; int l;
                if (!ReadProcessMemory(h, (IntPtr)d, hd, 16, out l)) return null;
                int tam = BitConverter.ToInt32(hd, 4), off = BitConverter.ToInt32(hd, 12);
                if (tam < 2 || tam > 40 || off < 0 || off > 4096) return null;
                var t = new byte[tam * 2]; if (!ReadProcessMemory(h, (IntPtr)(d + off), t, t.Length, out l)) return null;
                var nome = Encoding.Unicode.GetString(t);
                foreach (var ch in nome) if (!(char.IsLetterOrDigit(ch) || ch == ' ' || ch == '\'' || ch == '-' || ch == '_')) return null;
                return nome;
            }
            finally { CloseHandle(h); }
        }
    }
}
