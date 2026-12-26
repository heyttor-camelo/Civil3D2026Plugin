using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.GraphicsInterface;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// C3DVIARIOSUPER: superelevacao das curvas da via. Clique na curva e confirme ou digite a taxa; a transicao sai da
/// velocidade e da largura da via, ou e digitada. "Todas" poe a taxa da norma nas curvas de uma via.
/// </summary>
internal static class ViarioSuperCommands
{
    /// <summary>O que uma resposta mudou numa via, curva por curva.</summary>
    private sealed record Mudanca(string Eixo, List<(AxisEvent? Antes, AxisEvent? Depois)> Trocas);

    public static void Command(Document doc)
    {
        Editor ed = doc.Editor;
        Stack<Mudanca> feitas = new();
        while (true)
        {
            (List<AxisInput> eixos, ViarioResult rede, _) = ViarioSync.ComputeCurrent(doc.Database);
            if (eixos.Count == 0)
            {
                ed.WriteMessage("\n  Sem eixos na rede: lance uma via primeiro (C3DVIARIOEIXO).");
                return;
            }

            if (rede.Axes.All(a => ViarioSuper.Curvas(a.Path).Count == 0))
            {
                ed.WriteMessage("\n  Nenhuma via da rede tem curva.");
                return;
            }

            double normal = ViarioStore.LoadRelevo(doc.Database).Pista;
            EscolherCurvaJig jig = new(rede, normal, feitas.Count > 0);
            PromptResult r = SemOsnap.Drag(ed, jig);
            if (jig.Palavra == "Desfazer")
            {
                Mudanca ultima = feitas.Pop();
                bool voltou = Gravar(doc, ultima with { Trocas = ultima.Trocas.Select(t => (t.Depois, t.Antes)).ToList() });
                ed.WriteMessage(voltou ? "\n  Ultima mudanca desfeita." : "\n  Nada para desfazer.");
                continue;
            }

            if (jig.Palavra == "Todas")
            {
                if (Todas(ed, rede, normal) is not Mudanca lote)
                    continue;
                if (Gravar(doc, lote))
                {
                    feitas.Push(lote);
                    ed.WriteMessage($"\n  Superelevacao gravada em {lote.Trocas.Count} curva(s).");
                }

                continue;
            }

            if (jig.Terminou || r.Status != PromptStatus.OK)
                return;
            if (jig.Pega is not CurvaPega c)
            {
                ed.WriteMessage("\n  Nenhuma curva de via perto do clique (reta e rotatoria nao tem superelevacao).");
                continue;
            }

            ed.WriteMessage("\n  " + ViarioSuper.Contar(c) + " " + ViarioSuper.Norma(c) + ".");
            if (Perguntar(ed, rede, c) is not (true, var novo))
                return;
            if (c.Gravado?.Serialize() == novo?.Serialize())
            {
                ViarioPanel.FimAoVivo(cancelado: true);
                continue;
            }

            Mudanca uma = new(c.Eixo.Key, new() { (c.Gravado, novo) });
            if (!Gravar(doc, uma))
            {
                ViarioPanel.FimAoVivo(cancelado: true);
                ed.WriteMessage("\n  A curva mudou no desenho: clique de novo.");
                continue;
            }

            feitas.Push(uma);
            ed.WriteMessage("\n  " + ViarioSuper.Contar(ViarioSuper.Com(c, novo)));
        }
    }

