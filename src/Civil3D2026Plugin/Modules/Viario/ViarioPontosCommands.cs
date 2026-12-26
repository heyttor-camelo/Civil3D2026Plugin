using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Civil3D2026Plugin.Infrastructure;

using CoreApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// C3DVIARIOPONTO: alargamento por pontos arrastados no meio-fio. O primeiro clique pega o meio-fio (o ponto nasce ali)
/// ou um ponto ja lancado; o segundo diz onde ele fica, ou a largura e digitada. A rede acompanha o cursor, na planta e
/// na vista 3D.
/// </summary>
internal static class ViarioPontosCommands
{
    /// <summary>Um ponto pego nao anda mais que isto de uma vez: acima, foi uma coordenada digitada sem querer (m).</summary>
    private const double Longe = 2000.0;

    private sealed record Mudanca(string Eixo, AxisEvent? Antes, AxisEvent? Depois);

    public static void Command(Document doc)
    {
        Editor ed = doc.Editor;
        Stack<Mudanca> feitas = new();
        Action<ViarioResult>? contar = null;

        while (true)
        {
            (List<AxisInput> eixos, ViarioResult rede, HashSet<string> linhas) = ViarioSync.ComputeCurrent(doc.Database);
            if (eixos.Count == 0)
            {
                ed.WriteMessage("\n  Sem eixos na rede: lance uma via primeiro (C3DVIARIOEIXO).");
                return;
            }

            contar?.Invoke(rede);
            contar = null;

            EscolherPontoJig escolher = new(rede, feitas.Count > 0);
            PromptResult r = SemOsnap.Drag(ed, escolher);
            if (escolher.Desfazer)
            {
                Mudanca ultima = feitas.Pop();
                ed.WriteMessage(Gravar(doc, ultima.Eixo, ultima.Depois, ultima.Antes) ? "\n  Ultima mudanca desfeita." : "\n  Nada para desfazer.");
                continue;
            }

            if (escolher.Terminou || r.Status != PromptStatus.OK)
                return;
            if (escolher.Pego is not PontoPego pego)
            {
                ed.WriteMessage("\n  Nenhum meio-fio de via perto do clique.");
                continue;
            }

            if (Arrastar(doc, pego, eixos, rede, linhas) is not (bool aceito, var novo))
                return;
            if (!aceito)
            {
                ed.WriteMessage("\n  Sem largura a mais: nenhum ponto criado.");
                continue;
            }

            if (Igual(pego.Gravado, novo))
                continue;
            if (novo is { Cabe: false })
            {
                ed.WriteMessage("\n  Este alargamento ja tem todos os pontos que cabem nele: apague um ponto ou crie outro alargamento ao lado.");
                continue;
            }

            if (!Gravar(doc, pego.Eixo.Key, pego.Gravado, novo))
            {
                ed.WriteMessage("\n  O alargamento mudou no desenho: clique de novo.");
                continue;
            }

            feitas.Push(new Mudanca(pego.Eixo.Key, pego.Gravado, novo));
            contar = depois => ed.WriteMessage("\n  " + ViarioPontos.Contar(depois, pego, novo));
        }
    }

