using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.GraphicsInterface;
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
        if (dados.Legenda != null || (dados.LegendasLayout?.Count ?? 0) > 0)
        {
            try { DesenharLegenda(db, tr, dados, forcar: false); }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Legenda não atualizada", ex); }
        }
    }

    // ------------------------------------------------------------------ textos das faixas

    private sealed record Rotulo(string Texto, double X, double Y, double Giro, PavPontoRotulo? Ponto = null);

    /// <summary>Giro do texto ao longo da faixa na estaca dada, sempre legivel de baixo ou da direita.</summary>
    public static double Giro(ModeloPavimento m, double estaca)
    {
        double giro = m.Eixo.Direcao(estaca);
        if (Math.Cos(giro) < -1e-9 || (Math.Abs(Math.Cos(giro)) <= 1e-9 && Math.Sin(giro) < 0)) giro += Math.PI;
        return giro;
    }

    /// <summary>
    /// Text style unico dos textos das faixas (pedido do Heyvid em 21/12/2026): o texto nao leva fonte propria, entao
    /// mudar o estilo (fonte, Width factor, Oblique angle) muda todos de uma vez.
    /// </summary>
    public const string EstiloFaixas = "PAV-FAIXAS";

    /// <summary>Conteudo do MText da faixa: so o texto, sem formatacao, para valer o Text style.</summary>
    public static string Conteudo(string texto) => Limpo(texto);

    /// <summary>O Text style das faixas, se ja existe no desenho.</summary>
    public static AcadDb.ObjectId EstiloExistente(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.TextStyleTable)tr.GetObject(db.TextStyleTableId, AcadDb.OpenMode.ForRead);
        return tab.Has(EstiloFaixas) ? tab[EstiloFaixas] : AcadDb.ObjectId.Null;
    }

    /// <summary>O Text style das faixas; criado em Arial na primeira vez e nunca mais mexido pelo plugin.</summary>
    private static AcadDb.ObjectId Estilo(AcadDb.Transaction tr, AcadDb.Database db)
    {
        AcadDb.ObjectId id = EstiloExistente(tr, db);
        if (!id.IsNull) return id;
        var tab = (AcadDb.TextStyleTable)tr.GetObject(db.TextStyleTableId, AcadDb.OpenMode.ForWrite);
        var e = new AcadDb.TextStyleTableRecord
        {
            Name = EstiloFaixas, TextSize = 0, XScale = 1,
            Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Arial", false, false, 0, 34),
        };
        id = tab.Add(e);
        tr.AddNewlyCreatedDBObject(e, true);
        return id;
    }

    private static List<Rotulo> Montar(ModeloPavimento m, PavDados dados, PavRotulos r)
    {
        var lista = new List<Rotulo>();
        if (r.Automatico ?? true)
            foreach (var (faixa, pos, estaca) in m.Rotulos(double.MinValue, double.MaxValue, Math.Max(5.0, r.Passo)))
                lista.Add(new Rotulo(dados.Config.NomeDaFaixa(faixa.Numero), pos.X, pos.Y, Giro(m, estaca)));
        if (r.Pontos != null)
            foreach (PavPontoRotulo p in r.Pontos)
            {
                // ponto que ficou fora de qualquer faixa (geometria mudou): sem texto ate voltar a cair numa faixa
                Tira? faixa = m.FaixaEm(p.Estaca, p.Afast);
                if (faixa == null) continue;
                Pt pos = m.Eixo.Ponto(p.Estaca, p.Afast);
                lista.Add(new Rotulo(dados.Config.NomeDaFaixa(faixa.Numero), pos.X, pos.Y, Giro(m, p.Estaca), p));
            }
        return lista;
    }

    private static string Resumo(List<Rotulo> lista, PavRotulos r)
    {
        var sb = new StringBuilder("E2H").Append(r.Altura.ToString("R", CultureInfo.InvariantCulture));   // E2 = com Text style proprio
        foreach (Rotulo x in lista)
            sb.Append(';').Append(x.Texto).Append(',').Append(Math.Round(x.X, 3).ToString("R", CultureInfo.InvariantCulture)).Append(',')
                .Append(Math.Round(x.Y, 3).ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(Math.Round(x.Giro, 4).ToString("R", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>
    /// Textos inseridos por clique como estao no desenho agora: o que foi apagado a mao sai da lista; o que foi movido passa
    /// a valer no lugar novo (e e girado de novo pelo sentido da faixa).
    /// </summary>
    private static void LerPontos(AcadDb.Database db, AcadDb.Transaction tr, ModeloPavimento m, PavRotulos r)
    {
        if (r.Pontos == null) return;
        for (int i = r.Pontos.Count - 1; i >= 0; i--)
        {
            PavPontoRotulo p = r.Pontos[i];
            if (p.Handle.Length == 0) continue;
            AcadDb.ObjectId id = Achar(db, p.Handle);
            if (id.IsNull) { r.Pontos.RemoveAt(i); continue; }
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is not AcadDb.MText t) continue;
            Pt gravado = m.Eixo.Ponto(p.Estaca, p.Afast);
            if (Math.Abs(t.Location.X - gravado.X) < 1e-4 && Math.Abs(t.Location.Y - gravado.Y) < 1e-4) continue;
            EstAf ea = m.Eixo.Projetar(new Pt(t.Location.X, t.Location.Y));
            p.Estaca = ea.Estaca; p.Afast = ea.Afast;
        }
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

        bool tinha = r.Entidades.Count > 0 || (r.Pontos?.Any(p => p.Handle.Length > 0) ?? false);
        LerPontos(db, tr, m, r);
        if (!forcar && tinha && (r.Pontos?.Count ?? 0) == 0 && !r.Entidades.Any(h => !Achar(db, h).IsNull))
        {
            dados.Rotulos = null;
            PluginLog.Info(Modulo, "Textos das faixas apagados do desenho: deixaram de ser atualizados");
            return 0;
        }

        List<Rotulo> lista = Montar(m, dados, r);
        string resumo = Resumo(lista, r);
        if (!forcar && resumo == r.Assinatura) return 0;

        Apagar(db, tr, r.Entidades);
        if (r.Pontos != null)
        {
            Apagar(db, tr, r.Pontos.Select(p => p.Handle).Where(h => h.Length > 0));
            foreach (PavPontoRotulo p in r.Pontos) p.Handle = "";
        }
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = Layer(tr, db, LayerFaixas, 7);
        AcadDb.ObjectId estilo = Estilo(tr, db);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        var um = new List<string>();
        foreach (Rotulo x in lista)
        {
            var txt = new AcadDb.MText
            {
                TextStyleId = estilo, Contents = Conteudo(x.Texto),
                TextHeight = r.Altura, Location = new Point3d(x.X, x.Y, 0), Rotation = x.Giro,
                Attachment = AcadDb.AttachmentPoint.MiddleCenter,
            };
            if (x.Ponto == null) Por(db, tr, ms, txt, layer, MarcaRotulo, r.Entidades);
            else { um.Clear(); Por(db, tr, ms, txt, layer, MarcaRotulo, um); x.Ponto.Handle = um[0]; }
        }
        r.Assinatura = resumo;
        PluginLog.Info(Modulo, $"Textos das faixas desenhados: {lista.Count}");
        return lista.Count;
    }

    public static void ApagarRotulos(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Rotulos == null) return;
        Apagar(db, tr, dados.Rotulos.Entidades);
        if (dados.Rotulos.Pontos != null) Apagar(db, tr, dados.Rotulos.Pontos.Select(p => p.Handle).Where(h => h.Length > 0));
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

    private static string Resumo(List<LinhaLegenda> linhas, PavDados dados, PavLegenda l, double fator)
    {
        var sb = new StringBuilder("H").Append(l.Texto.ToString("R", CultureInfo.InvariantCulture)).Append(l.Areas ? "|A" : "|-")
            .Append('|').Append(dados.Config.LayerHachura).Append("|F").Append(Math.Round(fator, 9).ToString("R", CultureInfo.InvariantCulture));
        foreach (LinhaLegenda x in linhas)
        {
            PavSolucao sol = x.Solucao;
            sb.Append(";S").Append(sol.Nome).Append(',').Append(sol.Descricao).Append(',').Append(sol.Padrao).Append(',')
                .Append(sol.Escala.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(sol.Angulo.ToString("R", CultureInfo.InvariantCulture));
            if (l.Areas) sb.Append(',').Append(TextoArea(x.Area));
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Todas as legendas do desenho: a do Model (se houver) e as dos layouts.</summary>
    public static List<PavLegenda> Legendas(PavDados dados)
    {
        var r = new List<PavLegenda>();
        if (dados.Legenda != null) r.Add(dados.Legenda);
        if (dados.LegendasLayout != null) r.AddRange(dados.LegendasLayout);
        return r;
    }

    /// <summary>Legenda do espaco dado ("" = Model; senao o handle do bloco do layout); null se nao ha.</summary>
    public static PavLegenda? LegendaDe(PavDados dados, string espaco)
        => espaco.Length == 0 ? dados.Legenda : dados.LegendasLayout?.FirstOrDefault(x => x.Espaco == espaco);

    /// <summary>Poe a legenda no lugar dela nos dados (Model ou lista dos layouts).</summary>
    public static void Guardar(PavDados dados, PavLegenda l)
    {
        if (l.Espaco.Length == 0) { dados.Legenda = l; return; }
        dados.LegendasLayout ??= new List<PavLegenda>();
        if (!dados.LegendasLayout.Contains(l)) dados.LegendasLayout.Add(l);
    }

    private static void Tirar(PavDados dados, PavLegenda l)
    {
        if (ReferenceEquals(dados.Legenda, l)) dados.Legenda = null;
        dados.LegendasLayout?.Remove(l);
        if (dados.LegendasLayout?.Count == 0) dados.LegendasLayout = null;
    }

    /// <summary>Bloco onde a legenda mora: Model space ou o bloco do layout; Null se o layout nao existe mais.</summary>
    private static AcadDb.ObjectId Dono(AcadDb.Database db, AcadDb.Transaction tr, PavLegenda l)
    {
        if (l.Espaco.Length == 0) return AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db);
        AcadDb.ObjectId id = Achar(db, l.Espaco);
        if (id.IsNull) return id;
        return tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.BlockTableRecord b && b.IsLayout ? id : AcadDb.ObjectId.Null;
    }

    /// <summary>
    /// Unidades de papel por unidade do Model no layout da legenda (escala da maior viewport da prancha): a amostra da
    /// hachura sai com a mesma aparencia que a hachura tem na planta vista por essa viewport. 1 no Model ou sem viewport.
    /// </summary>
    private static double Fator(AcadDb.Transaction tr, AcadDb.ObjectId dono, PavLegenda l)
    {
        if (l.Espaco.Length == 0) return 1;
        try
        {
            var btr = (AcadDb.BlockTableRecord)tr.GetObject(dono, AcadDb.OpenMode.ForRead);
            var vps = new List<AcadDb.Viewport>();
            foreach (AcadDb.ObjectId id in btr)
                if (id.ObjectClass.Name == "AcDbViewport" && tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.Viewport v) vps.Add(v);
            if (vps.Count < 2) return 1;
            // a viewport da propria folha e a mais antiga do layout (menor handle): nao conta
            AcadDb.Viewport folha = vps.OrderBy(v => v.Handle.Value).First();
            double melhor = 1, area = 0;
            foreach (AcadDb.Viewport v in vps)
            {
                if (ReferenceEquals(v, folha)) continue;
                double a = v.Width * v.Height, e = v.CustomScale;
                if (a > area && e > 1e-12 && !double.IsNaN(e) && !double.IsInfinity(e)) { area = a; melhor = e; }
            }
            return melhor;
        }
        catch (System.Exception ex) { PluginLog.Diag(Modulo, "Escala da viewport para a legenda: " + ex.Message); return 1; }
    }

    /// <summary>
    /// Desenha (ou refaz) as legendas: a do Model e as dos layouts. Sem <paramref name="forcar"/>, cada uma so e refeita se
    /// as solucoes em uso mudaram, se foi movida ou se a escala da viewport do layout mudou; se o usuario apagou o retangulo
    /// de fora (ou o layout), aquela legenda deixa de existir. <paramref name="so"/> limita a uma legenda. Devolve true se
    /// desenhou alguma.
    /// </summary>
    public static bool DesenharLegenda(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, bool forcar, PavLegenda? so = null)
    {
        bool algum = false;
        foreach (PavLegenda l in Legendas(dados))
        {
            if (so != null && !ReferenceEquals(so, l)) continue;
            try
            {
                int r = DesenharUma(db, tr, dados, l, forcar);
                if (r > 0) algum = true;
                else if (r < 0)
                {
                    Apagar(db, tr, l.Entidades.Append(l.Ancora).ToList());
                    Tirar(dados, l);
                    PluginLog.Info(Modulo, "Legenda apagada do desenho: deixou de ser atualizada");
                }
            }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Legenda não atualizada", ex); }
        }
        return algum;
    }

    // 1 = desenhou, 0 = nada a fazer, -1 = a legenda nao existe mais no desenho
    private static int DesenharUma(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavLegenda l, bool forcar)
    {
        AcadDb.ObjectId dono = Dono(db, tr, l);
        if (dono.IsNull) return -1;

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
            else if (!forcar) return -1;
        }

        double fator = Fator(tr, dono, l);
        List<LinhaLegenda> linhas = Linhas(dados);
        string resumo = Resumo(linhas, dados, l, fator);
        if (!forcar && ancora && resumo == l.Assinatura) return 0;

        Apagar(db, tr, l.Entidades.Append(l.Ancora));
        l.Entidades.Clear();
        l.Ancora = "";
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = Layer(tr, db, LayerLegenda, 7);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(dono, AcadDb.OpenMode.ForWrite);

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
                PavPadroes.Aplicar(hat, db, sol.Padrao, sol.Escala * fator, sol.Angulo);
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
        PluginLog.Info(Modulo, $"Legenda desenhada{(l.Espaco.Length > 0 ? " no layout" : "")}: {linhas.Count} soluções, {l.Entidades.Count + 1} entidades");
        return 1;
    }

    /// <summary>Apaga uma legenda (<paramref name="so"/>) ou todas, do Model e dos layouts.</summary>
    public static void ApagarLegenda(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavLegenda? so = null)
    {
        foreach (PavLegenda l in Legendas(dados))
        {
            if (so != null && !ReferenceEquals(so, l)) continue;
            Apagar(db, tr, l.Entidades.Append(l.Ancora).ToList());
            Tirar(dados, l);
        }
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

/// <summary>
/// Insercao do texto de uma faixa por clique (C3DPAVTEXTOFAIXAS): o texto acompanha o cursor ja com o nome da faixa que
/// esta embaixo dele e girado pelo sentido dela. Fora das faixas nao ha texto.
/// </summary>
internal sealed class PavimentoTextoFaixaJig : DrawJig
{
    private readonly ModeloPavimento _m;
    private readonly PavConfig _cfg;
    private readonly bool _apagar;
    private readonly AcadDb.MText _texto;
    private Point3d _ponto;
    private int _numero = int.MinValue;
    private readonly string _prefixoFonte = "";

    public PavimentoTextoFaixaJig(AcadDb.Database db, ModeloPavimento m, PavConfig cfg, double altura, bool apagar)
    {
        _m = m; _cfg = cfg; _apagar = apagar;
        _texto = new AcadDb.MText();
        _texto.SetDatabaseDefaults(db);
        // a previa usa o Text style das faixas quando ele ja existe (antes do primeiro texto: Arial direto no conteudo)
        using (AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
        {
            AcadDb.ObjectId estilo = PavimentoAnotacoes.EstiloExistente(tr, db);
            if (!estilo.IsNull) _texto.TextStyleId = estilo; else _prefixoFonte = "{\\fArial|b0|i0|c0|p34;";
            tr.Commit();
        }
        _texto.TextHeight = altura;
        _texto.Attachment = AcadDb.AttachmentPoint.MiddleCenter;
        _texto.ColorIndex = 2;
    }

    /// <summary>Faixa sob o ponto aceito (null = fora das faixas).</summary>
    public Tira? Faixa { get; private set; }
    /// <summary>Estaca e afastamento do ponto aceito.</summary>
    public EstAf Local { get; private set; }

    protected override SamplerStatus Sampler(JigPrompts prompts)
    {
        var op = new JigPromptPointOptions("\nPonto de inserção do texto na faixa")
        {
            UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted,
        };
        op.Keywords.Add("Todas"); op.Keywords.Add("Prefixo"); op.Keywords.Add("Altura", "aLtura", "aLtura");
        op.Keywords.Add("Espacamento", "Espacamento", "Espaçamento");
        if (_apagar) op.Keywords.Add("Apagar");
        op.AppendKeywordsToMessage = true;
        PromptPointResult r = prompts.AcquirePoint(op);
        if (r.Status != PromptStatus.OK) return SamplerStatus.Cancel;
        if (r.Value.DistanceTo(_ponto) < 1e-6 && _numero != int.MinValue) return SamplerStatus.NoChange;
        _ponto = r.Value;
        Local = _m.Eixo.Projetar(new Pt(_ponto.X, _ponto.Y));
        Faixa = _m.FaixaEm(Local.Estaca, Local.Afast);
        int numero = Faixa?.Numero ?? -1;
        if (numero != _numero)
        {
            _numero = numero;
            if (Faixa != null) _texto.Contents = _prefixoFonte + PavimentoAnotacoes.Conteudo(_cfg.NomeDaFaixa(numero)) + (_prefixoFonte.Length > 0 ? "}" : "");
        }
        if (Faixa != null)
        {
            _texto.Location = new Point3d(_ponto.X, _ponto.Y, 0);
            _texto.Rotation = PavimentoAnotacoes.Giro(_m, Local.Estaca);
        }
        return SamplerStatus.OK;
    }

    protected override bool WorldDraw(WorldDraw draw)
    {
        if (Faixa != null) draw.Geometry.Draw(_texto);
        return true;
    }

    /// <summary>Libera o texto da previa (ele nunca entra no desenho).</summary>
    public void Soltar() => _texto.Dispose();
}