    /// <summary>
    /// A taxa da curva, com a vista 3D do painel mostrando como fica. Falso quando o usuario saiu do comando (Esc); sem
    /// elemento quando a curva fica sem superelevacao.
    /// </summary>
    private static (bool Aceito, AxisEvent? Novo) Perguntar(Editor ed, ViarioResult rede, CurvaPega c)
    {
        AxisEvent? novo = ViarioSuper.ComTaxa(c, c.Taxa);
        while (true)
        {
            ViarioPanel.AoVivo(rede.ComSuper(c.Eixo.Key, c.Gravado, novo));
            CurvaPega agora = ViarioSuper.Com(c, novo);
            PromptDoubleOptions o = new($"\nTaxa da superelevacao (%), 0 = sem ela, ou [Transicao{(c.Super is null ? "" : "/Apagar")}] <{N(agora.Taxa * 100.0)}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = true, AppendKeywordsToMessage = false
            };
            o.Keywords.Add("Transicao");
            if (c.Super is not null)
                o.Keywords.Add("Apagar");
            PromptDoubleResult r = ed.GetDouble(o);
            switch (r.Status)
            {
                case PromptStatus.None:
                    return (true, novo);
                case PromptStatus.Keyword when r.StringResult == "Apagar":
                    return (true, null);
                case PromptStatus.Keyword:
                    if (Transicao(ed, agora) is not (true, var outra))
                        return (false, null);
                    novo = outra;
                    continue;
                case PromptStatus.OK when r.Value > ViarioSuper.TaxaMaxima * 100.0:
                    ed.WriteMessage($"\n  A taxa vai de 0 a {N(ViarioSuper.TaxaMaxima * 100.0)}%.");
                    continue;
                case PromptStatus.OK:
                    return (true, ViarioSuper.ComTaxa(agora, r.Value / 100.0));
                default:
                    return (false, null);
            }
        }
    }

    /// <summary>As quatro medidas da transicao, uma por vez; Enter deixa a que esta.</summary>
    private static (bool Aceito, AxisEvent? Novo) Transicao(Editor ed, CurvaPega c)
    {
        foreach ((PontaSuper ponta, string pergunta) in new[]
                 {
                     (PontaSuper.Inicio, "Entrada: a secao comeca a girar quantos metros antes da curva"),
                     (PontaSuper.CheiaDe, "Entrada: a taxa cheia comeca quantos metros dentro da curva"),
                     (PontaSuper.CheiaAte, "Saida: a taxa cheia termina quantos metros antes do fim da curva"),
                     (PontaSuper.Fim, "Saida: a secao termina de girar quantos metros depois da curva")
                 })
        {
            PromptDoubleOptions o = new($"\n{pergunta} ou [Automatica] <{N(ViarioSuper.MedidaDa(c.Super!, ponta))}>: ")
            {
                AllowNone = true, AllowNegative = false, AllowZero = true, AppendKeywordsToMessage = false
            };
            o.Keywords.Add("Automatica");
            PromptDoubleResult r = ed.GetDouble(o);
            if (r.Status == PromptStatus.Keyword)
                return (true, ViarioSuper.ComTransicao(c.Gravado!, null, null));
            if (r.Status == PromptStatus.OK)
                c = ViarioSuper.Com(c, ViarioSuper.ComMedida(c, ponta, r.Value));
            else if (r.Status != PromptStatus.None)
                return (false, null);
        }

        return (true, c.Gravado);
    }

    /// <summary>A taxa da norma nas curvas de uma via, depois de mostrar quais mudam. Nulo quando nada muda.</summary>
    private static Mudanca? Todas(Editor ed, ViarioResult rede, double normal)
    {
        PromptPointResult clique = SemOsnap.GetPoint(ed, "\nClique na via: ");
        if (clique.Status != PromptStatus.OK)
            return null;
        V2 p = ViarioElementCommands.ToWcs(ed, clique.Value);
        AxisInput eixo = rede.Axes.MinBy(a => a.Path.Project(p).Dist)!;
        if (eixo.Path.Project(p).Dist > eixo.Section.EdgeOffset(EdgeLevel.Alinhamento) + 5.0)
        {
            ed.WriteMessage("\n  Nenhuma via perto do clique.");
            return null;
        }

        List<CurvaPega> curvas = ViarioSuper.Listar(eixo, normal), mudam = curvas.Where(c => c.Pedida > 0 && Math.Abs(c.Pedida - (c.Super?.Taxa ?? 0)) > 1e-6).ToList();
        if (mudam.Count == 0)
        {
            ed.WriteMessage(curvas.Count == 0 ? "\n  Esta via nao tem curva." : $"\n  Nada a mudar: {curvas.Count} curva(s) nesta via, com a taxa da norma ou que a dispensam.");
            return null;
        }

        foreach (CurvaPega c in mudam)
        {
            ed.WriteMessage($"\n  {ViarioSuper.Nome(c.Curva)}, estaca {ViarioPlacas.Estaca(c.Curva.S0)}: " +
                            $"{(c.Super is null ? "sem superelevacao" : ViarioSuper.Porcento(c.Super.Taxa, false))} -> {ViarioSuper.Porcento(c.Pedida, false)}");
        }

        PromptKeywordOptions o = new($"\nGravar a taxa da norma nestas {mudam.Count} curva(s)? [Sim/Nao] <Sim>: ", "Sim Nao") { AllowNone = true };
        PromptResult r = ed.GetKeywords(o);
        return r.Status == PromptStatus.None || (r.Status == PromptStatus.OK && r.StringResult == "Sim")
            ? new Mudanca(eixo.Key, mudam.Select(c => (c.Gravado, ViarioSuper.ComTaxa(c, c.Pedida))).ToList())
            : null;
    }