    /// <summary>
    /// O segundo clique. Nulo quando o usuario saiu do comando (Esc); Aceito falso quando nao ha o que gravar; Novo nulo
    /// quando o alargamento foi apagado.
    /// </summary>
    private static (bool Aceito, AxisEvent? Novo)? Arrastar(Document doc, PontoPego pego, List<AxisInput> eixos, ViarioResult rede, HashSet<string> linhas)
    {
        Editor ed = doc.Editor;
        EngineSettings opcoes = ViarioSync.EngineSettingsFor(doc.Database);
        while (true)
        {
            ArrastarPontoJig jig = new(pego, eixos, opcoes, linhas, rede);
            jig.Preparar(ed);
            PromptResult r = ed.Drag(jig);
            switch (jig.Palavra)
            {
                case "Raio":
                    PromptDoubleOptions raio = new($"\nRaio da concordancia, medido na face do meio-fio (m), 0 = canto vivo <{N(pego.Ponto.Raio)}>: ")
                    {
                        AllowNone = true, AllowNegative = false, AllowZero = true
                    };
                    PromptDoubleResult lido = ed.GetDouble(raio);
                    if (lido.Status == PromptStatus.OK)
                        pego = ViarioPontos.ComRaio(pego, lido.Value);
                    continue;
                case "Apagar":
                    return (true, ViarioPontos.SemPonto(pego));
                case "Todos":
                    return (true, null);
            }

            if (jig.Digitado is string texto)
            {
                if (double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v >= 0)
                    return Fechar(pego, jig.Com(v));
                ed.WriteMessage(pego.Ponta ? "\n  Digite a distancia em metros, ou clique." : "\n  Digite a largura em metros, ou clique.");
                continue;
            }

            if (jig.Enter)
                return Fechar(pego, pego.Existe ? pego.Evento : jig.Com(ViarioPontos.LarguraDeFabrica));
            if (r.Status != PromptStatus.OK)
                return null;
            if (jig.Distancia() is double digitada)
                return Fechar(pego, jig.Com(digitada));
            if (jig.VirgulaDigitada(Longe))
            {
                ed.WriteMessage("\n  Use ponto no lugar da virgula (3.5): com virgula o AutoCAD entende uma coordenada.");
                continue;
            }

            // Levar o ponto de volta ao meio-fio apaga o alargamento, mas so com o cursor mostrando que era isso.
            if (jig.SemCursor && pego.Gravado is not null && ViarioPontos.OuNada(jig.Evento()) is null)
            {
                ed.WriteMessage("\n  Esse lugar nao alarga a via: clique para fora do meio-fio, digite a largura ou escolha Todos para apagar.");
                continue;
            }

            return Fechar(pego, jig.Evento());
        }
    }

    private static (bool, AxisEvent?) Fechar(PontoPego pego, AxisEvent novo) =>
        (pego.Gravado is not null || ViarioPontos.OuNada(novo) is not null, ViarioPontos.OuNada(novo));

    private static bool Igual(AxisEvent? a, AxisEvent? b) => a is null || b is null ? ReferenceEquals(a, b) : a.Serialize() == b.Serialize();

    /// <summary>Troca o alargamento no eixo e refaz a rede. Falso se ele nao esta mais la.</summary>
    internal static bool Gravar(Document doc, string eixo, AxisEvent? antes, AxisEvent? novo)
    {
        bool trocou = false;
        ViarioElementCommands.ModifyAxisEvents(doc, eixo, eventos => trocou = ViarioPontos.Trocar(eventos, antes, novo));
        if (trocou)
            ViarioSync.Regenerate(doc, quiet: true);
        return trocou;
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>Primeiro clique: os pontos ja lancados aparecem marcados e o meio-fio sob o cursor mostra onde nasceria um novo.</summary>
internal sealed class EscolherPontoJig : DrawJig
{
    private readonly ViarioResult _rede;
    private readonly bool _desfaz;
    private V2? _cursor;

    public EscolherPontoJig(ViarioResult rede, bool desfaz)
    {
        _rede = rede;
        _desfaz = desfaz;
    }

    public PontoPego? Pego { get; private set; }
    public bool Desfazer { get; private set; }
    public bool Terminou { get; private set; }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        JigPromptPointOptions o = new("\nClique no meio-fio que vai alargar, ou num ponto ja lancado" + (_desfaz ? " ou [Desfazer]" : "") + " <terminar>: ")
        {
            UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted, AppendKeywordsToMessage = false
        };
        if (_desfaz)
            o.Keywords.Add("Desfazer");

        PromptPointResult r = prompts.AcquirePoint(o);
        switch (r.Status)
        {
            case PromptStatus.Keyword:
                Desfazer = true;
                return SamplerStatus.OK;
            case PromptStatus.None:
                Terminou = true;
                return SamplerStatus.Cancel;
            case PromptStatus.OK:
                break;
            default:
                return SamplerStatus.Cancel;
        }

        V2 p = new(r.Value.X, r.Value.Y);
        if (_cursor is V2 antes && V2.Dist(antes, p) < 1e-9)
            return SamplerStatus.NoChange;
        _cursor = p;
        double pixel = Tela.Atual().Pixel;
        Pego = ViarioPontos.Pegar(_rede, p, Math.Clamp(12.0 * pixel, 0.3, 5.0), Math.Clamp(16.0 * pixel, 1.0, 10.0));
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        try
        {
            Tela tela = Tela.Atual();
            tela.Pontos(draw, _rede);
            if (Pego is PontoPego pego)
                tela.Marca(draw, pego.Lugar, 12, pego.Existe ? Tela.Aceso : null, pego.Existe ? Tela.Claro : Tela.Aceso);
        }
        catch
        {
            // Marca na tela nunca derruba o comando.
        }

        return true;
    }
}

/// <summary>Segundo clique: o ponto segue o cursor e a rede e refeita a cada movimento.</summary>
internal sealed class ArrastarPontoJig : DrawJig
{
    private readonly PontoPego _pego;
    private readonly List<AxisInput> _eixos;
    private readonly EngineSettings _opcoes;
    private readonly HashSet<string> _linhas;
    private readonly ViarioResult _rede;

