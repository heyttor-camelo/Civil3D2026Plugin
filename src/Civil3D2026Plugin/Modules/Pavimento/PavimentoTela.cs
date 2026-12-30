using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// O que o modulo desenha na tela durante os comandos, sempre TRANSIENTE (nada entra no DWG): numero de cada faixa
/// em pe na vista atual, destaque da faixa sob o cursor, marca da estaca e a area do trecho fechando ao vivo.
/// </summary>
internal sealed class PavimentoTela : IDisposable
{
    public enum Fase { Parado, Escolha, Inicio, Fim }

    private readonly Document _doc;
    private readonly Editor _ed;
    private readonly ModeloPavimento _m;
    private static readonly IntegerCollection Vps = new();
    private static TransientManager TM => TransientManager.CurrentTransientManager;

    private sealed record Rotulo(AcadDb.MText Texto, int Faixa, int Area);
    private readonly List<Rotulo> _rotulos = new();
    private readonly List<AcadDb.Entity> _hover = new();
    private readonly List<AcadDb.Entity> _previa = new();
    private double _vSize = -1, _vTwist; private Point3d _vCentro;
    private double _sMin, _sMax;
    private int _hoverFaixa; private int _hoverArea;
    private double _ultimaEstaca = double.NaN;
    private bool _hachuraOk = true;
    private bool _ligado, _descartado;

    public Fase Modo { get; set; } = Fase.Parado;
    /// <summary>Estaca presa ao alvo escolhido (dentro da faixa ou da area).</summary>
    public Func<double, double>? Prender { get; set; }
    /// <summary>Medida do cursor no lugar da estaca (trecho de area com sentido proprio: distancia ao longo dele).</summary>
    public Func<Pt, double>? Medir { get; set; }
    /// <summary>Linha transversal do alvo numa estaca (marca de inicio/fim).</summary>
    public Func<double, (Pt A, Pt B)?>? Transversal { get; set; }
    /// <summary>Regiao do trecho entre a estaca inicial e a do cursor.</summary>
    public Func<double, Regiao?>? Previa { get; set; }
    public int CorPrevia { get; set; } = 2;
    /// <summary>Cor da solucao (indice ou True Color) da area ao vivo; nula = usa <see cref="CorPrevia"/>.</summary>
    public Autodesk.AutoCAD.Colors.Color? CorSolucao { get; set; }
    public string Titulo { get; set; } = "";
    /// <summary>Limite Alargamento: na escolha, o destaque e a dica mostram so a parte nova da faixa ou da area.</summary>
    public bool SoParteNova { get; set; }
    /// <summary>
    /// Na escolha, o que mais mostrar sob o cursor (faixa, area): regiao preenchida e texto da dica (Prolongar faixas: o
    /// que a faixa ganharia). Chamado so quando a faixa ou a area sob o cursor muda.
    /// </summary>
    public Func<int, int, (Regiao? Regiao, string Dica)?>? Extra { get; set; }
    private string _extraDica = "";

    /// <summary>Regioes fixas preenchidas (marcadas), ate a proxima chamada ou o fim.</summary>
    public void Fixas(IEnumerable<Regiao> regioes, short cor)
    {
        Limpar(_previa);
        double esp = _vSize / 300.0;
        foreach (Regiao r in regioes)
        {
            foreach (var anel in r.Aneis()) Contorno(anel, cor, esp, _previa);
            Preencher(r, _previa, cor, null, 90);
        }
        try { _ed.UpdateScreen(); } catch (System.Exception) { }
    }

    private readonly Dictionary<object, List<AcadDb.Entity>> _chaves = new();

    /// <summary>
    /// Regiao preenchida guardada por chave: so a que entra ou sai e desenhada de novo (Juntar faixas marca e desmarca uma
    /// de cada vez; refazer todas a cada clique levava 100 a 250 ms no VR742).
    /// </summary>
    public void Fixa(object chave, Regiao r, short cor, bool preencher = true)
    {
        if (_chaves.ContainsKey(chave)) return;
        var l = new List<AcadDb.Entity>();
        double esp = _vSize / 300.0;
        foreach (var anel in r.Aneis()) Contorno(anel, cor, esp, l);
        if (preencher) Preencher(r, l, cor, null, 90);
        _chaves[chave] = l;
        try { _ed.UpdateScreen(); } catch (System.Exception) { }
    }

    public void TirarFixa(object chave)
    {
        if (!_chaves.Remove(chave, out var l)) return;
        Limpar(l);
        try { _ed.UpdateScreen(); } catch (System.Exception) { }
    }

    /// <summary>Refaz o destaque sob o cursor (depois de marcar ou desmarcar).</summary>
    public void Redesenhar() { _hoverFaixa = -1; _hoverArea = -1; }

