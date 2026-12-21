using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcColor = Autodesk.AutoCAD.Colors.Color;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Anotacoes do pavimento desenhadas no DWG e mantidas em dia pelo modulo: o texto que identifica cada faixa
/// (C3DPAVTEXTOFAIXAS) e a legenda das solucoes (C3DPAVLEGENDA). As duas sao conferidas a cada gravacao do modulo
/// (<see cref="PavimentoStore.Gravar"/>) e so sao refeitas quando o conteudo muda.
/// </summary>
internal static class PavimentoAnotacoes
{
    private const string Modulo = "PAVIMENTO";
    public const string RegApp = "C3D_PAV_ANOTACAO";
    private const string MarcaRotulo = "FAIXA", MarcaLegenda = "LEGENDA", MarcaAncora = "ANCORA";
    public const string LayerFaixas = "PAV-FAIXAS", LayerLegenda = "PAV-LEGENDA";

    private static readonly AcColor PorLayer = AcColor.FromColorIndex(ColorMethod.ByLayer, 256);
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Chamado a cada gravacao do modulo. Falha aqui nao impede gravar.</summary>
    public static void Atualizar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Rotulos != null)
        {
            try
            {
                PavSessao? s = PavSessao.Aberta(db);
                if (s?.Modelo != null && ReferenceEquals(s.Dados, dados)) DesenharRotulos(db, tr, s, forcar: false);
            }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Textos das faixas não atualizados", ex); }
        }
        if (dados.Legenda != null)
        {
            try { DesenharLegenda(db, tr, dados, forcar: false); }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Legenda não atualizada", ex); }
        }
    }

    // ------------------------------------------------------------------ textos das faixas

    private sealed record Rotulo(string Texto, double X, double Y, double Giro);

    private static List<Rotulo> Montar(ModeloPavimento m, PavDados dados, PavRotulos r)
    {
        var lista = new List<Rotulo>();
        foreach (var (faixa, pos, estaca) in m.Rotulos(double.MinValue, double.MaxValue, Math.Max(5.0, r.Passo)))
        {
            // ao longo da faixa, sempre legivel de baixo ou da direita
            double giro = m.Eixo.Direcao(estaca);
            if (Math.Cos(giro) < -1e-9 || (Math.Abs(Math.Cos(giro)) <= 1e-9 && Math.Sin(giro) < 0)) giro += Math.PI;
            lista.Add(new Rotulo(dados.Config.NomeDaFaixa(faixa.Numero), pos.X, pos.Y, giro));
        }
        return lista;
    }

    private static string Resumo(List<Rotulo> lista, PavRotulos r)
    {
        var sb = new StringBuilder("H").Append(r.Altura.ToString("R", CultureInfo.InvariantCulture));
        foreach (Rotulo x in lista)
            sb.Append(';').Append(x.Texto).Append(',').Append(Math.Round(x.X, 3).ToString("R", CultureInfo.InvariantCulture)).Append(',')
                .Append(Math.Round(x.Y, 3).ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(Math.Round(x.Giro, 4).ToString("R", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>
    /// Desenha (ou refaz) os textos das faixas. Sem <paramref name="forcar"/>, so refaz se o nome, a posicao ou a altura de
    /// algum texto mudou; se o usuario apagou todos os textos, eles deixam de existir. Devolve quantos textos desenhou
    /// (0 = nada a fazer).
    /// </summary>
    public static int DesenharRotulos(AcadDb.Database db, AcadDb.Transaction tr, PavSessao s, bool forcar)
    {
        PavDados dados = s.Dados;
        PavRotulos? r = dados.Rotulos;
        ModeloPavimento? m = s.Modelo;
        if (r == null || m == null) return 0;

        if (!forcar && r.Entidades.Count > 0 && !r.Entidades.Any(h => !Achar(db, h).IsNull))
        {
            dados.Rotulos = null;
            PluginLog.Info(Modulo, "Textos das faixas apagados do desenho: deixaram de ser atualizados");
            return 0;
        }

        List<Rotulo> lista = Montar(m, dados, r);
        string resumo = Resumo(lista, r);
        if (!forcar && resumo == r.Assinatura) return 0;

        Apagar(db, tr, r.Entidades);
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = Layer(tr, db, LayerFaixas, 7);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        foreach (Rotulo x in lista)
        {
            var txt = new AcadDb.MText
            {
                Contents = "{\\fArial|b0|i0|c0|p34;" + Limpo(x.Texto) + "}",
                TextHeight = r.Altura, Location = new Point3d(x.X, x.Y, 0), Rotation = x.Giro,
                Attachment = AcadDb.AttachmentPoint.MiddleCenter,
            };
            Por(db, tr, ms, txt, layer, MarcaRotulo, r.Entidades);
        }
        r.Assinatura = resumo;
        PluginLog.Info(Modulo, $"Textos das faixas desenhados: {lista.Count}");
        return lista.Count;
    }

    public static void ApagarRotulos(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Rotulos == null) return;
        Apagar(db, tr, dados.Rotulos.Entidades);
        dados.Rotulos = null;
    }

    // ------------------------------------------------------------------ legenda

    private sealed record LinhaLegenda(PavSolucao Solucao, double Area, int Trechos);

    private static List<LinhaLegenda> Linhas(PavDados dados)
    {
        var r = new List<LinhaLegenda>();
        foreach (PavSolucao sol in dados.Solucoes)
        {
            double area = 0; int n = 0;
            foreach (PavTrecho t in dados.Trechos)
                if (t.Solucao.Equals(sol.Nome, StringComparison.CurrentCultureIgnoreCase)) { area += t.Area; n++; }
            if (n > 0) r.Add(new LinhaLegenda(sol, area, n));
        }
        return r;
    }

    private static string TextoArea(double area) => area.ToString("#,##0.00", Br) + " m²";

    private static string Resumo(List<LinhaLegenda> linhas, PavDados dados, PavLegenda l)
    {
        var sb = new StringBuilder("H").Append(l.Texto.ToString("R", CultureInfo.InvariantCulture)).Append(l.Areas ? "|A" : "|-")
            .Append('|').Append(dados.Config.LayerHachura);
        foreach (LinhaLegenda x in linhas)
        {
            PavSolucao sol = x.Solucao;
            sb.Append(";S").Append(sol.Nome).Append(',').Append(sol.Descricao).Append(',').Append(sol.Padrao).Append(',')
                .Append(sol.Escala.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(sol.Angulo.ToString("R", CultureInfo.InvariantCulture));
            if (l.Areas) sb.Append(',').Append(TextoArea(x.Area));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>
    /// Desenha (ou refaz) a legenda. Sem <paramref name="forcar"/>, so refaz se as solucoes em uso mudaram ou se a legenda
    /// foi movida; se o usuario apagou o retangulo de fora, a legenda deixa de existir. Devolve true se desenhou.
    /// </summary>
    public static bool DesenharLegenda(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, bool forcar)
    {
        PavLegenda? l = dados.Legenda;
        if (l == null) return false;

        bool ancora = false;
        if (l.Ancora.Length > 0)
        {
            AcadDb.ObjectId id = Achar(db, l.Ancora);
            if (!id.IsNull && tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.Polyline pl && pl.NumberOfVertices > 0)
            {
                ancora = true;
                Point2d p = pl.GetPoint2dAt(0);
                if (!forcar && (Math.Abs(p.X - l.X) > 1e-6 || Math.Abs(p.Y - l.Y) > 1e-6))
                {
                    l.X = p.X; l.Y = p.Y;   // movida pelo usuario: segue para o lugar novo
                    forcar = true;
                }
            }
            else if (!forcar)
            {
                ApagarLegenda(db, tr, dados);
                PluginLog.Info(Modulo, "Legenda apagada do desenho: deixou de ser atualizada");
                return false;
            }
        }

        List<LinhaLegenda> linhas = Linhas(dados);
        string resumo = Resumo(linhas, dados, l);
        if (!forcar && ancora && resumo == l.Assinatura) return false;

        Apagar(db, tr, l.Entidades.Append(l.Ancora));
        l.Entidades.Clear();
        l.Ancora = "";
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = Layer(tr, db, LayerLegenda, 7);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);

        double h = Math.Clamp(l.Texto, 0.01, 1000);
        double margem = h, altTitulo = 2.6 * h, altLinha = 2.4 * h, larguraAmostra = 4 * h, altAmostra = 1.4 * h, vao = 1.5 * h;

        AcadDb.MText Texto(string texto, double altura, AcadDb.AttachmentPoint encaixe)
        {
            var t = new AcadDb.MText { Contents = Limpo(texto), TextHeight = altura, Location = new Point3d(l.X, l.Y, 0), Attachment = encaixe };
            Por(db, tr, ms, t, layer, MarcaLegenda, l.Entidades);
            t.TextStyleId = db.Textstyle;
            return t;
        }

        // os textos vao primeiro para o desenho: a largura das colunas e a medida no estilo de texto do proprio DWG
        AcadDb.MText titulo = Texto("LEGENDA", 1.2 * h, AcadDb.AttachmentPoint.MiddleCenter);
        var nomes = new List<AcadDb.MText>();
        var descricoes = new List<AcadDb.MText?>();
        var areas = new List<AcadDb.MText?>();
        double lNome = 0, lDesc = 0, lArea = 0;
        foreach (LinhaLegenda x in linhas)
        {
            AcadDb.MText n = Texto(x.Solucao.Nome, h, AcadDb.AttachmentPoint.MiddleLeft);
            nomes.Add(n); lNome = Math.Max(lNome, n.ActualWidth);
            AcadDb.MText? d = string.IsNullOrWhiteSpace(x.Solucao.Descricao) ? null : Texto(x.Solucao.Descricao.Trim(), h, AcadDb.AttachmentPoint.MiddleLeft);
            descricoes.Add(d); if (d != null) lDesc = Math.Max(lDesc, d.ActualWidth);
            AcadDb.MText? a = l.Areas ? Texto(TextoArea(x.Area), h, AcadDb.AttachmentPoint.MiddleRight) : null;
            areas.Add(a); if (a != null) lArea = Math.Max(lArea, a.ActualWidth);
        }
        double largura = margem + larguraAmostra + margem + lNome + (lDesc > 0 ? vao + lDesc : 0) + (lArea > 0 ? vao + lArea : 0) + margem;
        largura = Math.Max(largura, titulo.ActualWidth + 2 * margem);
        double altura = altTitulo + linhas.Count * altLinha + (linhas.Count > 0 ? 0.6 * h : 0);

        titulo.Location = new Point3d(l.X + 0.5 * largura, l.Y - 0.5 * altTitulo, 0);
        AcadDb.Polyline Retangulo(double x1, double x2, double yc, double yb)
        {
            var pl = new AcadDb.Polyline();
            pl.AddVertexAt(0, new Point2d(l.X + x1, l.Y + yc), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(l.X + x2, l.Y + yc), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(l.X + x2, l.Y + yb), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(l.X + x1, l.Y + yb), 0, 0, 0);
            pl.Closed = true;
            return pl;
        }

        for (int i = 0; i < linhas.Count; i++)
        {
            PavSolucao sol = linhas[i].Solucao;
            double yc = -altTitulo - (i + 0.5) * altLinha, x = margem + larguraAmostra + margem;
            nomes[i].Location = new Point3d(l.X + x, l.Y + yc, 0);
            if (descricoes[i] is AcadDb.MText d) d.Location = new Point3d(l.X + x + lNome + vao, l.Y + yc, 0);
            if (areas[i] is AcadDb.MText a) a.Location = new Point3d(l.X + largura - margem, l.Y + yc, 0);
            try
            {
                // amostra: hachura no layer da solucao (cor, Lineweight e Transparency seguem o layer, como na planta)
                AcadDb.ObjectId layerSol = PavimentoHatch.LayerDaSolucao(tr, db, dados.Config, sol);
                var hat = new AcadDb.Hatch();
                Por(db, tr, ms, hat, layerSol, MarcaLegenda, l.Entidades);
                string padrao = string.IsNullOrWhiteSpace(sol.Padrao) ? "SOLID" : sol.Padrao.Trim().ToUpperInvariant();
                try { hat.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao); }
                catch (System.Exception) { padrao = "SOLID"; hat.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao); }
                if (padrao != "SOLID")
                {
                    hat.PatternScale = Math.Max(0.001, sol.Escala);
                    hat.PatternAngle = sol.Angulo * Math.PI / 180.0;
                    hat.SetHatchPattern(AcadDb.HatchPatternType.PreDefined, padrao);
                }
                hat.Associative = false;
                hat.HatchStyle = AcadDb.HatchStyle.Normal;
                double x1 = l.X + margem, x2 = x1 + larguraAmostra, y1 = l.Y + yc + 0.5 * altAmostra, y2 = l.Y + yc - 0.5 * altAmostra;
                var loop = new Point2dCollection { new Point2d(x1, y1), new Point2d(x2, y1), new Point2d(x2, y2), new Point2d(x1, y2), new Point2d(x1, y1) };
                hat.AppendLoop(AcadDb.HatchLoopTypes.External | AcadDb.HatchLoopTypes.Polyline, loop, new DoubleCollection { 0, 0, 0, 0, 0 });
                hat.EvaluateHatch(true);
                Por(db, tr, ms, Retangulo(margem, margem + larguraAmostra, yc + 0.5 * altAmostra, yc - 0.5 * altAmostra), layerSol, MarcaLegenda, l.Entidades);
            }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Amostra da solução {sol.Nome} na legenda: {ex.Message}"); }
        }

        if (linhas.Count > 0)
            Por(db, tr, ms, new AcadDb.Line(new Point3d(l.X, l.Y - altTitulo, 0), new Point3d(l.X + largura, l.Y - altTitulo, 0)), layer, MarcaLegenda, l.Entidades);
        var fora = Retangulo(0, largura, 0, -altura);
        var ancoras = new List<string>();
        Por(db, tr, ms, fora, layer, MarcaAncora, ancoras);
        l.Ancora = ancoras[0];
        l.Assinatura = resumo;
        PluginLog.Info(Modulo, $"Legenda desenhada: {linhas.Count} soluções, {l.Entidades.Count + 1} entidades");
        return true;
    }

    public static void ApagarLegenda(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Legenda == null) return;
        Apagar(db, tr, dados.Legenda.Entidades.Append(dados.Legenda.Ancora));
        dados.Legenda = null;
    }

    /// <summary>Canto de cima, a esquerda, da legenda como esta no desenho agora; null se o retangulo de fora nao existe mais.</summary>
    public static Point2d? Canto(AcadDb.Database db, PavLegenda l)
    {
        try
        {
            AcadDb.ObjectId id = Achar(db, l.Ancora);
            if (id.IsNull) return null;
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            return tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.Polyline pl && pl.NumberOfVertices > 0 ? pl.GetPoint2dAt(0) : null;
        }
        catch (System.Exception) { return null; }
    }

    // ------------------------------------------------------------------ comum

    private static string Limpo(string texto) => texto.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}");

    private static void Por(AcadDb.Database db, AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, AcadDb.Entity e, AcadDb.ObjectId layer, string marca, List<string> handles)
    {
        e.SetDatabaseDefaults(db);
        e.LayerId = layer;
        e.Color = PorLayer;
        e.LineWeight = AcadDb.LineWeight.ByLayer;
        ms.AppendEntity(e);
        tr.AddNewlyCreatedDBObject(e, true);
        e.XData = new AcadDb.ResultBuffer(
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, marca));
        handles.Add(e.Handle.Value.ToString("X"));
    }

    private static AcadDb.ObjectId Achar(AcadDb.Database db, string handle)
    {
        if (!long.TryParse(handle, NumberStyles.HexNumber, null, out long v)) return AcadDb.ObjectId.Null;
        return db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) && !id.IsErased ? id : AcadDb.ObjectId.Null;
    }

    private static void Apagar(AcadDb.Database db, AcadDb.Transaction tr, IEnumerable<string> handles)
    {
        foreach (string h in handles.ToList())
        {
            try
            {
                AcadDb.ObjectId id = Achar(db, h);
                if (!id.IsNull && tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is AcadDb.Entity e) e.Erase();
            }
            catch (System.Exception ex) { PluginLog.Diag(Modulo, "Anotação antiga não apagada: " + ex.Message); }
        }
        if (handles is List<string> lista) lista.Clear();
    }

    private static void GarantirRegApp(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.RegAppTable)tr.GetObject(db.RegAppTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(RegApp)) return;
        tab.UpgradeOpen();
        var r = new AcadDb.RegAppTableRecord { Name = RegApp };
        tab.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    private static AcadDb.ObjectId Layer(AcadDb.Transaction tr, AcadDb.Database db, string nome, short cor)
    {
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome)) return tab[nome];
        tab.UpgradeOpen();
        var l = new AcadDb.LayerTableRecord { Name = nome, Color = AcColor.FromColorIndex(ColorMethod.ByAci, cor) };
        AcadDb.ObjectId id = tab.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        return id;
    }
}