    /// <summary>De onde a medida digitada conta: o meio-fio sem o alargamento ou, numa ponta, o ponto vizinho.</summary>
    private readonly V2 _base;

    private V2? _cursor, _antes;
    private (double U, double Largura) _onde, _ondeAntes;
    private Matrix3d _doWcs = Matrix3d.Identity;

    public ArrastarPontoJig(PontoPego pego, List<AxisInput> eixos, EngineSettings opcoes, HashSet<string> linhas, ViarioResult rede)
    {
        _pego = pego;
        _eixos = eixos;
        _opcoes = opcoes;
        _linhas = linhas;
        _rede = rede;
        IReadOnlyList<PontoBordo> pontos = pego.Evento.Pontos;
        _base = ViarioPontos.LugarDe(pego, pego.Ponta ? pontos[pego.Indice == 0 ? 1 : pego.Indice - 1] : pego.Ponto with { Largura = 0 });
        _onde = _ondeAntes = (pego.Ponto.U, pego.Ponto.Largura);
    }

    public string? Palavra { get; private set; }

    /// <summary>Texto que o AutoCAD nao entendeu como ponto nem como opcao.</summary>
    public string? Digitado { get; private set; }

    public bool Enter { get; private set; }

    /// <summary>A medida digitada sem o Dynamic Input conta do LASTPOINT.</summary>
    public void Preparar(Editor ed)
    {
        _doWcs = ed.CurrentUserCoordinateSystem.Inverse();
        try
        {
            CoreApp.SetSystemVariable("LASTPOINT", new Point3d(_base.X, _base.Y, 0).TransformBy(_doWcs));
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag("Viario", "LASTPOINT: " + ex.Message);
        }
    }

    /// <summary>O alargamento com o ponto no cursor.</summary>
    public AxisEvent Evento() => ViarioPontos.Mover(_pego, _onde.U, _onde.Largura);

    /// <summary>O alargamento com a medida digitada: a largura, ou a distancia ate o vizinho numa ponta.</summary>
    public AxisEvent Com(double medida) => _pego.Ponta ? ViarioPontos.MoverPonta(_pego, medida) : ViarioPontos.Mover(_pego, (Distancia() is null ? _onde : _ondeAntes).U, medida);

    /// <summary>Se o AutoCAD so deu a resposta, sem ter mostrado antes onde o cursor estava.</summary>
    public bool SemCursor => _antes is null;

    /// <summary>A medida digitada, ou nulo quando foi um clique (que repete o ultimo lugar do cursor) ou uma coordenada.</summary>
    public double? Distancia() => _cursor is V2 p ? ViarioPontos.Digitada(_base, p, _antes, NoUcs(p)) : null;

