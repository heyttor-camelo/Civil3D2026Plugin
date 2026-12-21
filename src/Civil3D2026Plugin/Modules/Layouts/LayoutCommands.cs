using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>Comandos do modulo Layouts.</summary>
public sealed class LayoutCommands
{
    /// <summary>Explorador de layouts (janela flutuante).</summary>
    [CommandMethod(C3DCommands.Layouts.Painel, CommandFlags.Modal)]
    public void Painel() => LayoutPanel.ShowPanel();

    /// <summary>Abre o explorador na categoria Viewports.</summary>
    [CommandMethod(C3DCommands.Layouts.Viewports, CommandFlags.Modal)]
    public void Viewports() => LayoutPanel.ShowPanel("VIEWPORTS");

    /// <summary>Abre o explorador na categoria Layer state (ex-LSLAYOUTS).</summary>
    [CommandMethod(C3DCommands.Layouts.LayerState, CommandFlags.Modal)]
    public void LayerState() => LayoutPanel.ShowPanel("LAYERSTATE");

    /// <summary>Abre o explorador na categoria Carimbo.</summary>
    [CommandMethod(C3DCommands.Layouts.Carimbo, CommandFlags.Modal)]
    public void Carimbo() => LayoutPanel.ShowPanel("CARIMBO");

    /// <summary>Abre o explorador na categoria Page setup.</summary>
    [CommandMethod(C3DCommands.Layouts.PageSetup, CommandFlags.Modal)]
    public void PageSetup() => LayoutPanel.ShowPanel("PAGESETUP");

    /// <summary>
    /// Mapa-chave: [Base/Area/Gerar/Atualizar/Remover/Painel]. Base e Area pedem selecao
    /// no desenho (por isso sao comandos); o resto tambem esta no painel.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.MapaChave, CommandFlags.Modal)]
    public void MapaChave()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;

        var pko = new PromptKeywordOptions("\nMapa-chave [Janela/Base/Corredor/MAscara/Espessura/Area/Inserir/preVia/Mover/Gerar/Atualizar/Remover/Painel] <Janela>: ",
            "Janela Base Corredor MAscara Espessura Area Inserir preVia Mover Gerar Atualizar Remover Painel") { AllowNone = true };
        PromptResult pr = ed.GetKeywords(pko);
        if (pr.Status == PromptStatus.Cancel || pr.Status == PromptStatus.Error)
            return;
        string op = pr.Status == PromptStatus.OK ? pr.StringResult : "Janela";

        OpResult? r = null;
        switch (op)
        {
            case "Base":
                if (!EscolherBase(doc))
                    return;
                r = LayoutKeyMap.Ler(doc.Database).TemCaixa ? LayoutKeyMap.Gerar(doc, true) : null;
                if (r is null)
                    ed.WriteMessage("\nBase guardada. Agora escolha a area do mapa no layout (C3DMAPACHAVE > Area).");
                break;
            case "Janela":
                // Tudo na janela: previa, rotacao, encaixe, titulo, norte. O que pede clique no desenho
                // (base, corredor, mascara, espessura, lugar) a janela devolve, o comando pergunta e reabre.
                if (LayoutKeyMap.Ler(doc.Database).Base.Count(i => !i.IsNull && !i.IsErased) == 0 && !EscolherBase(doc))
                    return;
                // A janela nao trava o AutoCAD: o que ela pede no desenho chega aqui (Sair na janela roda
                // "C3DMAPACHAVE Janela"); faz a pergunta e reabre a janela.
                switch (KeyMapJanela.TirarAcao())
                {
                    case "Base":
                        if (EscolherBase(doc))
                            KeyMapJanela.Reenquadrar();
                        break;
                    case "Corredor":
                        EscolherCodesCorredor(doc, LayoutKeyMap.Ler(doc.Database), avisarSemCorredor: true);
                        break;
                    case "Mascara":
                        if (EscolherMascara(doc))
                            KeyMapJanela.Reenquadrar(); // contorno novo: volta ao encaixe automatico nele
                        break;
                    case "Espessura":
                        EscolherEspessura(doc);
                        break;
                    case "Area":
                        EscolherArea(doc);
                        break;
                    case "Vista":
                        EscolherVista(doc);
                        break;
                    case "Copiar":
                        KeyMapJanela.CopiarDeMapa(doc);
                        break;
                }
                KeyMapJanela.Abrir(doc);
                return;
            case "Corredor":
                // Refaz a escolha de feature lines/hachuras dos corredores que ja estao na base.
                if (!EscolherCodesCorredor(doc, LayoutKeyMap.Ler(doc.Database), avisarSemCorredor: true))
                    return;
                r = LayoutKeyMap.Ler(doc.Database).TemCaixa ? LayoutKeyMap.Gerar(doc, true) : null;
                break;
            case "MAscara":
                if (!EscolherMascara(doc))
                    return;
                r = LayoutKeyMap.Ler(doc.Database).TemCaixa ? LayoutKeyMap.Gerar(doc, false) : null;
                break;
            case "Espessura":
                if (!EscolherEspessura(doc))
                    return;
                r = LayoutKeyMap.Ler(doc.Database).TemCaixa ? LayoutKeyMap.Gerar(doc, true) : null;
                break;
            case "Area":
                if (!EscolherArea(doc))
                    return;
                r = LayoutKeyMap.Ler(doc.Database).Base.Count > 0 ? LayoutKeyMap.Gerar(doc, false) : null;
                if (r is null)
                    ed.WriteMessage("\nArea guardada. Agora escolha a base no Model (C3DMAPACHAVE > Base).");
                break;
            case "Inserir":
                // So no layout atual, na caixa clicada (vale ate em prancha sem viewport, como a capa).
                if (LayoutKeyMap.Ler(doc.Database).Base.Count == 0 && !EscolherBase(doc))
                    return;
                if (EscolherCaixa(doc, "do mapa-chave nesta prancha") is not (Point2d ia, Point2d ib))
                    return;
                r = LayoutKeyMap.InserirEm(doc, LayoutManager.Current.CurrentLayout, ia, ib);
                break;
            case "preVia":
                // Previa em qualquer lugar do layout atual: nao grava a area nem mexe nas outras pranchas.
                if (LayoutKeyMap.Ler(doc.Database).Base.Count == 0 && !EscolherBase(doc))
                    return;
                if (EscolherCaixa(doc, "da previa do mapa-chave") is not (Point2d pa, Point2d pb))
                    return;
                r = LayoutKeyMap.Previa(doc, LayoutManager.Current.CurrentLayout, pa, pb);
                break;
            case "Mover":
                // Nova caixa so para o layout atual (os outros continuam na caixa geral).
                if (EscolherCaixa(doc, "do mapa-chave nesta prancha") is not (Point2d ma, Point2d mb))
                    return;
                r = LayoutKeyMap.InserirEm(doc, LayoutManager.Current.CurrentLayout, ma, mb);
                break;
            case "Gerar":
                r = LayoutKeyMap.Gerar(doc, true);
                break;
            case "Atualizar":
                r = LayoutKeyMap.Gerar(doc, false);
                break;
            case "Remover":
            {
                var conf = new PromptKeywordOptions("\nApagar o mapa-chave de TODAS as pranchas? A base e as escolhas ficam guardadas; U desfaz [Sim/Nao] <Nao>: ", "Sim Nao") { AllowNone = true };
                PromptResult rc = ed.GetKeywords(conf);
                if (rc.Status != PromptStatus.OK || rc.StringResult != "Sim")
                    return;
                r = LayoutKeyMap.Remover(doc);
            }
                break;
            default:
                LayoutPanel.ShowPanel("MAPACHAVE");
                return;
        }

