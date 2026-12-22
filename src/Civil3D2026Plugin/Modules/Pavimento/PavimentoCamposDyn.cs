
using System.Runtime.InteropServices;


using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using CoreApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Campos junto ao cursor no pedido de estaca (como os do Dynamic Input): Estaca, Extensao (da outra ponta) e Delta (da
/// posicao atual do grip). Tab troca de campo, Enter aplica, Esc cancela; o valor acompanha o cursor ate ser digitado e
/// fica travado depois (o sentido da extensao segue o lado do cursor). Feito a mao porque a cota dinamica do jig nao
/// aparece no Civil do Heyvid (22/12/2026: so os campos X | Y das coordenadas). As teclas sao tiradas antes do AutoCAD
/// (PreTranslateMessage): digitos, virgula, ponto, +, - e m vao para o campo; letras seguem para a linha de comando.
/// </summary>
internal sealed class PavimentoCamposDyn : IDisposable
{
    internal sealed class Campo
    {
        public string Nome = "";
        public string Tipo = "";      // "estaca", "ext", "delta"
        public string Texto = "";     // digitado
        public bool Digitado => Texto.Length > 0;
    }

    private readonly List<Campo> _campos = new();
    private int _ativo;
    private int _travado = -1;           // campo que manda no valor (o ultimo digitado)
    private readonly double? _base, _origem;
    private bool _ligado, _fechado;
    private double _estaca;              // valor ao vivo (cursor) ou travado
    public int Sentido { get; set; } = 1;
    /// <summary>Estaca vinda do campo digitado; nula = nada digitado (vale o cursor).</summary>
    public double? Valor { get; private set; }
    /// <summary>Enter apertado com um campo digitado.</summary>
    public bool Confirmado { get; private set; }
    /// <summary>Chamado quando o valor digitado muda (previa sem mexer o mouse).</summary>
    public Action<double>? Mudou { get; set; }
    public Func<double, double> Prender { get; set; } = s => s;

    public PavimentoCamposDyn(string nomeEstaca, double? base_, double? origem, bool extensao, int sentido)
    {
        _base = base_; _origem = origem; Sentido = sentido;
        _campos.Add(new Campo { Nome = nomeEstaca, Tipo = "estaca" });
        if (extensao && base_ != null) _campos.Add(new Campo { Nome = "Extensão", Tipo = "ext" });
        if (origem != null) _campos.Add(new Campo { Nome = "Delta", Tipo = "delta" });
        _ativo = _campos.Count > 1 ? 1 : 0;
    }

    /// <summary>Dynamic Input ligado (DYNMODE positivo): so entao os campos aparecem.</summary>
    public static bool DynLigado()
    {
        try { return Convert.ToInt32(CoreApp.GetSystemVariable("DYNMODE"), System.Globalization.CultureInfo.InvariantCulture) > 0; }
        catch (System.Exception) { return false; }
    }

    public void Ligar(double estaca)
    {
        if (_ligado) return;
        _ligado = true;
        _estaca = estaca;
        CoreApp.PreTranslateMessage += Tecla;

    }

    public void Dispose()
    {
        if (_fechado) return;
        _fechado = true;
        if (_ligado) { try { CoreApp.PreTranslateMessage -= Tecla; } catch (System.Exception) { } }
    }

    /// <summary>Estaca do cursor (chamado pelo jig a cada movimento).</summary>
    public void Cursor(double estaca, int sentido)
    {
        Sentido = sentido;
        if (_travado < 0) _estaca = estaca;
        else Recalcular();
    }

    // ------------------------------------------------------------------ valores

    private double? Ler(Campo c)
    {
        string x = c.Texto.Replace(" ", "");
        if (c.Tipo == "estaca") return Palavra?.Invoke(x) ?? (Estaca.Ler(x, out double s) ? s : null);
        if (!double.TryParse(x.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v))
            return null;
        if (c.Tipo == "ext" && _base is double b) return b + Sentido * (v < 0 ? -1 : 1) * Math.Abs(v);
        if (c.Tipo == "delta" && _origem is double o) return o + v;
        return null;
    }

    private void Recalcular()
    {
        if (_travado < 0) { Valor = null; return; }
        if (Ler(_campos[_travado]) is double v)
        {
            double p = Prender(v);
            bool mudou = Valor is not double a || Math.Abs(a - p) > 1e-6;
            Valor = p; _estaca = p;
            if (mudou) { try { Mudou?.Invoke(p); } catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Previa do campo: " + ex.Message); } }
        }
    }

    /// <summary>Texto mostrado no campo: o digitado ou o valor ao vivo.</summary>
    internal string Mostrado(Campo c)
    {
        if (c.Digitado) return c.Texto;
        return c.Tipo switch
        {
            "estaca" => Estaca.Texto(_estaca),
            "ext" => _base is double b ? Estaca.N(Math.Abs(_estaca - b), "0.00") : "",
            "delta" => _origem is double o ? (_estaca - o >= 0 ? "" : "-") + Estaca.N(Math.Abs(_estaca - o), "0.00") : "",
            _ => "",
        };
    }

    // ------------------------------------------------------------------ teclado

    private const int WmKeyDown = 0x0100;
    private const int VkBack = 0x08, VkTab = 0x09, VkReturn = 0x0D, VkSpace = 0x20, VkEscape = 0x1B;

    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] estado);
    [DllImport("user32.dll")] private static extern int ToUnicode(uint vk, uint scan, byte[] estado, [Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder buf, int tam, uint flags);

    /// <summary>Palavras do campo da estaca ("fim", "end", "inicio", "start"...): estaca da ponta, ou nulo.</summary>
    public Func<string, double?>? Palavra { get; set; }
    /// <summary>Enter com so "e" no campo: o usuario quis a opcao Estaca da linha de comando.</summary>
    public bool PediuOpcaoEstaca { get; private set; }
    private static readonly string[] Palavras = { "fim", "final", "end", "inicio", "ini", "start" };

    private void Tecla(object? sender, Autodesk.AutoCAD.ApplicationServices.PreTranslateMessageEventArgs e)
    {
        try
        {
            if (_fechado || e.Message.message != WmKeyDown) return;
            int vk = (int)e.Message.wParam.ToInt64();
            if (vk == VkTab)
            {
                _ativo = (_ativo + 1) % _campos.Count;
                e.Handled = true; Redesenhar(); return;
            }
            if (vk == VkBack)
            {
                Campo c = _campos[_ativo];
                if (!c.Digitado) return;
                c.Texto = c.Texto[..^1];
                if (!c.Digitado && _travado == _ativo) { _travado = _campos.FindIndex(x => x.Digitado); }
                Recalcular();
                e.Handled = true; Redesenhar(); return;
            }
            if (vk is VkReturn or VkSpace)
            {
                Campo ce = _campos.Find(x => x.Tipo == "estaca")!;
                if (Valor == null && ce != null && ce.Texto.Length > 0 && char.IsLetter(ce.Texto[0]))
                {
                    // "e" + Enter: opcao Estaca (o "e" foi parar no campo por ser o comeco de "end")
                    PediuOpcaoEstaca = ce.Texto.Equals("e", StringComparison.OrdinalIgnoreCase);
                    ce.Texto = ""; _travado = -1;
                    return;
                }
                if (Valor != null) Confirmado = true;   // segue para o AutoCAD: o pedido termina e o valor digitado vale
                return;
            }
            if (vk == VkEscape) return;
            var est = new byte[256];
            if (!GetKeyboardState(est)) return;
            var sb = new System.Text.StringBuilder(4);
            uint scan = (uint)((e.Message.lParam.ToInt64() >> 16) & 0xFF);
            if (ToUnicode((uint)vk, scan, est, sb, sb.Capacity, 4) != 1) return; // flag 4: nao mexe no estado das teclas mortas
            char ch = sb[0];
            if (char.IsLetter(ch) && _campos.FindIndex(x => x.Tipo == "estaca") is int ie and >= 0)
            {
                // palavra no campo da estaca: so letras que formam o comeco de fim/final/end/inicio/ini/start
                Campo ce = _campos[ie];
                string atual = ce.Digitado && char.IsLetter(ce.Texto[0]) ? ce.Texto : "";
                char l = char.ToLowerInvariant(ch) is 'í' or 'ì' ? 'i' : char.ToLowerInvariant(ch);
                string novo = atual.ToLowerInvariant() + l;
                if (Array.Exists(Palavras, w => w.StartsWith(novo, StringComparison.Ordinal)))
                {
                    _ativo = ie;
                    ce.Texto = atual + ch;
                    _travado = ie;
                    foreach (Campo o in _campos) if (!ReferenceEquals(o, ce)) o.Texto = "";
                    Recalcular();
                    e.Handled = true; Redesenhar(); return;
                }
                if (atual.Length > 0) { e.Handled = true; return; }   // letra que nao forma palavra: ignora
            }
            if (!(char.IsDigit(ch) || ch is ',' or '.' or '+' or '-' or 'm' or 'M')) return;
            Campo a = _campos[_ativo];
            if (ch is 'm' or 'M') { if (a.Tipo != "estaca") return; ch = 'm'; }
            if (ch == '+' && a.Tipo != "estaca") return;
            a.Texto += ch;
            _travado = _ativo;
            // so um campo manda: os outros voltam a mostrar o valor calculado
            foreach (Campo o in _campos) if (!ReferenceEquals(o, a)) o.Texto = "";
            Recalcular();
            e.Handled = true; Redesenhar();
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Campo do Dynamic Input: " + ex.Message); }
    }

    // ------------------------------------------------------------------ desenho (no proprio jig, sem janela)

    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    /// <summary>Campos mudaram sem o mouse mexer: o jig redesenha no proximo Sampler.</summary>
    public bool Sujo { get; set; }

    /// <summary>
    /// Pede ao AutoCAD um Sampler sem mexer o mouse (uma mensagem de movimento no mesmo lugar), para o jig redesenhar
    /// os campos depois de uma tecla.
    /// </summary>
    private void Redesenhar()
    {
        Sujo = true;
        try
        {
            if (!GetCursorPos(out POINT p)) return;
            IntPtr h = WindowFromPoint(p);
            if (h == IntPtr.Zero) return;
            POINT c = p;
            ScreenToClient(h, ref c);
            PostMessage(h, 0x0200, IntPtr.Zero, (IntPtr)((c.Y << 16) | (c.X & 0xFFFF)));
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Campos: " + ex.Message); }
    }

    /// <summary>
    /// Desenha os campos junto ao cursor, no jig (WCS): caixa clara com o rotulo e o valor de cada campo, o ativo com a
    /// borda azul e o valor ao vivo selecionado, o travado com o valor em preto. Tamanho em pixels da tela.
    /// </summary>
    public void Desenhar(Autodesk.AutoCAD.GraphicsInterface.WorldDraw wd, Autodesk.AutoCAD.Geometry.Point3d cursor)
    {
        if (_fechado || !_ligado) return;
        double px;
        double giro;
        try
        {
            double altura = Convert.ToDouble(CoreApp.GetSystemVariable("VIEWSIZE"), System.Globalization.CultureInfo.InvariantCulture);
            var tela = (Autodesk.AutoCAD.Geometry.Point2d)CoreApp.GetSystemVariable("SCREENSIZE");
            giro = Convert.ToDouble(CoreApp.GetSystemVariable("VIEWTWIST"), System.Globalization.CultureInfo.InvariantCulture);
            px = altura / Math.Max(1, tela.Y);
        }
        catch (System.Exception) { return; }
        var ux = new Autodesk.AutoCAD.Geometry.Vector3d(Math.Cos(-giro), Math.Sin(-giro), 0);
        var uy = new Autodesk.AutoCAD.Geometry.Vector3d(-Math.Sin(-giro), Math.Cos(-giro), 0);
        var nz = Autodesk.AutoCAD.Geometry.Vector3d.ZAxis;
        Autodesk.AutoCAD.Geometry.Point3d P(double x, double y) => cursor + ux * (x * px) - uy * (y * px);
        var g = wd.Geometry; var t = wd.SubEntityTraits;
        void Caixa(double x, double y, double w, double h, Autodesk.AutoCAD.Colors.EntityColor? fundo, Autodesk.AutoCAD.Colors.EntityColor borda)
        {
            var pts = new Autodesk.AutoCAD.Geometry.Point3dCollection { P(x, y), P(x + w, y), P(x + w, y + h), P(x, y + h) };
            if (fundo is { } f)
            {
                t.FillType = Autodesk.AutoCAD.GraphicsInterface.FillType.FillAlways;
                t.TrueColor = f;
                g.Polygon(pts);
                t.FillType = Autodesk.AutoCAD.GraphicsInterface.FillType.FillNever;
            }
            t.TrueColor = borda;
            pts.Add(P(x, y));
            g.Polyline(pts, nz, IntPtr.Zero);
        }
        void Texto(double x, double y, double h, string s, Autodesk.AutoCAD.Colors.EntityColor cor)
        {
            t.TrueColor = cor;
            g.Text(P(x, y), nz, ux, h * px, 1.0, 0.0, s);
        }
        static Autodesk.AutoCAD.Colors.EntityColor C(byte r, byte gg, byte b) => new(r, gg, b);
        const double H = 20, Pad = 5, Gap = 8, Txt = 9, Cw = 0.62;   // pixels
        // abaixo da dica do cursor (Faixa / Estaca), que fica logo a direita e embaixo dele
        double x0 = 22, y0 = 50, x = Pad;
        try { t.Transparency = new Autodesk.AutoCAD.Colors.Transparency((byte)255); } catch (System.Exception) { }
        var itens = new List<(Campo C, double X, double WRot, double WVal)>();
        foreach (Campo c in _campos)
        {
            double wr = c.Nome.Length * Txt * Cw + 2;
            double wv = Math.Max(70, (Mostrado(c).Length + 1) * Txt * 0.68 + 12);
            itens.Add((c, x, wr, wv));
            x += wr + 4 + wv + Gap;
        }
        double largura = x - Gap + Pad;
        Caixa(x0, y0, largura, H + 2 * 3, C(240, 240, 240), C(160, 160, 160));
        int i = 0;
        foreach (var (c, cx, wr, wv) in itens)
        {
            bool ativo = i == _ativo;
            double bx = x0 + cx + wr + 4, by = y0 + 3;
            Texto(x0 + cx, y0 + 3 + H * 0.5 + Txt * 0.5, Txt, c.Nome, C(70, 70, 70));
            Caixa(bx, by, wv, H, C(255, 255, 255), ativo ? C(0, 120, 215) : C(180, 180, 180));
            string s = Mostrado(c);
            if (ativo && !c.Digitado && s.Length > 0)
            {
                double ws = s.Length * Txt * 0.68 + 4;
                Caixa(bx + 2, by + 3, Math.Min(ws, wv - 4), H - 6, C(0, 120, 215), C(0, 120, 215));
                Texto(bx + 4, by + H * 0.5 + Txt * 0.5, Txt, s, C(255, 255, 255));
            }
            else
            {
                Texto(bx + 4, by + H * 0.5 + Txt * 0.5, Txt, s, c.Digitado ? C(0, 0, 0) : C(90, 90, 90));
                if (ativo)
                {
                    double cxr = bx + 5 + s.Length * Txt * 0.68;
                    t.TrueColor = C(0, 0, 0);
                    g.WorldLine(P(cxr, by + 4), P(cxr, by + H - 4));
                }
            }
            if (_travado == i) Caixa(bx + wv - 10, by + 7, 7, 6, C(105, 105, 105), C(105, 105, 105));   // travado
            i++;
        }
    }
}