    /// <summary>"3,5" digitado: vira a coordenada (3, 5), a partir da base com o Dynamic Input ou da origem do desenho.</summary>
    public bool VirgulaDigitada(double longe)
    {
        if (_cursor is not V2 p)
            return false;
        if (V2.Dist(p, _base) > longe)
            return true;
        if (_antes is not V2 a || V2.Dist(p, a) < 1e-6)
            return false;
        static bool Inteiro(double x) => Math.Abs(x - Math.Round(x)) < 1e-6;
        V2 v = NoUcs(p) - NoUcs(_base);
        return Inteiro(v.X) && Inteiro(v.Y);
    }

    private V2 NoUcs(V2 p)
    {
        Point3d q = new Point3d(p.X, p.Y, 0).TransformBy(_doWcs);
        return new V2(q.X, q.Y);
    }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        string pergunta = _pego.Ponta
            ? "\nPonta do alargamento: clique onde ela fica, digite a distancia ate o ponto vizinho (m) ou [Raio/apagar Todos] <fica>: "
            : _pego.Existe
                ? "\nClique onde o ponto fica, digite a largura a mais (m) ou [Raio/Apagar/apagar Todos] <fica>: "
                : $"\nClique onde o ponto fica, digite a largura a mais (m) ou [Raio] <{ViarioPontos.LarguraDeFabrica.ToString("0.##", CultureInfo.InvariantCulture)}>: ";
        JigPromptPointOptions o = new(pergunta)
        {
            UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted | UserInputControls.AcceptOtherInputString,
            BasePoint = new Point3d(_base.X, _base.Y, 0), UseBasePoint = true, Cursor = CursorType.RubberBand, AppendKeywordsToMessage = false
        };
        o.Keywords.Add("Raio");
        if (_pego.Existe && !_pego.Ponta)
            o.Keywords.Add("Apagar");
        if (_pego.Existe)
            o.Keywords.Add("Todos");

        PromptPointResult r = prompts.AcquirePoint(o);
        switch (r.Status)
        {
            case PromptStatus.Keyword:
                Palavra = r.StringResult;
                return SamplerStatus.OK;
            case PromptStatus.Other:
                Digitado = r.StringResult ?? "";
                return SamplerStatus.Cancel;
            case PromptStatus.None:
                Enter = true;
                return SamplerStatus.Cancel;
            case PromptStatus.OK:
                break;
            default:
                return SamplerStatus.Cancel;
        }

        V2 p = new(r.Value.X, r.Value.Y);
        if (_cursor is V2 c && V2.Dist(c, p) < 1e-9)
            return SamplerStatus.NoChange;
        (_antes, _cursor) = (_cursor, p);
        (_ondeAntes, _onde) = (_onde, ViarioPontos.Medir(_pego, p));
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        try
        {
            AxisEvent novo = Evento();
            PontoBordo ponto = novo.Pontos[_pego.Indice];
            V2 lugar = ViarioPontos.LugarDe(_pego, ponto);
            List<AxisInput> eixos = ViarioPontos.Trocar(_eixos, _pego, novo), perto = ViarioPreview.Near(eixos, lugar);
            ViarioPreview.DrawChanges(draw, ViarioEngine.Compute(perto, _opcoes), _linhas, perto.Count < eixos.Count ? Box2.Empty.Add(lugar).Inflate(300.0) : null);

            Tela tela = Tela.Atual();
            tela.Pontos(draw, _rede, _pego.Gravado);
            foreach (PontoBordo p in novo.Pontos)
                tela.Marca(draw, ViarioPontos.LugarDe(_pego, p), p == ponto ? 12 : 9, p == ponto ? Tela.Aceso : Tela.Laranja, Tela.Claro);
            tela.Rotulo(draw, lugar, ViarioPontos.Rotulo(novo, _pego.Indice, ViarioPontos.EstacaDe(_pego, ponto.U)));
        }
        catch
        {
            // Previa nunca derruba o comando.
        }