    public PavimentoTela(Document doc, ModeloPavimento modelo)
    {
        _doc = doc; _ed = doc.Editor; _m = modelo;
    }

    public void Ligar()
    {
        if (_ligado) return;
        _ligado = true;
        _ed.PointMonitor += Monitor;
        VerVista(true);
    }

    public void Dispose()
    {
        if (_descartado) return;
        _descartado = true;
        if (_ligado) { try { _ed.PointMonitor -= Monitor; } catch (System.Exception) { } }
        Limpar(_hover); Limpar(_previa);
        foreach (var l in _chaves.Values) Limpar(l);
        _chaves.Clear();
        foreach (Rotulo r in _rotulos) Tirar(r.Texto);
        _rotulos.Clear();
        try { _ed.UpdateScreen(); } catch (System.Exception) { }
    }

    /// <summary>Tira a area ao vivo e a marca (entre um trecho e o seguinte).</summary>
    public void LimparPrevia()
    {
        Limpar(_previa); _ultimaEstaca = double.NaN;
    }

    // ------------------------------------------------------------------ vista

    private static double Var(string nome)
        => Convert.ToDouble(AcApp.GetSystemVariable(nome), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Refaz os numeros quando o zoom, o pan ou o giro da vista mudam.</summary>
    private void VerVista(bool forcar = false)
    {
        double size = Var("VIEWSIZE"), twist = Var("VIEWTWIST");
        var ctrUcs = (Point3d)AcApp.GetSystemVariable("VIEWCTR");
        Point3d ctr = ctrUcs.TransformBy(_ed.CurrentUserCoordinateSystem);
        if (!forcar && Math.Abs(size - _vSize) < 1e-6 * size && Math.Abs(twist - _vTwist) < 1e-6
            && ctr.DistanceTo(_vCentro) < 0.01 * size) return;
        _vSize = size; _vTwist = twist; _vCentro = ctr;
        var tela = (Point2d)AcApp.GetSystemVariable("SCREENSIZE");
        double larg = tela.Y > 1 ? size * tela.X / tela.Y : size * 1.8;
        double raio = 0.5 * Math.Sqrt(size * size + larg * larg);
        EstAf c = _m.Eixo.Projetar(new Pt(ctr.X, ctr.Y));
        _sMin = c.Estaca - raio; _sMax = c.Estaca + raio;
        RefazerRotulos(ctr, raio, size);
        RefazerHover();
    }

    private void RefazerRotulos(Point3d ctr, double raio, double size)
    {
        foreach (Rotulo r in _rotulos) Tirar(r.Texto);
        _rotulos.Clear();
        double altura = size / 38.0;
        double passo = Math.Max(5.0, size / 2.2);
        void Por(string texto, Pt p, int faixa, int area, short cor)
        {
            if (Math.Sqrt((p.X - ctr.X) * (p.X - ctr.X) + (p.Y - ctr.Y) * (p.Y - ctr.Y)) > raio) return;
            var mt = new AcadDb.MText();
            mt.SetDatabaseDefaults(_doc.Database);
            mt.Contents = "{\\fArial|b1|i0|c0|p34;" + texto + "}";
            mt.TextHeight = altura;
            mt.Attachment = AcadDb.AttachmentPoint.MiddleCenter;
            mt.Location = new Point3d(p.X, p.Y, 0);
            mt.Rotation = -_vTwist;           // em pe na vista atual
            mt.ColorIndex = cor;
            if (Por_(mt)) _rotulos.Add(new Rotulo(mt, faixa, area));
        }
        foreach (var (faixa, pos, _) in _m.Rotulos(_sMin, _sMax, passo))
            Por(faixa.Numero.ToString(System.Globalization.CultureInfo.InvariantCulture), pos, faixa.Numero, 0, 2);
        foreach (AreaAParte a in _m.Areas)
        {
            if (a.Ate < _sMin || a.De > _sMax) continue;
            string t = a.UnidaAFaixa > 0 ? a.Codigo + "→" + a.UnidaAFaixa : a.Codigo;
            Por(t, _m.Eixo.PontoLivre(a.Referencia), 0, a.Id, 4);
        }
    }

    // ------------------------------------------------------------------ cursor

    private void Monitor(object sender, PointMonitorEventArgs e)
    {
        try
        {
            if (Modo == Fase.Parado) return;
            VerVista();
            Point3d w = e.Context.PointComputed ? e.Context.ComputedPoint : e.Context.RawPoint;
            var p = new Pt(w.X, w.Y);
            switch (Modo)
            {
                case Fase.Escolha: Escolha(p, e); break;
                case Fase.Inicio:
                case Fase.Fim: Estaca_(p, e); break;
            }
        }
        catch (System.Exception ex)
        {
            // nunca deixar excecao do movimento do cursor chegar ao AutoCAD
            PluginLog.Diag("PAVIMENTO", "Monitor: " + ex.Message);
        }
    }

    private void Escolha(Pt p, PointMonitorEventArgs e)
    {
        Tira? t = _m.FaixaEm(p);
        AreaAParte? a = t == null ? _m.AreaEm(p) : null;
        // area unida a uma faixa faz parte dela: o destaque e o clique valem para a faixa
        int unida = a?.UnidaAFaixa ?? 0;
        int nf = t?.Numero ?? unida, na = a != null && unida == 0 ? a.Id : 0;
        if (nf != _hoverFaixa || na != _hoverArea || SoParteNova != _hoverNova)
        {
            _hoverFaixa = nf; _hoverArea = na; _hoverNova = SoParteNova;
            RefazerHover();
        }
        string nova = (SoParteNova && !double.IsNaN(_areaNova) ? $"\nAlargamento na vista {Estaca.N(_areaNova, "0.0")} m²" : "") + _extraDica;
        if (t != null)
        {
            EstAf ea = _m.Eixo.Projetar(p);
            e.AppendToolTipText($"Faixa {t.Numero}\nEstaca {Estaca.Texto(ea.Estaca)}\nLargura {Estaca.N(t.AfastDir(ea.Estaca) - t.AfastEsq(ea.Estaca), "0.00")} m" + nova);
        }
        else if (a != null && unida > 0)
            e.AppendToolTipText($"Faixa {unida}\nÁrea {a.Codigo} unida\n{Estaca.N(a.Area.Area, "0.0")} m²" + nova);
        else if (a != null)
            e.AppendToolTipText($"Área {a.Codigo}\nEstaca {Estaca.Texto(a.De)} a {Estaca.Texto(a.Ate)}\n{Estaca.N(a.Area.Area, "0.0")} m²" +
                (SoParteNova && !double.IsNaN(_areaNova) ? $"\nAlargamento {Estaca.N(_areaNova, "0.0")} m²" : "") + _extraDica);
    }

    private bool _hoverNova;
    private double _areaNova = double.NaN;

    private void RefazerHover()
    {
        Limpar(_hover);
        _areaNova = double.NaN;
        foreach (Rotulo r in _rotulos)
        {
            bool dest = (r.Faixa > 0 && r.Faixa == _hoverFaixa) || (r.Area > 0 && r.Area == _hoverArea);
            short cor = dest ? (short)1 : r.Faixa > 0 ? (short)2 : (short)4;
            double alt = _vSize / 38.0 * (dest ? 1.5 : 1.0);
            if (r.Texto.ColorIndex == cor && Math.Abs(r.Texto.TextHeight - alt) < 1e-9) continue;
            r.Texto.ColorIndex = cor; r.Texto.TextHeight = alt;
            try { TM.UpdateTransient(r.Texto, Vps); } catch (System.Exception) { }
        }
        if (Modo != Fase.Escolha) return;
        double esp = _vSize / 350.0;
        _extraDica = "";
        if (Extra != null)
        {
            try
            {
                var x = Extra(_hoverFaixa, _hoverArea);
                if (x is { } v)
                {
                    _extraDica = v.Dica.Length > 0 ? "\n" + v.Dica : "";
                    if (v.Regiao is Regiao rx && !rx.Vazia)
                    {
                        foreach (var anel in rx.Aneis()) Contorno(anel, 1, esp * 1.5, _hover);
                        Preencher(rx, _hover, 1, null, 140);
                    }
                }
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Previa extra: " + ex.Message); }
        }
        // Alargamento: o contorno inteiro fica fino (so para situar) e a parte nova, que e o que vai ser hachurado, grossa
        double inteiro = SoParteNova ? esp * 0.35 : esp;
        if (_hoverFaixa > 0)
        {
            foreach (Tira t in _m.Faixas.Where(t => t.Numero == _hoverFaixa && t.De < _sMax && t.Ate > _sMin))
                Contorno(_m.ContornoTira(t, _sMin, _sMax), 1, inteiro, _hover);
            foreach (AreaAParte u in _m.Areas.Where(u => u.UnidaAFaixa == _hoverFaixa && u.De < _sMax && u.Ate > _sMin))
                foreach (var anel in u.Area.Aneis()) Contorno(anel, 1, inteiro, _hover);
            if (SoParteNova) Nova(() => _m.FatiaNovaFaixa(_hoverFaixa, Math.Max(_sMin, _m.Eixo.Inicio), Math.Min(_sMax, _m.Eixo.Fim)), esp);
        }
        else if (_hoverArea > 0)
        {
            AreaAParte? a = _m.Areas.FirstOrDefault(x => x.Id == _hoverArea);
            if (a == null) return;
            foreach (var anel in a.Area.Aneis()) Contorno(anel, 1, inteiro, _hover);
            if (SoParteNova) Nova(() => _m.FatiaNovaArea(a), esp);
        }
    }

    private void Nova(Func<Regiao> calcular, double esp)
    {
        try
        {
            Regiao r = calcular();
            _areaNova = r.Area;
            foreach (var anel in r.Aneis()) Contorno(anel, 1, esp, _hover);
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Destaque da parte nova: " + ex.Message); }
    }

    private void Estaca_(Pt p, PointMonitorEventArgs e)
    {
        double s = Medir != null ? Medir(p) : _m.Eixo.Projetar(p).Estaca;
        if (Prender != null) s = Prender(s);
        e.AppendToolTipText((Titulo.Length > 0 ? Titulo + "\n" : "") + (Medir != null ? "Distância " + Estaca.N(s, "0.00") + " m" : "Estaca " + Estaca.Texto(s)));
        if (!double.IsNaN(_ultimaEstaca) && Math.Abs(s - _ultimaEstaca) < Math.Max(0.02, _vSize / 2000.0)) return;
        _ultimaEstaca = s;
        Limpar(_previa);
        double esp = _vSize / 300.0;
        var tv = Transversal?.Invoke(s);
        if (tv != null) Contorno(new List<Pt> { tv.Value.A, tv.Value.B }, 1, esp, _previa, fechado: false);
        if (Modo != Fase.Fim || Previa == null) return;
        Regiao? r = Previa(s);
        if (r == null || r.Vazia) return;
        var aneis = r.Aneis();
        foreach (var anel in aneis) Contorno(anel, CorPrevia, esp, _previa, corReal: CorSolucao);
        Preencher(r);
        e.AppendToolTipText($"Área {Estaca.N(r.Area, "0.0")} m²");
    }

    // ------------------------------------------------------------------ desenho transiente

    private bool Por_(AcadDb.Entity en, TransientDrawingMode modo = TransientDrawingMode.DirectShortTerm)
    {
        try
        {
            if (TM.AddTransient(en, modo, 128, Vps)) return true;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Transiente: " + ex.Message); }
        en.Dispose();
        return false;
    }

    private static void Tirar(AcadDb.Entity en)
    {
        try { TM.EraseTransient(en, Vps); } catch (System.Exception) { }
        en.Dispose();
    }

    private static void Limpar(List<AcadDb.Entity> lista)
    {
        foreach (AcadDb.Entity en in lista) Tirar(en);
        lista.Clear();
    }

    private void Contorno(List<Pt> pts, int cor, double espessura, List<AcadDb.Entity> lista, bool fechado = true,
        Autodesk.AutoCAD.Colors.Color? corReal = null)
    {
        if (pts.Count < 2) return;
        var pl = new AcadDb.Polyline(pts.Count) { ColorIndex = cor };
        if (corReal != null) pl.Color = corReal;
        for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
        pl.Closed = fechado && pts.Count > 2;
        pl.ConstantWidth = espessura;
        if (Por_(pl)) lista.Add(pl);
    }

    // preenchimento da area ao vivo; se a hachura transiente nao funcionar nesta maquina, fica so o contorno
    private void Preencher(Regiao r) => Preencher(r, _previa, CorPrevia, CorSolucao, 110);

    private void Preencher(Regiao r, List<AcadDb.Entity> lista, int cor, Autodesk.AutoCAD.Colors.Color? corReal, byte transparencia)
    {
        if (!_hachuraOk) return;
        foreach (Regiao parte in r.Partes())
        {
            AcadDb.Hatch? h = null;
            try
            {
                h = new AcadDb.Hatch();
                h.SetDatabaseDefaults(_doc.Database);
                h.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, "SOLID");
                h.ColorIndex = cor;
                if (corReal != null) h.Color = corReal;
                h.Transparency = new Autodesk.AutoCAD.Colors.Transparency(transparencia);
                var aneis = parte.Aneis();
                for (int i = 0; i < aneis.Count; i++)
                {
                    var (loop, bulges) = PavimentoHatch.Laco(aneis[i]);
                    if (loop.Count < 4) continue;
                    h.AppendLoop((i == 0 ? AcadDb.HatchLoopTypes.External : AcadDb.HatchLoopTypes.Default) | AcadDb.HatchLoopTypes.Polyline, loop, bulges);
                }
                h.EvaluateHatch(false);
                if (Por_(h)) lista.Add(h);
            }
            catch (System.Exception ex)
            {
                _hachuraOk = false;
                h?.Dispose();
                PluginLog.Diag("PAVIMENTO", "Preenchimento ao vivo desligado: " + ex.Message);
                return;
            }
        }
    }
}