        if (r is not null)
        {
            ed.WriteMessage("\n[Mapa-chave] " + r.Mensagem);
            PluginLog.Info("Layouts", "Mapa-chave: " + r.Mensagem);
        }
        LayoutKeyMap.AvisarMudanca();
    }

    private static bool EscolherBase(Document doc)
    {
        Editor ed = doc.Editor;
        string atual = LayoutManager.Current.CurrentLayout;
        bool trocou = Convert.ToInt16(AcApp.GetSystemVariable("TILEMODE")) == 0;
        if (trocou)
            AcApp.SetSystemVariable("TILEMODE", 1);

        PromptSelectionResult psr;
        try
        {
            psr = ed.GetSelection(new PromptSelectionOptions
            {
                MessageForAdding = "\nSelecione no Model os objetos do mapa-chave (eixos, quadras, limites...): "
            });
        }
        finally
        {
            if (trocou)
                LayoutManager.Current.CurrentLayout = atual;
        }
        if (psr.Status != PromptStatus.OK)
            return false;

        KeyMapConfig cfg = LayoutKeyMap.Ler(doc.Database);
        cfg.Base.Clear();
        cfg.Base.AddRange(psr.Value.GetObjectIds());
        LayoutKeyMap.Gravar(doc, cfg);
        ed.WriteMessage($"\n{cfg.Base.Count} objeto(s) na base do mapa-chave.");
        EscolherCodesCorredor(doc, cfg, avisarSemCorredor: false);
        return true;
    }

    /// <summary>
    /// Se a base tem corredor, abre a janela de feature lines e hachuras (links/shapes) e grava a escolha.
    /// Cancelar mantem a escolha anterior (sem escolha nenhuma, o corredor e explodido como antes).
    /// </summary>
    internal static bool EscolherCodesCorredor(Document doc, KeyMapConfig cfg, bool avisarSemCorredor)
    {
        List<ObjectId> cor = KeyMapCorredor.CorredoresDa(doc.Database, cfg.Base);
        if (cor.Count == 0)
        {
            if (avisarSemCorredor)
                doc.Editor.WriteMessage("\nA base do mapa-chave nao tem corredor. Escolha a base com o corredor (C3DMAPACHAVE > Base).");
            return false;
        }
        if (!KeyMapCorredor.Escolher(doc.Database, cor, cfg))
            return false;
        LayoutKeyMap.Gravar(doc, cfg);
        doc.Editor.WriteMessage($"\nCorredor no mapa-chave: {cfg.CorPontos.Count} feature line(s), {cfg.CorLinks.Count} hachura(s) de link, {cfg.CorShapes.Count} de shape.");
        return true;
    }

    /// <summary>
    /// Mascara do mapa-chave: contorno no Model que recorta a base (so o que esta dentro aparece e o
    /// mapa enquadra o contorno). [Selecionar/Desenhar/Limpar]: polilinha fechada, pontos clicados ou tirar.
    /// </summary>
    private static bool EscolherMascara(Document doc)
    {
        Editor ed = doc.Editor;
        KeyMapConfig cfg = LayoutKeyMap.Ler(doc.Database);
        var pko = new PromptKeywordOptions($"\nMascara do mapa-chave{(cfg.TemMascara ? " (ja existe)" : "")} [Selecionar/Desenhar/Limpar] <Selecionar>: ",
            "Selecionar Desenhar Limpar") { AllowNone = true };
        PromptResult pr = ed.GetKeywords(pko);
        if (pr.Status == PromptStatus.Cancel || pr.Status == PromptStatus.Error)
            return false;
        string op = pr.Status == PromptStatus.OK ? pr.StringResult : "Selecionar";
        if (op == "Limpar")
        {
            cfg.Mascara.Clear();
            LayoutKeyMap.Gravar(doc, cfg);
            ed.WriteMessage("\nMascara retirada: o mapa volta a mostrar a base inteira.");
            return true;
        }

        string atual = LayoutManager.Current.CurrentLayout;
        bool trocou = Convert.ToInt16(AcApp.GetSystemVariable("TILEMODE")) == 0;
        if (trocou)
            AcApp.SetSystemVariable("TILEMODE", 1);
        var pts = new List<Point2d>();
        try
        {
            if (op == "Desenhar")
            {
                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                PromptPointResult p1 = ed.GetPoint("\nPrimeiro ponto da mascara (no Model): ");
                if (p1.Status != PromptStatus.OK)
                    return false;
                Point3d ultimo = p1.Value;
                pts.Add(Plano(p1.Value.TransformBy(ucs)));
                while (true)
                {
                    var opt = new PromptPointOptions(pts.Count >= 3 ? "\nProximo ponto (Enter fecha): " : "\nProximo ponto: ")
                    {
                        UseBasePoint = true,
                        BasePoint = ultimo,
                        AllowNone = pts.Count >= 3
                    };
                    PromptPointResult pn = ed.GetPoint(opt);
                    if (pn.Status == PromptStatus.None)
                        break;
                    if (pn.Status != PromptStatus.OK)
                        return false;
                    ultimo = pn.Value;
                    pts.Add(Plano(pn.Value.TransformBy(ucs)));
                }
            }
            else
            {
                var peo = new PromptEntityOptions("\nSelecione a polilinha fechada da mascara (no Model): ");
                peo.SetRejectMessage("\nPrecisa ser uma polilinha.");
                peo.AddAllowedClass(typeof(Polyline), true);
                peo.AddAllowedClass(typeof(Polyline2d), true);
                peo.AddAllowedClass(typeof(Polyline3d), true);
                PromptEntityResult per = ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK)
                    return false;
                using Transaction tr = doc.Database.TransactionManager.StartTransaction();
                var cur = (Curve)tr.GetObject(per.ObjectId, OpenMode.ForRead);
                // Arcos viram segmentos curtos (o recorte so aceita retas).
                double ini = cur.StartParam, fim = cur.EndParam;
                int passos = Math.Max(1, (int)Math.Round(fim - ini));
                for (int i = 0; i < passos; i++)
                {
                    double a = ini + i, b = Math.Min(fim, a + 1);
                    bool arco = cur is Polyline pl && i < pl.NumberOfVertices && Math.Abs(pl.GetBulgeAt(i)) > 1e-9;
                    int sub = arco ? 16 : 1;
                    for (int k = 0; k < sub; k++)
                        pts.Add(Plano(cur.GetPointAtParameter(a + (b - a) * k / sub)));
                }
                tr.Commit();
            }
        }
        finally
        {
            if (trocou)
                LayoutManager.Current.CurrentLayout = atual;
        }

        if (pts.Count < 3)
        {
            ed.WriteMessage("\nA mascara precisa de pelo menos 3 pontos.");
            return false;
        }
        cfg.Mascara.Clear();
        cfg.Mascara.AddRange(pts);
        LayoutKeyMap.Gravar(doc, cfg);
        ed.WriteMessage($"\nMascara guardada ({pts.Count} vertices): o mapa mostra so a base dentro dela.");
        return true;

        static Point2d Plano(Point3d p) => new(p.X, p.Y);
    }

    /// <summary>Espessura das linhas da base e do contorno das folhas, em mm (Layer = como antes).</summary>
    private static bool EscolherEspessura(Document doc)
    {
        Editor ed = doc.Editor;
        KeyMapConfig cfg = LayoutKeyMap.Ler(doc.Database);
        if (PedirEspessura(ed, "das linhas da base (objetos do Model)", cfg.EspBase) is not int b)
            return false;
        if (PedirEspessura(ed, "do contorno das folhas", cfg.EspFolhas) is not int f)
            return false;
        cfg.EspBase = b;
        cfg.EspFolhas = f;
        LayoutKeyMap.Gravar(doc, cfg);
        ed.WriteMessage($"\nEspessura: base {Texto(b)}, folhas {Texto(f)}. Para ver na tela, ligue LWDISPLAY.");
        return true;

        static string Texto(int v) => v < 0 ? "pela layer" : (v / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " mm";
    }

    private static readonly int[] Espessuras = { 0, 5, 9, 13, 15, 18, 20, 25, 30, 35, 40, 50, 53, 60, 70, 80, 90, 100, 106, 120, 140, 158, 200, 211 };

    /// <summary>Le uma espessura em mm e devolve a valida mais proxima em centesimos (-1 = pela layer); null = cancelou.</summary>
    private static int? PedirEspessura(Editor ed, string oQue, int atual)
    {
        string padrao = atual < 0 ? "Layer" : (atual / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        while (true)
        {
            var po = new PromptStringOptions($"\nEspessura {oQue} em mm (ex. 0.18) ou Layer <{padrao}>: ") { AllowSpaces = false };
            PromptResult r = ed.GetString(po);
            if (r.Status != PromptStatus.OK)
                return null;
            string s = r.StringResult.Trim();
            if (s.Length == 0)
                return atual;
            if (s.StartsWith("L", StringComparison.OrdinalIgnoreCase))
                return -1;
            if (double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double mm) && mm >= 0 && mm <= 2.11)
            {
                int c = (int)Math.Round(mm * 100);
                return Espessuras.OrderBy(v => Math.Abs(v - c)).First();
            }
            ed.WriteMessage("\nValor invalido: digite a espessura em mm (0 a 2.11) ou L para usar a da layer.");
        }
    }

    private static bool EscolherArea(Document doc)
    {
        if (EscolherCaixa(doc, "do mapa-chave") is not (Point2d a, Point2d b))
            return false;
        KeyMapConfig cfg = LayoutKeyMap.Ler(doc.Database);
        cfg.CaixaMin = a;
        cfg.CaixaMax = b;
        int proprios = cfg.Caixas.Count;
        cfg.Caixas.Clear(); // lugar para TODAS: as pranchas com lugar proprio voltam ao geral
        LayoutKeyMap.Gravar(doc, cfg);
        doc.Editor.WriteMessage("\nLugar do mapa-chave guardado para todas as pranchas" + (proprios > 0 ? $" ({proprios} com lugar proprio voltaram ao geral)." : "."));
        return true;
    }

    /// <summary>Dois cantos no papel do layout atual (vai para um layout se estiver no Model). Retorna (min, max).</summary>
    /// <summary>
    /// Vista que a base do mapa-chave copia: clique na borda de uma viewport (layers congeladas nela e
    /// cores trocadas nela valem) ou Model (so o estado global das layers).
    /// </summary>
    private static bool EscolherVista(Document doc)
    {
        Editor ed = doc.Editor;
        if (Convert.ToInt16(AcApp.GetSystemVariable("TILEMODE")) == 1)
        {
            string? primeiro = LayoutOps.OrdemAtual(doc.Database).FirstOrDefault();
            if (primeiro is not null)
                LayoutManager.Current.CurrentLayout = primeiro;
        }
        if (Convert.ToInt16(AcApp.GetSystemVariable("TILEMODE")) == 0 && Convert.ToInt16(AcApp.GetSystemVariable("CVPORT")) != 1)
            ed.SwitchToPaperSpace();
        var peo = new PromptEntityOptions("\nClique na borda da viewport cuja aparencia o mapa-chave copia [Model] <Model>: ") { AllowNone = true };
        peo.SetRejectMessage("\nTem que ser uma viewport.");
        peo.AddAllowedClass(typeof(Viewport), true);
        peo.Keywords.Add("Model");
        PromptEntityResult per = ed.GetEntity(peo);
        if (per.Status == PromptStatus.Cancel || per.Status == PromptStatus.Error)
            return false;
        KeyMapConfig cfg = LayoutKeyMap.Ler(doc.Database);
        if (per.Status == PromptStatus.OK)
        {
            cfg.VistaVp = per.ObjectId.Handle.ToString();
            ed.WriteMessage("\nO mapa-chave copia a aparencia desta viewport (layers congeladas nela e cores trocadas nela).");
        }
        else
        {
            cfg.VistaVp = "";
            ed.WriteMessage("\nO mapa-chave copia a aparencia do Model (layers desligadas/congeladas ficam de fora).");
        }
        LayoutKeyMap.Gravar(doc, cfg);
        return true;
    }

    private static (Point2d Min, Point2d Max)? EscolherCaixa(Document doc, string oQue)
    {
        Editor ed = doc.Editor;
        if (Convert.ToInt16(AcApp.GetSystemVariable("TILEMODE")) == 1)
        {
            string? primeiro = LayoutOps.OrdemAtual(doc.Database).FirstOrDefault();
            if (primeiro is null)
            {
                ed.WriteMessage("\nO desenho nao tem layouts.");
                return null;
            }
            LayoutManager.Current.CurrentLayout = primeiro;
        }
        if (Convert.ToInt16(AcApp.GetSystemVariable("CVPORT")) != 1)
            ed.SwitchToPaperSpace();

        PromptPointResult p1 = ed.GetPoint($"\nPrimeiro canto da area {oQue} (no papel): ");
        if (p1.Status != PromptStatus.OK)
            return null;
        PromptPointResult p2 = ed.GetCorner("\nCanto oposto: ", p1.Value);
        if (p2.Status != PromptStatus.OK)
            return null;

        Matrix3d ucs = ed.CurrentUserCoordinateSystem;
        Point3d a = p1.Value.TransformBy(ucs), b = p2.Value.TransformBy(ucs);
        return (new Point2d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point2d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
    }

    /// <summary>
    /// Pranchas do eixo: [Painel/Atualizar/PontoPerfis]. O assistente fica no explorador; aqui
    /// ficam o que pede contexto de comando (clicar o ponto dos perfis) e a atualizacao.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.Pranchas, CommandFlags.Modal)]
    public void Pranchas()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        var pko = new PromptKeywordOptions("\nPranchas do eixo [Painel/Atualizar/PontoPerfis] <Painel>: ", "Painel Atualizar PontoPerfis") { AllowNone = true };
        PromptResult pr = ed.GetKeywords(pko);
        if (pr.Status == PromptStatus.Cancel || pr.Status == PromptStatus.Error)
            return;
        string op = pr.Status == PromptStatus.OK ? pr.StringResult : "Painel";

        switch (op)
        {
            case "Atualizar":
                try
                {
                    string msg = LayoutSheetSeries.AtualizarTodas(doc).Mensagem;
                    ed.WriteMessage("\n" + msg);
                    PluginLog.Info("Layouts", "Pranchas: " + msg);
                }
                catch (System.Exception ex)
                {
                    ed.WriteMessage("\n[Pranchas] " + ex.Message);
                    PluginLog.Erro("Layouts", "Pranchas: atualizar (comando)", ex);
                }
                break;
            case "PontoPerfis":
            {
                var ppo = new PromptPointOptions("\nPonto do primeiro perfil no Model (origem do grafico; os demais vao para baixo): ");
                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK)
                    return;
                Point3d p = ppr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
                LayoutSettings.Set("pp_base", p.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + ";" +
                                              p.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                ed.WriteMessage($"\nOs perfis das proximas pranchas comecam em {p.X:0.##}, {p.Y:0.##}.");
                LayoutPanel.ShowPanel("PRANCHAS");
                break;
            }
            default:
                LayoutPanel.ShowPanel("PRANCHAS");
                break;
        }
    }

    /// <summary>Insere o bloco de prancha configurado no painel (ou A1) no ponto clicado.</summary>
    [CommandMethod(C3DCommands.Layouts.Prancha, CommandFlags.Modal)]
    public void Prancha()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        SheetBlockOptions o = LayoutPanel.PranchaAtual ?? new SheetBlockOptions();
        var ppo = new PromptPointOptions($"\nPonto de insercao da prancha {o.NomeBloco()} [Origem] <0,0>: ", "Origem") { AllowNone = true };
        PromptPointResult ppr = doc.Editor.GetPoint(ppo);
        Point3d p = Point3d.Origin;
        if (ppr.Status == PromptStatus.OK)
            p = ppr.Value.TransformBy(doc.Editor.CurrentUserCoordinateSystem);
        else if (ppr.Status != PromptStatus.None && ppr.Status != PromptStatus.Keyword)
            return;
        OpResult r = LayoutSheetBlock.Inserir(doc, o, p);
        doc.Editor.WriteMessage("\n" + r.Mensagem);
        PluginLog.Info("Layouts", "Inserir prancha: " + r.Mensagem);
    }

    /// <summary>
    /// Seta do norte: clica o ponto no layout; gira pela viewport embaixo (ou a mais perto).
    /// [Tamanho] muda a altura em mm; [Bloco] escolhe um bloco no desenho; [Padrao] volta a rosa dos ventos; [Girar] acerta todos os nortes pelas viewports.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.Norte, CommandFlags.Modal)]
    public void Norte()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        bool model = Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) == 1;
        if (!model && Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
            ed.SwitchToPaperSpace();
        while (true)
        {
            double tam = LayoutSettings.GetDouble("norte_mm", 20);
            string atual = LayoutNorte.BlocoEscolhido;
            string qual = atual.Length > 0 ? $"bloco {atual}" : "padrao";
            var ppo = new PromptPointOptions($"\nPonto da seta do norte ({LayoutNorte.Mm(tam)} mm, {qual}) [Tamanho/Bloco/Padrao/Girar]: ", "Tamanho Bloco Padrao Girar");
            PromptPointResult ppr = ed.GetPoint(ppo);
            if (ppr.Status == PromptStatus.Keyword && ppr.StringResult == "Tamanho")
            {
                var pdo = new PromptDoubleOptions("\nAltura da seta do norte no papel (mm)") { DefaultValue = tam, UseDefaultValue = true, AllowNegative = false, AllowZero = false };
                PromptDoubleResult pdr = ed.GetDouble(pdo);
                if (pdr.Status == PromptStatus.OK)
                    LayoutSettings.Set("norte_mm", pdr.Value);
                continue;
            }
            if (ppr.Status == PromptStatus.Keyword && ppr.StringResult == "Bloco")
            {
                SelecionarBlocoNorte(doc, ed);
                return;
            }
            if (ppr.Status == PromptStatus.Keyword && ppr.StringResult == "Padrao")
            {
                LayoutNorte.BlocoEscolhido = "";
                ed.WriteMessage("\nSeta do norte: rosa dos ventos padrao.");
                PluginLog.Info("Layouts", "Norte: voltou para a rosa dos ventos padrao.");
                continue;
            }
            if (ppr.Status == PromptStatus.Keyword && ppr.StringResult == "Girar")
            {
                OpResult g = LayoutNorte.Girar(doc);
                ed.WriteMessage("\n" + g.Mensagem);
                PluginLog.Info("Layouts", "Norte: " + g.Mensagem);
                return;
            }
            if (ppr.Status != PromptStatus.OK)
                return;
            Point3d p = ppr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            OpResult r = LayoutNorte.Inserir(doc, doc.Database.CurrentSpaceId, p, tam, ObjectId.Null);
            ed.WriteMessage("\n" + r.Mensagem);
            PluginLog.Info("Layouts", "Norte: " + r.Mensagem);
            return;
        }
    }

    private static void SelecionarBlocoNorte(Document doc, Editor ed)
    {
        while (true)
        {
            var peo = new PromptEntityOptions("\nClique no bloco que sera a seta do norte [Padrao]: ", "Padrao");
            peo.SetRejectMessage("\nO objeto clicado nao e um bloco. Clique em um bloco.");
            peo.AddAllowedClass(typeof(BlockReference), true);
            PromptEntityResult per = ed.GetEntity(peo);
            if (per.Status == PromptStatus.Keyword && per.StringResult == "Padrao")
            {
                LayoutNorte.BlocoEscolhido = "";
                ed.WriteMessage("\nSeta do norte: rosa dos ventos padrao.");
                PluginLog.Info("Layouts", "Norte: voltou para a rosa dos ventos padrao.");
                return;
            }
            if (per.Status != PromptStatus.OK)
                return;
            using Transaction tr = doc.Database.TransactionManager.StartTransaction();
            var br = (BlockReference)tr.GetObject(per.ObjectId, OpenMode.ForRead);
            string? nome = LayoutNorte.NomeParaCadastro(tr, br, out string? motivo);
            tr.Commit();
            if (nome is null)
            {
                ed.WriteMessage($"\nNao serve como seta do norte ({motivo}). Clique em outro bloco.");
                continue;
            }
            LayoutNorte.BlocoEscolhido = nome;
            string msg = nome.Length == 0
                ? "Seta do norte: rosa dos ventos padrao."
                : $"Seta do norte cadastrada: bloco \"{nome}\".";
            ed.WriteMessage("\n" + msg);
            PluginLog.Info("Layouts", "Norte: " + msg);
            return;
        }
    }

    /// <summary>
    /// Malha de coordenadas, norte e escala grafica de uma vez, direto no layout, pelo padrao salvo.
    /// [Inserir] nas viewports clicadas (ou Todas / Layout atual), [Padrao] le o padrao de uma
    /// viewport onde os tres foram lancados e ajustados a mao, [Configurar] muda malha e tamanhos,
    /// [Remover] apaga o conjunto das viewports.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.Conjunto, CommandFlags.Modal)]
    public void Conjunto()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        PadraoConjunto p = PadraoConjunto.Ler();
        ed.WriteMessage("\nPadrao atual: " + p.Resumo() + ".");

        var pk = new PromptKeywordOptions("\nMalha, norte e escala [Inserir/Padrao/Configurar/Remover] <Inserir>: ", "Inserir Padrao Configurar Remover") { AllowNone = true };
        PromptResult rk = ed.GetKeywords(pk);
        if (rk.Status != PromptStatus.OK && rk.Status != PromptStatus.None)
            return;
        string acao = rk.Status == PromptStatus.None ? "Inserir" : rk.StringResult;

        if (acao == "Configurar")
        {
            if (LayoutConjuntoJanela.Editar(p, doc.Database, null))
                ed.WriteMessage("\nPadrao salvo: " + p.Resumo() + ".");
            return;
        }

        bool emLayout = Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) == 0;
        if (acao == "Padrao")
        {
            if (!emLayout)
            {
                ed.WriteMessage("\nAbra o layout com a viewport ajustada.");
                return;
            }
            if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
                ed.SwitchToPaperSpace();
            var peo = new PromptEntityOptions("\nClique a viewport onde malha, norte e escala foram ajustados: ");
            peo.SetRejectMessage("\nO objeto selecionado nao e uma viewport.");
            peo.AddAllowedClass(typeof(Viewport), true);
            PromptEntityResult per = ed.GetEntity(peo);
            if (per.Status != PromptStatus.OK)
                return;
            OpResult r = LayoutConjunto.LerPadrao(doc, per.ObjectId, out PadraoConjunto novo);
            ed.WriteMessage("\n" + r.Mensagem);
            if (r.Falhas == 0)
                ed.WriteMessage("\nNovo padrao: " + novo.Resumo() + ".");
            PluginLog.Info("Layouts", "Malha/norte/escala: " + r.Mensagem);
            return;
        }

        // Viewports: clicadas no layout, todas do layout atual ou todas dos layouts.
        System.Collections.Generic.List<ObjectId> vps;
        var pko = new PromptKeywordOptions("\nViewports [Selecionar/Layout/Todas] <Selecionar>: ", "Selecionar Layout Todas") { AllowNone = true };
        PromptResult rv = ed.GetKeywords(pko);
        if (rv.Status != PromptStatus.OK && rv.Status != PromptStatus.None)
            return;
        string quais = rv.Status == PromptStatus.None ? "Selecionar" : rv.StringResult;
        if (quais == "Todas")
        {
            vps = LayoutConjunto.ViewportsDosLayouts(doc.Database, null);
        }
        else if (!emLayout)
        {
            ed.WriteMessage("\nAbra um layout (ou use Todas).");
            return;
        }
        else if (quais == "Layout")
        {
            vps = LayoutConjunto.ViewportsDosLayouts(doc.Database, LayoutManager.Current.CurrentLayout);
        }
        else
        {
            if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
                ed.SwitchToPaperSpace();
            var pso = new PromptSelectionOptions { MessageForAdding = "\nSelecione as viewports: " };
            PromptSelectionResult psr = ed.GetSelection(pso, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "VIEWPORT") }));
            if (psr.Status != PromptStatus.OK)
                return;
            vps = psr.Value.GetObjectIds().ToList();
        }

        OpResult res = acao == "Remover" ? LayoutConjunto.Remover(doc, vps) : LayoutConjunto.Inserir(doc, vps, p);
        ed.WriteMessage("\n" + res.Mensagem);
        PluginLog.Info("Layouts", "Malha/norte/escala: " + res.Mensagem);
    }

    /// <summary>
    /// Escala grafica (ex-ESCALAGRAF_V2.LSP, mesmo nome e mesmo fluxo): viewport, ate quantos
    /// metros, altura do texto e o canto inferior esquerdo da barra.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.EscalaGrafica, CommandFlags.Modal)]
    public void EscalaGrafica()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        if (Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) == 1)
        {
            ed.WriteMessage("\nExecute o comando em um Layout (Paper Space).");
            return;
        }
        if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
            ed.SwitchToPaperSpace();

        var peo = new PromptEntityOptions("\nSelecione a viewport: ");
        peo.SetRejectMessage("\nO objeto selecionado nao e uma viewport.");
        peo.AddAllowedClass(typeof(Viewport), true);
        PromptEntityResult per = ed.GetEntity(peo);
        if (per.Status != PromptStatus.OK)
            return;

        var pmax = new PromptDoubleOptions("\nAte quantos metros deve ir a escala grafica")
        {
            DefaultValue = LayoutEscalaGrafica.UltimoMaximo, UseDefaultValue = true, AllowNegative = false, AllowZero = false
        };
        PromptDoubleResult rmax = ed.GetDouble(pmax);
        if (rmax.Status != PromptStatus.OK)
            return;
        var ptx = new PromptDoubleOptions("\nAltura do texto em mm")
        {
            DefaultValue = LayoutEscalaGrafica.UltimaAltura, UseDefaultValue = true, AllowNegative = false, AllowZero = false
        };
        PromptDoubleResult rtx = ed.GetDouble(ptx);
        if (rtx.Status != PromptStatus.OK)
            return;
        LayoutEscalaGrafica.UltimoMaximo = rmax.Value;
        LayoutEscalaGrafica.UltimaAltura = rtx.Value;

        PromptPointResult ppr = ed.GetPoint("\nClique no ponto inferior esquerdo da barra: ");
        if (ppr.Status != PromptStatus.OK)
            return;
        Point3d p = ppr.Value.TransformBy(ed.CurrentUserCoordinateSystem);
        OpResult r = LayoutEscalaGrafica.Inserir(doc, per.ObjectId, rmax.Value, rtx.Value, p);
        ed.WriteMessage("\n" + r.Mensagem);
        PluginLog.Info("Layouts", "Escala grafica: " + r.Mensagem);
    }

    /// <summary>
    /// Replicar nas pranchas: seleciona objetos do layout atual (viewports nao entram; palavra-chave
    /// Remover na selecao), escolhe a posicao (Mesma ou Deslocar: ponto base e destino) e marca as
    /// pranchas numa janela. Remover apaga nas pranchas marcadas so as copias feitas pelo plugin.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.Replicar, CommandFlags.Modal)]
    public void Replicar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        if (Convert.ToInt32(AcApp.GetSystemVariable("TILEMODE")) == 1)
        {
            ed.WriteMessage("\nAbra o layout de origem (Paper Space) e selecione os objetos nele.");
            return;
        }
        if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1)
            ed.SwitchToPaperSpace();

        // Seleciona primeiro (e o que o usuario espera ao chamar o comando); "Remover" e uma
        // palavra-chave dentro da propria selecao. Sem UsePickSet: a selecao e sempre pedida.
        bool remover = false;
        var pso = new PromptSelectionOptions
        {
            MessageForAdding = "\nSelecione os objetos do layout atual para replicar nas outras pranchas ou [Remover copias]: ",
            AllowDuplicates = false,
            RejectObjectsFromNonCurrentSpace = true
        };
        pso.Keywords.Add("Remover");
        pso.KeywordInput += (_, e) =>
        {
            if (e.Input == "Remover")
            {
                remover = true;
                ed.WriteMessage("\nModo Remover: selecione os objetos cujas copias devem sair das outras pranchas.");
            }
        };
        PluginLog.Diag("Layouts", $"Replicar: selecao em {LayoutManager.Current.CurrentLayout} (TILEMODE={AcApp.GetSystemVariable("TILEMODE")}, CVPORT={AcApp.GetSystemVariable("CVPORT")})");
        PromptSelectionResult psr = ed.GetSelection(pso);
        int selecionados = psr.Value?.Count ?? 0;
        PluginLog.Diag("Layouts", $"Replicar: selecao {psr.Status}, {selecionados} objetos, remover={remover}");
        if (psr.Status != PromptStatus.OK || selecionados == 0)
        {
            if (psr.Status == PromptStatus.Error)
                ed.WriteMessage("\nNada selecionado. Selecione os objetos no papel do layout (viewports nao entram).");
            return;
        }
        // Viewports nao sao replicadas (copiariam a vista); o resto do papel vai inteiro.
        System.Collections.Generic.List<ObjectId> objetos;
        int viewports;
        using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            ObjectId[] todos = psr.Value!.GetObjectIds();
            objetos = todos.Where(id => tr.GetObject(id, OpenMode.ForRead) is not Viewport).ToList();
            viewports = todos.Length - objetos.Count;
            tr.Commit();
        }
        if (viewports > 0)
            ed.WriteMessage($"\n{viewports} viewport(s) deixada(s) de fora da selecao.");
        if (objetos.Count == 0)
        {
            ed.WriteMessage("\nSo viewports foram selecionadas; nao ha o que replicar.");
            return;
        }

        Vector3d desloc = new Vector3d(0, 0, 0);
        string posicao = "a mesma do layout atual";
        if (!remover)
        {
            var pp = new PromptKeywordOptions("\nPosicao nas pranchas [Mesma/Deslocar] <Mesma>: ", "Mesma Deslocar") { AllowNone = true };
            PromptResult rp = ed.GetKeywords(pp);
            if (rp.Status != PromptStatus.OK && rp.Status != PromptStatus.None)
                return;
            if (rp.Status == PromptStatus.OK && rp.StringResult == "Deslocar")
            {
                PromptPointResult pb = ed.GetPoint("\nPonto base nos objetos selecionados: ");
                if (pb.Status != PromptStatus.OK)
                    return;
                var pdo = new PromptPointOptions("\nPonto de destino no papel (onde o ponto base fica nas outras pranchas): ")
                {
                    BasePoint = pb.Value, UseBasePoint = true, UseDashedLine = true
                };
                PromptPointResult pd = ed.GetPoint(pdo);
                if (pd.Status != PromptStatus.OK)
                    return;
                Matrix3d ucs = ed.CurrentUserCoordinateSystem;
                desloc = pd.Value.TransformBy(ucs) - pb.Value.TransformBy(ucs);
                posicao = $"deslocada {desloc.X:0.##}, {desloc.Y:0.##} mm";
            }
        }

        string atual = LayoutManager.Current.CurrentLayout;
        string chave = LayoutReplicar.Chave(doc.Database, objetos);
        var alvos = LayoutReplicar.Alvos(doc.Database, chave, atual);
        if (alvos.Count(a => !a.EhOrigem) == 0)
        {
            ed.WriteMessage("\nO desenho so tem este layout.");
            return;
        }
        LayoutReplicar.Escolha? esc = LayoutReplicar.Escolher(alvos, objetos.Count, posicao, remover);
        if (esc is null)
        {
            ed.WriteMessage("\nCancelado: nada foi alterado.");
            return;
        }

        OpResult r = remover
            ? LayoutReplicar.Remover(doc, objetos, esc.Layouts)
            : LayoutReplicar.Replicar(doc, objetos, esc.Layouts, desloc, esc.Substituir);
        ed.WriteMessage("\n" + r.Mensagem + (remover ? "" : " Para voltar: Ctrl+Z, ou C3DREPLICAR > Remover."));
        if (r.Falhas > 0)
            PluginLog.Aviso("Layouts", "Replicar: " + r.Mensagem);
        else
            PluginLog.Info("Layouts", "Replicar: " + r.Mensagem);
    }

    /// <summary>
    /// Gira o texto dos leaders do Model para ficar horizontal na viewport (vista girada):
    /// [Todos na viewport/Selecionar]. Aceita leaders ou a viewport selecionados antes do comando.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.GirarLeaders, CommandFlags.Modal | CommandFlags.UsePickSet)]
    public void GirarLeaders() => LayoutGirarLeaders.Executar();

    /// <summary>
    /// Numeracao de pranchas direto na linha de comando (ex-NP):
    /// [Configurar/Atualizar] como na LISP original.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.Numerar, CommandFlags.Modal)]
    public void Numerar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;

        var pko = new PromptKeywordOptions("\nNumeracao de pranchas [Configurar/Atualizar] <Atualizar>: ", "Configurar Atualizar") { AllowNone = true };
        PromptResult pr = ed.GetKeywords(pko);
        if (pr.Status == PromptStatus.Cancel || pr.Status == PromptStatus.Error)
            return;

        if (pr.Status == PromptStatus.OK && pr.StringResult == "Configurar")
        {
            if (!Escolher(doc, true) || !Escolher(doc, false))
                return;
        }

        OpResult r = LayoutNumbering.Numerar(doc, LayoutNumbering.FormatoGravado(doc.Database) ?? NumberingRule.Padrao(2));
        ed.WriteMessage("\n" + r.Mensagem);
        PluginLog.Info("Layouts", "NP: " + r.Mensagem);
        ed.Regen();
    }

    /// <summary>
    /// Codigo da prancha no carimbo: o texto que mostrava o nome do arquivo passa a mostrar o nome
    /// da aba de cada prancha (campo), e as abas podem ser renomeadas para o codigo com o sequencial.
    /// </summary>
    [CommandMethod(C3DCommands.Layouts.CodigoPrancha, CommandFlags.Modal)]
    public void CodigoPrancha()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is not null)
            LayoutSheetCode.Executar(doc);
    }

    /// <summary>Renomeia as abas para prefixo + numero, so pela linha de comando.</summary>
    [CommandMethod(C3DCommands.Layouts.Renumerar, CommandFlags.Modal)]
    public void Renumerar()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is not null)
            LayoutRenumerar.Executar(doc);
    }

    private static bool Escolher(Document doc, bool numero)
    {
        var opt = new PromptNestedEntityOptions(numero
            ? "\nClique no texto/atributo do NUMERO da prancha: "
            : "\nClique no texto/atributo do TOTAL de pranchas: ");
        PromptNestedEntityResult res = doc.Editor.GetNestedEntity(opt);
        if (res.Status != PromptStatus.OK)
            return false;

        using (var tr = doc.Database.TransactionManager.StartTransaction())
        {
            if (tr.GetObject(res.ObjectId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead)
                is not (Autodesk.AutoCAD.DatabaseServices.DBText or Autodesk.AutoCAD.DatabaseServices.MText or Autodesk.AutoCAD.DatabaseServices.AttributeReference))
            {
                doc.Editor.WriteMessage("\nSelecione um texto, MTEXT ou atributo de bloco.");
                return false;
            }
            tr.Commit();
        }

        LayoutNumbering.Marcar(doc, new[] { res.ObjectId }, numero ? "Numero" : "Total", moverLayer: true);
        doc.Editor.WriteMessage($"\nTexto marcado como {(numero ? "numero" : "total")} (layer {(numero ? LayoutOps.LayerNumero : LayoutOps.LayerTotal)}).");
        return true;
    }
}