        return true;
    }
}

/// <summary>Marcas e textos de tamanho fixo na tela, desenhados dentro de um jig.</summary>
internal readonly struct Tela
{
    // As cores das marcas de grip do Pavimento: laranja com borda clara, ambar com o cursor em cima.
    public static readonly EntityColor Laranja = new(255, 159, 85), Aceso = new(255, 224, 130), Claro = new(255, 255, 255);
    private static readonly EntityColor Papel = new(240, 240, 240), Moldura = new(160, 160, 160), Tinta = new(40, 40, 40);

    /// <summary>Distancia entre as linhas que pintam uma area (pixels): tres por pixel nao deixam fresta, nem com a suavizacao ligada.</summary>
    private const double Trama = 0.34;

    /// <summary>Letra de traco: sai inteira no arraste, e a caixa e medida por ela.</summary>
    private const string Fonte = "romans.shx";

    private readonly Vector3d _x, _y;
    private readonly AcadDb.ObjectId _continuo;

    private Tela(double pixel, double giro, AcadDb.ObjectId continuo)
    {
        Pixel = pixel;
        _x = new Vector3d(Math.Cos(giro), -Math.Sin(giro), 0);
        _y = new Vector3d(Math.Sin(giro), Math.Cos(giro), 0);
        _continuo = continuo;
    }

    /// <summary>Unidades do desenho num pixel.</summary>
    public double Pixel { get; }

    /// <summary>O ultimo rotulo desenhado: o ponto dele e a caixa, em pixels a partir do ponto. O teste na tela le os pixels dali.</summary>
    internal static (V2 Ponto, double X, double Y, double Largura, double Altura, string Texto)? UltimoRotulo { get; private set; }

    public static Tela Atual()
    {
        try
        {
            double altura = Convert.ToDouble(CoreApp.GetSystemVariable("VIEWSIZE"), CultureInfo.InvariantCulture);
            double giro = Convert.ToDouble(CoreApp.GetSystemVariable("VIEWTWIST"), CultureInfo.InvariantCulture);
            return new Tela(altura / Math.Max(((Point2d)CoreApp.GetSystemVariable("SCREENSIZE")).Y, 100.0), giro,
                AcadDb.HostApplicationServices.WorkingDatabase?.ContinuousLinetype ?? AcadDb.ObjectId.Null);
        }
        catch
        {
            return new Tela(0.05, 0, AcadDb.ObjectId.Null);
        }
    }

    private Point3d Em(V2 p, double x, double y) => new Point3d(p.X, p.Y, 0) + (_x * (x * Pixel)) + (_y * (y * Pixel));

    /// <summary>Linha fina e continua, qualquer que seja o Linetype e o Lineweight correntes do desenho.</summary>
    private void Traco(WorldDraw draw, EntityColor cor)
    {
        SubEntityTraits t = draw.SubEntityTraits;
        t.TrueColor = cor;
        t.LineWeight = AcadDb.LineWeight.LineWeight000;
        if (!_continuo.IsNull)
            t.LineType = _continuo;
    }

    /// <summary>
    /// Area cheia, pintada com linhas coladas. Durante o arraste o AutoCAD mostra a 50% tudo que e preenchimento
    /// (Polygon com FillAlways e polilinha com largura; medido na tela em 26/12/2026) e o desenho aparece por tras.
    /// As linhas saem inteiras.
    /// </summary>
    private void Pintar(WorldDraw draw, V2 p, double x, double y, double largura, double altura, EntityColor cor)
    {
        int n = Math.Max(1, (int)Math.Ceiling(altura / Trama));
        using Point3dCollection pontos = new();
        for (int i = 0; i <= n; i++)
        {
            double h = y + (altura * i / n);
            pontos.Add(Em(p, i % 2 == 0 ? x : x + largura, h));
            pontos.Add(Em(p, i % 2 == 0 ? x + largura : x, h));
        }

        Traco(draw, cor);
        draw.Geometry.Polyline(pontos, Vector3d.ZAxis, IntPtr.Zero);
    }

    private void Caixa(WorldDraw draw, V2 p, double x, double y, double largura, double altura, EntityColor? dentro, EntityColor borda)
    {
        if (dentro is EntityColor cor)
            Pintar(draw, p, x, y, largura, altura, cor);
        using Point3dCollection pontos = new() { Em(p, x, y), Em(p, x + largura, y), Em(p, x + largura, y + altura), Em(p, x, y + altura), Em(p, x, y) };
        Traco(draw, borda);
        draw.Geometry.Polyline(pontos, Vector3d.ZAxis, IntPtr.Zero);
    }

    /// <summary>Quadrado centrado no ponto; sem cor de dentro, so a borda.</summary>
    public void Marca(WorldDraw draw, V2 p, double lado, EntityColor? dentro, EntityColor borda) => Caixa(draw, p, -lado / 2, -lado / 2, lado, lado, dentro, borda);

    /// <summary>Caminho com espessura fixa na tela: a faixa larga sai a 50% no arraste, a linha do meio sai inteira.</summary>
    public void Linha(WorldDraw draw, GPath caminho, double espessura, EntityColor cor)
    {
        if (caminho.IsEmpty)
            return;
        using AcadDb.Polyline linha = ViarioStore.ToPolyline(caminho.Segs.ToList(), false);
        linha.ConstantWidth = espessura * Pixel;
        linha.Color = Autodesk.AutoCAD.Colors.Color.FromRgb(cor.Red, cor.Green, cor.Blue);
        linha.LineWeight = AcadDb.LineWeight.LineWeight000;
        if (!_continuo.IsNull)
            linha.LinetypeId = _continuo;
        draw.Geometry.Draw(linha);
        linha.ConstantWidth = 0;
        draw.Geometry.Draw(linha);
    }

    /// <summary>Os pontos lancados na rede, menos os do alargamento que esta sendo mudado.</summary>
    public void Pontos(WorldDraw draw, ViarioResult rede, AxisEvent? menos = null)
    {
        foreach (ContornoInfo c in rede.Contornos)
        {
            if (menos is not null && ReferenceEquals(c.Evento, menos))
                continue;
            foreach (PontoContorno p in c.Pontos)
                Marca(draw, p.P, 9, Laranja, Claro);
        }
    }

    /// <summary>Texto numa caixa clara, acima e a direita do ponto (fora do cursor, que tem as dicas dele embaixo).</summary>
    public void Rotulo(WorldDraw draw, V2 p, string texto)
    {
        const double altura = 11, folga = 6, x = 14, y = 12;
        using TextStyle letra = new() { FileName = Fonte, TextSize = altura * Pixel, XScale = 1.0 };
        double largura = Medir(draw, letra, texto, altura) + (2 * folga);
        Caixa(draw, p, x, y, largura, altura + (2 * folga), Papel, Moldura);
        Traco(draw, Tinta);
        draw.Geometry.Text(Em(p, x + folga, y + folga), Vector3d.ZAxis, _x, texto, true, letra);
        UltimoRotulo = (p, x, y, largura, altura + (2 * folga), texto);
    }

    /// <summary>Largura do texto na letra do rotulo (pixels). Se o AutoCAD nao medir, uma conta folgada pelo numero de letras.</summary>
    private double Medir(WorldDraw draw, TextStyle letra, string texto, double altura)
    {
        double folgada = texto.Length * altura * 0.95;
        try
        {
            _ = letra.LoadStyleRec;
            AcadDb.Extents2d caixa = letra.ExtentsBox(texto, true, true, draw);
            double medida = Math.Max(caixa.MaxPoint.X, caixa.MaxPoint.X - caixa.MinPoint.X) / Pixel;
            return double.IsFinite(medida) && medida > altura && medida < 2.0 * folgada ? medida : folgada;
        }
        catch
        {
            return folgada;
        }
    }
}
