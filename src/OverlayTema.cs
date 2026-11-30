// Visual do Bloodpedia Overlay: o mesmo do app remoto (escuro com destaque verde-limão).
// Controles desenhados à mão (botões, seletores, cartões, grade de magias), menus escuros e confirmação.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BloodpediaRemoto
{
    static class Tema
    {
        // as mesmas cores da página do celular (web/celular.html, :root)
        public static readonly Color Fundo = Color.FromArgb(17, 19, 15), Painel2 = Color.FromArgb(26, 29, 23), Painel3 = Color.FromArgb(36, 40, 32);
        public static readonly Color Linha = Color.FromArgb(41, 43, 39), Linha2 = Color.FromArgb(64, 66, 63);
        public static readonly Color Texto = Color.FromArgb(242, 245, 236), Mudo = Color.FromArgb(158, 165, 150);
        public static readonly Color Acc = Color.FromArgb(198, 240, 74), AccTinta = Color.FromArgb(24, 34, 0), AccSuave = Color.FromArgb(46, 55, 27);
        public static readonly Color Vermelho = Color.FromArgb(255, 93, 93), Ouro = Color.FromArgb(245, 195, 91);
        public static readonly Font Normal = new Font("Segoe UI", 9.75f), Negrito = new Font("Segoe UI", 9.75f, FontStyle.Bold);
        public static readonly Font Pequena = new Font("Segoe UI", 8.25f), PequenaNegrito = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        public static readonly Font Mini = new Font("Segoe UI", 7.5f), MiniNegrito = new Font("Segoe UI", 7f, FontStyle.Bold);
        public static readonly Font Secao = new Font("Segoe UI", 7.5f, FontStyle.Bold), Titulo = new Font("Segoe UI", 13f, FontStyle.Bold);

        public static GraphicsPath Redondo(RectangleF r, float raio)
        {
            var p = new GraphicsPath(); float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
        public static void Preparar(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }
        public static void Caixa(Graphics g, RectangleF r, float raio, Color fundo, Color borda, float largura = 1)
        {
            using (var p = Redondo(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), raio))
            {
                using (var b = new SolidBrush(fundo)) g.FillPath(b, p);
                if (borda.A > 0) using (var c = new Pen(borda, largura)) g.DrawPath(c, p);
            }
        }
        public static void Escrever(Graphics g, string s, Font f, Color cor, Rectangle r, TextFormatFlags extra = TextFormatFlags.HorizontalCenter)
        {
            TextRenderer.DrawText(g, s, f, r, cor, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | extra);
        }

        // janela sem borda com cantos arredondados (Windows 11) e sombra
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int tam);
        public static void Cantos(Form f)
        {
            try { int v = 2; DwmSetWindowAttribute(f.Handle, 33, ref v, 4); v = 1; DwmSetWindowAttribute(f.Handle, 20, ref v, 4); } catch { }
        }
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        /** arrastar a janela segurando em qualquer parte do controle */
        public static void Arrastavel(Control c, Form f)
        {
            c.MouseDown += (a, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
        }

/** pede um texto (ex.: nome do preset) no mesmo visual; null = cancelado */
        public static string Pedir(IWin32Window dono, string titulo, string texto, string inicial, string ok)
        {
            using (var f = new FormEscuro { ClientSize = new Size(400, 214), StartPosition = dono != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen, TopMost = true })
            {
                var t = new Rotulo { Text = titulo, Fonte = Titulo, Bounds = new Rectangle(20, 16, 360, 28) };
                var d = new Rotulo { Text = texto, Cor = Mudo, Bounds = new Rectangle(20, 48, 360, 40), Quebra = true };
                var moldura = new Moldura { Bounds = new Rectangle(20, 96, 360, 44) };
                var campo = new TextBox { BorderStyle = BorderStyle.None, BackColor = Painel2, ForeColor = Texto, Font = new Font("Segoe UI", 11f), Text = inicial ?? "", MaxLength = 40,
                    Bounds = new Rectangle(14, 11, 332, 24) };
                moldura.Controls.Add(campo);
                var bs = new Botao { Text = "Cancelar", Estilo = Botao.Tipo.Sec, Bounds = new Rectangle(20, 156, 174, 42) };
                var bp = new Botao { Text = ok, Estilo = Botao.Tipo.Pri, Bounds = new Rectangle(206, 156, 174, 42) };
                bs.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
                bp.Click += (a, b) => { if (campo.Text.Trim() != "") f.DialogResult = DialogResult.OK; else campo.Focus(); };
                campo.KeyDown += (a, e) => { if (e.KeyCode == Keys.Enter && campo.Text.Trim() != "") { e.SuppressKeyPress = true; f.DialogResult = DialogResult.OK; } };
                f.Controls.AddRange(new Control[] { t, d, moldura, bs, bp });
                Arrastavel(t, f); Arrastavel(d, f);
                f.Shown += (a, b) => { campo.Focus(); campo.SelectAll(); };
                return (dono != null ? f.ShowDialog(dono) : f.ShowDialog()) == DialogResult.OK ? campo.Text.Trim() : null;
            }
        }

        /** confirmação no mesmo visual (no lugar da caixa de mensagem do Windows) */
        public static bool Confirmar(IWin32Window dono, string titulo, string texto, string sim, bool perigo)
        {
            using (var f = new FormEscuro { ClientSize = new Size(380, 168), StartPosition = dono != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen, TopMost = true })
            {
                var t = new Rotulo { Text = titulo, Fonte = Titulo, Bounds = new Rectangle(20, 16, 340, 28) };
                var d = new Rotulo { Text = texto, Cor = Mudo, Bounds = new Rectangle(20, 48, 340, 48), Quebra = true };
                var bs = new Botao { Text = "Cancelar", Estilo = Botao.Tipo.Sec, Bounds = new Rectangle(20, 112, 164, 40) };
                var bp = new Botao { Text = sim, Estilo = perigo ? Botao.Tipo.Perigo : Botao.Tipo.Pri, Bounds = new Rectangle(196, 112, 164, 40) };
                bs.Click += (a, b) => { f.DialogResult = DialogResult.Cancel; };
                bp.Click += (a, b) => { f.DialogResult = DialogResult.OK; };
                f.Controls.AddRange(new Control[] { t, d, bs, bp });
                Arrastavel(t, f); Arrastavel(d, f);
                return (dono != null ? f.ShowDialog(dono) : f.ShowDialog()) == DialogResult.OK;
            }
        }
    }

    /** janela escura sem borda, com sombra e cantos arredondados */
    class FormEscuro : Form
    {
        public FormEscuro()
        {
            FormBorderStyle = FormBorderStyle.None; BackColor = Tema.Fundo; ForeColor = Tema.Texto; Font = Tema.Normal;
            ShowInTaskbar = false; DoubleBuffered = true; KeyPreview = true;
            KeyDown += (a, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ClassStyle |= 0x20000; return c; } } // sombra
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Tema.Cantos(this); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(Tema.Linha2)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        }
    }

    /** base dos controles desenhados à mão */
    class Ctl : Control
    {
        protected bool sobre;
        public Ctl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Tema.Fundo; ForeColor = Tema.Texto; Font = Tema.Normal;
        }
        protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { sobre = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { using (var b = new SolidBrush(Parent != null ? Parent.BackColor : Tema.Fundo)) e.Graphics.FillRectangle(b, ClientRectangle); }
    }