    /// <summary>Troca os elementos no eixo e refaz a rede. Falso se eles nao estao mais la.</summary>
    private static bool Gravar(Document doc, Mudanca m)
    {
        int trocadas = 0;
        ViarioElementCommands.ModifyAxisEvents(doc, m.Eixo, eventos => trocadas = m.Trocas.Count(t => ViarioPontos.Trocar(eventos, t.Antes, t.Depois)));
        if (trocadas > 0)
            ViarioSync.Regenerate(doc, quiet: true);
        return trocadas > 0;
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>A curva debaixo do cursor aparece acesa, com o raio e a taxa que ela pede; as superelevadas, marcadas.</summary>
internal sealed class EscolherCurvaJig : DrawJig
{
    private readonly ViarioResult _rede;
    private readonly double _normal;
    private readonly bool _desfaz;
    private readonly List<CurvaPega> _superelevadas;
    private V2? _cursor;

    public EscolherCurvaJig(ViarioResult rede, double normal, bool desfaz)
    {
        _rede = rede;
        _normal = normal;
        _desfaz = desfaz;
        _superelevadas = rede.Axes.Where(a => a.Events.Any(e => e.Kind == AxisEventKind.Superelevacao))
            .SelectMany(a => ViarioSuper.Listar(a, normal)).Where(c => c.Super is not null).ToList();
    }

    public CurvaPega? Pega { get; private set; }
    public string? Palavra { get; private set; }
    public bool Terminou { get; private set; }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        JigPromptPointOptions o = new($"\nClique na curva ou [Todas{(_desfaz ? "/Desfazer" : "")}] <terminar>: ")
        {
            UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted, AppendKeywordsToMessage = false
        };
        o.Keywords.Add("Todas");
        if (_desfaz)
            o.Keywords.Add("Desfazer");

        PromptPointResult r = prompts.AcquirePoint(o);
        switch (r.Status)
        {
            case PromptStatus.Keyword:
                Palavra = r.StringResult;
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
        Pega = ViarioSuper.Pegar(_rede.Axes, p, Math.Clamp(12.0 * pixel, 0.3, 5.0), Math.Clamp(16.0 * pixel, 1.0, 10.0), _normal);
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        try
        {
            Tela tela = Tela.Atual();
            if (Pega is CurvaPega c)
                tela.Linha(draw, c.Eixo.Path.Sub(c.Super?.Inicio ?? c.Curva.S0, c.Super?.Fim ?? c.Curva.S1), 3, Tela.Aceso);
            foreach (CurvaPega s in _superelevadas)
                tela.Marca(draw, s.Eixo.Path.PointAt(s.Curva.Meio), 9, Tela.Laranja, Tela.Claro);
            if (Pega is CurvaPega dela)
                tela.Rotulo(draw, _cursor ?? dela.Eixo.Path.PointAt(dela.Curva.Meio), ViarioSuper.Rotulo(dela));
        }
        catch
        {
            // Marca na tela nunca derruba o comando.
        }

        return true;
    }
}