/** caixa arredondada para um campo de texto (como o .campo do remoto) */
    class Moldura : Ctl
    {
        public Moldura() { Cursor = Cursors.IBeam; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Tema.Preparar(e.Graphics);
            bool foco = ContainsFocus;
            Tema.Caixa(e.Graphics, ClientRectangle, 13, Tema.Painel2, foco ? Tema.Acc : Tema.Linha, foco ? 2 : 1);
            base.OnPaint(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (Controls.Count > 0) Controls[0].Focus(); base.OnMouseDown(e); }
        protected override void OnControlAdded(ControlEventArgs e) { base.OnControlAdded(e); e.Control.GotFocus += (a, b) => Invalidate(); e.Control.LostFocus += (a, b) => Invalidate(); }
    }

    class Rotulo : Ctl
    {
        public Color Cor = Tema.Texto; public Font Fonte = Tema.Normal; public bool Quebra;
        public Rotulo() { Cursor = Cursors.Default; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var f = Quebra ? TextFormatFlags.WordBreak | TextFormatFlags.Top : TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, Text, Fonte, ClientRectangle, Cor, f | TextFormatFlags.NoPrefix);
        }
    }

    /** título de seção: letras pequenas, maiúsculas e espaçadas, como no remoto */
    class Secao : Rotulo
    {
        public Secao() { Cor = Tema.Mudo; Fonte = Tema.Secao; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var s = string.Join(" ", (Text ?? "").ToUpperInvariant().ToCharArray().Select(c => c.ToString()));
            TextRenderer.DrawText(e.Graphics, s, Fonte, ClientRectangle, Cor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    class Botao : Ctl
    {
        public enum Tipo { Pri, Sec, Perigo, Icone }
        public Tipo Estilo = Tipo.Sec;
        public Botao() { Cursor = Cursors.Hand; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            Color fundo, borda, texto;
            switch (Estilo)
            {
                case Tipo.Pri: fundo = sobre ? Color.FromArgb(212, 248, 110) : Tema.Acc; borda = Color.Transparent; texto = Tema.AccTinta; break;
                case Tipo.Icone: fundo = sobre ? Tema.Painel3 : Color.Transparent; borda = Color.Transparent; texto = sobre ? Tema.Texto : Tema.Mudo; break;
                default: fundo = sobre ? Tema.Painel3 : Tema.Painel2; borda = Tema.Linha; texto = Estilo == Tipo.Perigo ? Tema.Vermelho : Tema.Texto; break;
            }
            if (!Enabled) { texto = Color.FromArgb(110, texto); }
            Tema.Caixa(g, ClientRectangle, 12, fundo, borda);
            Tema.Escrever(g, Text, Estilo == Tipo.Icone ? Tema.Normal : Tema.Negrito, texto, ClientRectangle);
        }
    }

    /** seletor em segmentos (como o .seg do remoto) */
    class Seg : Ctl
    {
        public string[] Opcoes = new string[0];
        int indice; public event EventHandler Mudou;
        public int Indice { get { return indice; } set { if (indice != value) { indice = value; Invalidate(); } } }
        public Seg() { Cursor = Cursors.Hand; }
        Rectangle Parte(int i) { int w = (Width - 8) / Math.Max(1, Opcoes.Length); return new Rectangle(4 + i * w, 4, i == Opcoes.Length - 1 ? Width - 8 - i * w : w, Height - 8); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            Tema.Caixa(g, ClientRectangle, 13, Tema.Painel2, Tema.Linha);
            for (int i = 0; i < Opcoes.Length; i++)
            {
                var r = Parte(i); bool on = i == indice;
                if (on) Tema.Caixa(g, r, 10, Tema.Acc, Color.Transparent);
                Tema.Escrever(g, Opcoes[i], Tema.Negrito, on ? Tema.AccTinta : Tema.Mudo, r);
            }
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < Opcoes.Length; i++)
                if (Parte(i).Contains(e.Location) && i != indice) { indice = i; Invalidate(); if (Mudou != null) Mudou(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }
    }

    /** valor com − e + (como o .passo do remoto) */
    class Passo : Ctl
    {
        public string Rotulo = ""; public int Min = 20, Max = 128, Pulo = 4;
        int valor = 40; public event EventHandler Mudou;
        public int Valor { get { return valor; } set { value = Math.Max(Min, Math.Min(Max, value)); if (valor != value) { valor = value; Invalidate(); } } }
        Rectangle Menos { get { return new Rectangle(Width - 4 - 34 - 40 - 34, 4, 34, Height - 8); } }
        Rectangle Mais { get { return new Rectangle(Width - 4 - 34, 4, 34, Height - 8); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            Tema.Caixa(g, ClientRectangle, 13, Tema.Painel2, Tema.Linha);
            Tema.Escrever(g, Rotulo, Tema.Negrito, Tema.Texto, new Rectangle(14, 0, Width - 130, Height), TextFormatFlags.Left);
            foreach (var r in new[] { Menos, Mais }) Tema.Caixa(g, r, 10, Tema.Painel3, Tema.Linha);
            Tema.Escrever(g, "−", Tema.Titulo, Tema.Texto, Menos); Tema.Escrever(g, "+", Tema.Titulo, Tema.Texto, Mais);
            Tema.Escrever(g, valor.ToString(), Tema.Negrito, Tema.Texto, new Rectangle(Menos.Right, 0, 40, Height));
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int v = valor;
            if (Menos.Contains(e.Location)) v -= Pulo; else if (Mais.Contains(e.Location)) v += Pulo;
            v = Math.Max(Min, Math.Min(Max, v));
            if (v != valor) { valor = v; Invalidate(); if (Mudou != null) Mudou(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { OnMouseClick(e); }
    }

    /** lista de cartões (grupos na tela); rola com a roda do mouse */
    class Cartoes : Ctl
    {
        public class Item { public string titulo, sub; public List<Image> icones = new List<Image>(); public object dado; }
        public List<Item> Itens = new List<Item>();
        public int Selecionado = -1; public event EventHandler Escolheu;
        int rolagem; const int ALT = 62, GAP = 8;
        public Cartoes() { Cursor = Cursors.Hand; }
        int Total { get { return Itens.Count * (ALT + GAP); } }
        Rectangle Caixa(int i) { return new Rectangle(0, i * (ALT + GAP) - rolagem, Width - 6, ALT); }
        public void Definir(List<Item> l, int sel) { Itens = l; Selecionado = sel; rolagem = Math.Max(0, Math.Min(rolagem, Total - Height)); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            if (Itens.Count == 0) { Tema.Escrever(g, "Nenhum grupo ainda", Tema.Normal, Tema.Mudo, ClientRectangle); return; }
            for (int i = 0; i < Itens.Count; i++)
            {
                var r = Caixa(i); if (r.Bottom < 0 || r.Top > Height) continue;
                bool on = i == Selecionado; var it = Itens[i];
                if (on)
                    using (var p = Tema.Redondo(new RectangleF(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1), 16))
                    using (var b = new LinearGradientBrush(r, Tema.AccSuave, Tema.Painel2, 35f))
                    using (var c = new Pen(Tema.Acc, 1.5f)) { g.FillPath(b, p); g.DrawPath(c, p); }
                else Tema.Caixa(g, r, 16, sobre ? Tema.Painel3 : Tema.Painel2, Tema.Linha);
                int ics = Math.Min(4, it.icones.Count), larguraIcones = ics == 0 ? 0 : 26 + (ics - 1) * 18 + 8;
                Tema.Escrever(g, it.titulo, Tema.Negrito, Tema.Texto, new Rectangle(r.X + 12, r.Y + 10, r.Width - 24 - larguraIcones, 20), TextFormatFlags.Left);
                Tema.Escrever(g, it.sub, Tema.Pequena, Tema.Mudo, new Rectangle(r.X + 12, r.Y + 31, r.Width - 24 - larguraIcones, 18), TextFormatFlags.Left);
                for (int k = ics - 1; k >= 0; k--)
                {
                    var ri = new Rectangle(r.Right - 12 - 26 - (ics - 1 - k) * 18, r.Y + (ALT - 26) / 2, 26, 26);
                    using (var p = Tema.Redondo(ri, 7))
                    {
                        using (var b = new SolidBrush(Color.Black)) g.FillPath(b, p);
                        var antes = g.Clip; g.SetClip(p); if (it.icones[k] != null) g.DrawImage(it.icones[k], ri); g.Clip = antes;
                        using (var c = new Pen(on ? Tema.AccSuave : Tema.Painel2, 2)) g.DrawPath(c, p);
                    }
                }
            }
            if (Total > Height) Barra(g, rolagem, Total, Height, Width);
        }
        internal static void Barra(Graphics g, int rol, int total, int alt, int larg)
        {
            int h = Math.Max(30, alt * alt / total), y = (int)((alt - h) * (rol / (double)(total - alt)));
            Tema.Caixa(g, new Rectangle(larg - 4, y, 4, h), 2, Tema.Linha2, Color.Transparent);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            rolagem = Math.Max(0, Math.Min(Math.Max(0, Total - Height), rolagem - e.Delta / 2)); Invalidate(); base.OnMouseWheel(e);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < Itens.Count; i++) if (Caixa(i).Contains(e.Location)) { Selecionado = i; Invalidate(); if (Escolheu != null) Escolheu(this, EventArgs.Empty); break; }
            base.OnMouseClick(e);
        }
    }

    /** grade de magias (como os .tile do remoto): toque põe ou tira do grupo */
    class Grade : Ctl
    {
        public class Item { public string nome, tecla; public Image icone; public bool on; public object dado; }
        public List<Item> Itens = new List<Item>();
        public string Vazio = "";
        public event EventHandler<int> Alternou;
        int rolagem; const int L = 68, A = 84, GAP = 6; // 6 por linha na configuração
        public Grade() { Cursor = Cursors.Hand; }
        int Colunas { get { return Math.Max(1, (Width - 6 + GAP) / (L + GAP)); } }
        int Total { get { return (Itens.Count + Colunas - 1) / Colunas * (A + GAP); } }
        Rectangle Caixa(int i)
        {
            int c = Colunas, w = (Width - 6 - (c - 1) * GAP) / c;
            return new Rectangle(i % c * (w + GAP), i / c * (A + GAP) - rolagem, w, A);
        }
        public void Definir(List<Item> l) { Itens = l; rolagem = Math.Max(0, Math.Min(rolagem, Total - Height)); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            if (Itens.Count == 0) { Tema.Escrever(g, Vazio, Tema.Normal, Tema.Mudo, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak); return; }
            var pt = PointToClient(Cursor.Position);
            for (int i = 0; i < Itens.Count; i++)
            {
                var r = Caixa(i); if (r.Bottom < 0 || r.Top > Height) continue;
                var it = Itens[i]; bool hov = sobre && r.Contains(pt);
                if (it.on)
                    using (var p = Tema.Redondo(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 12))
                    using (var b = new LinearGradientBrush(r, Tema.AccSuave, Tema.Painel2, 60f))
                    using (var c = new Pen(Tema.Acc, 2)) { g.FillPath(b, p); g.DrawPath(c, p); }
                else Tema.Caixa(g, r, 12, hov ? Tema.Painel3 : Tema.Painel2, Tema.Linha);
                var ri = new Rectangle(r.X + (r.Width - 36) / 2, r.Y + 9, 36, 36);
                using (var p = Tema.Redondo(ri, 9))
                {
                    using (var b = new SolidBrush(Color.Black)) g.FillPath(b, p);
                    var antes = g.Clip; g.SetClip(p); if (it.icone != null) g.DrawImage(it.icone, ri); g.Clip = antes;
                    if (!it.on) using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillPath(b, p);
                }
                TextRenderer.DrawText(g, it.nome, Tema.Mini, new Rectangle(r.X + 3, r.Y + 49, r.Width - 6, 30), it.on ? Tema.Texto : Tema.Mudo,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (!string.IsNullOrEmpty(it.tecla))
                {
                    var sz = TextRenderer.MeasureText(it.tecla, Tema.MiniNegrito, Size.Empty, TextFormatFlags.NoPadding);
                    var rk = new Rectangle(r.Right - 4 - sz.Width - 6, r.Y + 4, sz.Width + 6, 14);
                    Tema.Caixa(g, rk, 5, Color.FromArgb(230, Tema.Painel3), Color.Transparent);
                    Tema.Escrever(g, it.tecla, Tema.MiniNegrito, Tema.Texto, rk);
                }
                if (it.on)
                {
                    var rc = new Rectangle(r.X + 4, r.Y + 4, 15, 15);
                    using (var b = new SolidBrush(Tema.Acc)) g.FillEllipse(b, rc);
                    using (var c = new Pen(Tema.AccTinta, 1.8f)) g.DrawLines(c, new[] { new Point(rc.X + 4, rc.Y + 8), new Point(rc.X + 7, rc.Y + 10), new Point(rc.X + 11, rc.Y + 5) });
                }
            }
            if (Total > Height) Cartoes.Barra(g, rolagem, Total, Height, Width);
        }
        protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            rolagem = Math.Max(0, Math.Min(Math.Max(0, Total - Height), rolagem - e.Delta / 2)); Invalidate(); base.OnMouseWheel(e);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < Itens.Count; i++) if (Caixa(i).Contains(e.Location)) { if (Alternou != null) Alternou(this, i); break; }
            base.OnMouseClick(e);
        }
    }

    /** fileira de chips (como os .chip do remoto): um escolhido; com muitas barras, setas ‹ › e roda do mouse para navegar */
    class Chips : Ctl
    {
        public class Item { public string texto, sub; public object dado; }
        public List<Item> Itens = new List<Item>();
        public int Selecionado = -1; public event EventHandler Escolheu;
        List<Rectangle> caixas = new List<Rectangle>();   // posição na fileira, sem a rolagem
        int rolagem; const int SETA = 32, GAP = 6;
        public Chips() { Cursor = Cursors.Hand; }

        void Medir()
        {
            caixas.Clear(); int x = 0;
            foreach (var it in Itens)
            {
                int w1 = TextRenderer.MeasureText(it.texto, Tema.Negrito).Width, w2 = string.IsNullOrEmpty(it.sub) ? 0 : TextRenderer.MeasureText(it.sub, Tema.Pequena).Width;
                caixas.Add(new Rectangle(x, 0, w1 + w2 + 22, Height)); x += w1 + w2 + 22 + GAP;
            }
        }
        int Total { get { return caixas.Count == 0 ? 0 : caixas[caixas.Count - 1].Right; } }
        bool Setas { get { return Total > Width; } }
        Rectangle Area { get { return Setas ? new Rectangle(SETA + 6, 0, Width - 2 * (SETA + 6), Height) : ClientRectangle; } }
        Rectangle SetaEsq { get { return new Rectangle(0, (Height - SETA) / 2, SETA, SETA); } }
        Rectangle SetaDir { get { return new Rectangle(Width - SETA, (Height - SETA) / 2, SETA, SETA); } }
        int MaxRolagem { get { return Math.Max(0, Total - Area.Width); } }
        Rectangle NaTela(int i) { var r = caixas[i]; r.X += Area.X - rolagem; return r; }

        public void Definir(List<Item> l, int sel)
        {
            Itens = l; Selecionado = sel; Medir();
            if (sel >= 0 && sel < caixas.Count) // deixa a barra escolhida à vista
            {
                var r = caixas[sel];
                if (r.X < rolagem) rolagem = r.X;
                else if (r.Right > rolagem + Area.Width) rolagem = r.Right - Area.Width;
            }
            rolagem = Math.Max(0, Math.Min(MaxRolagem, rolagem)); Invalidate();
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Medir(); rolagem = Math.Max(0, Math.Min(MaxRolagem, rolagem)); }
        void Rolar(int d) { rolagem = Math.Max(0, Math.Min(MaxRolagem, rolagem + d)); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            if (caixas.Count != Itens.Count) Medir();
            var pt = PointToClient(Cursor.Position); var area = Area;
            var antes = g.Clip; g.SetClip(area);
            for (int i = 0; i < Itens.Count; i++)
            {
                var it = Itens[i]; bool on = i == Selecionado; var r = NaTela(i);
                if (r.Right < area.Left || r.Left > area.Right) continue;
                int w1 = TextRenderer.MeasureText(it.texto, Tema.Negrito).Width;
                bool hov = sobre && r.Contains(pt) && area.Contains(pt);
                Tema.Caixa(g, r, Height / 2f, on ? Tema.Acc : hov ? Tema.Painel3 : Tema.Painel2, on ? Color.Transparent : Tema.Linha);
                Tema.Escrever(g, it.texto, Tema.Negrito, on ? Tema.AccTinta : Tema.Texto, new Rectangle(r.X + 11, 0, w1, Height), TextFormatFlags.Left);
                if (!string.IsNullOrEmpty(it.sub))
                    Tema.Escrever(g, it.sub, Tema.Pequena, on ? Color.FromArgb(170, Tema.AccTinta) : Tema.Mudo, new Rectangle(r.X + 11 + w1 - 2, 0, r.Width - w1 - 11, Height), TextFormatFlags.Left);
            }
            g.Clip = antes;
            if (!Setas) return;
            Seta(g, SetaEsq, "‹", rolagem > 0, pt);
            Seta(g, SetaDir, "›", rolagem < MaxRolagem, pt);
        }
        void Seta(Graphics g, Rectangle r, string s, bool ativa, Point pt)
        {
            bool hov = ativa && sobre && r.Contains(pt);
            Tema.Caixa(g, r, r.Height / 2f, hov ? Tema.Painel3 : Tema.Painel2, Tema.Linha);
            Tema.Escrever(g, s, Tema.Titulo, ativa ? Tema.Texto : Color.FromArgb(70, Tema.Mudo), new Rectangle(r.X, r.Y - 2, r.Width, r.Height));
        }
        protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Setas) Rolar(-e.Delta / 2); base.OnMouseWheel(e); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Focus(); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (Setas && SetaEsq.Contains(e.Location)) { Rolar(-Area.Width * 2 / 3); return; }
            if (Setas && SetaDir.Contains(e.Location)) { Rolar(Area.Width * 2 / 3); return; }
            if (!Area.Contains(e.Location)) return;
            for (int i = 0; i < caixas.Count; i++)
                if (NaTela(i).Contains(e.Location)) { Selecionado = i; Invalidate(); if (Escolheu != null) Escolheu(this, EventArgs.Empty); break; }
            base.OnMouseClick(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (Setas && (SetaEsq.Contains(e.Location) || SetaDir.Contains(e.Location))) OnMouseClick(e); }
    }

    // ---------------- menus escuros (bandeja e botão direito) ----------------
    class CoresMenu : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Tema.Painel2; } }
        public override Color ImageMarginGradientBegin { get { return Tema.Painel2; } }
        public override Color ImageMarginGradientMiddle { get { return Tema.Painel2; } }
        public override Color ImageMarginGradientEnd { get { return Tema.Painel2; } }
        public override Color MenuBorder { get { return Tema.Linha2; } }
        public override Color MenuItemBorder { get { return Tema.Painel3; } }
        public override Color MenuItemSelected { get { return Tema.Painel3; } }
        public override Color MenuItemSelectedGradientBegin { get { return Tema.Painel3; } }
        public override Color MenuItemSelectedGradientEnd { get { return Tema.Painel3; } }
        public override Color MenuItemPressedGradientBegin { get { return Tema.Painel3; } }
        public override Color MenuItemPressedGradientEnd { get { return Tema.Painel3; } }
        public override Color SeparatorDark { get { return Tema.Linha2; } }
        public override Color SeparatorLight { get { return Tema.Painel2; } }
        public override Color CheckBackground { get { return Tema.Painel2; } }
        public override Color CheckSelectedBackground { get { return Tema.Painel3; } }
        public override Color CheckPressedBackground { get { return Tema.Painel3; } }
        public override Color ButtonSelectedBorder { get { return Tema.Painel3; } }
    }
    class MenuEscuro : ToolStripProfessionalRenderer
    {
        public MenuEscuro() : base(new CoresMenu()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = !e.Item.Enabled ? Color.FromArgb(110, Tema.Mudo) : e.Item.ForeColor == Tema.Vermelho ? Tema.Vermelho : Tema.Texto;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Tema.Mudo; base.OnRenderArrow(e); }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics; Tema.Preparar(g);
            var r = new Rectangle(e.ImageRectangle.X + (e.ImageRectangle.Width - 16) / 2, e.ImageRectangle.Y + (e.ImageRectangle.Height - 16) / 2, 16, 16);
            using (var b = new SolidBrush(Tema.Acc)) g.FillEllipse(b, r);
            using (var c = new Pen(Tema.AccTinta, 2f)) g.DrawLines(c, new[] { new Point(r.X + 4, r.Y + 8), new Point(r.X + 7, r.Y + 11), new Point(r.X + 12, r.Y + 5) });
        }
        public static void Aplicar(ToolStrip m) { m.Renderer = new MenuEscuro(); m.Font = Tema.Normal; m.BackColor = Tema.Painel2; m.ForeColor = Tema.Texto; m.Padding = new Padding(4); }
    }
}
