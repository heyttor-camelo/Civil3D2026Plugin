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
/// Diagrama linear do pavimento desenhado no DWG (C3DPAVDIAGRAMA), no formato das pranchas: moldura, regua de estacas,
/// uma linha por faixa e a barra de cada trecho (Hatch no layer da solucao, com o Property Set C3D_PAVIMENTO_DIAGRAMA).
/// Dinamico: e conferido a cada gravacao do modulo e refeito quando os trechos, as solucoes ou as faixas mudam; se o
/// usuario mover o diagrama, ele e refeito no lugar novo (a ancora e o retangulo de fora).
/// </summary>
internal static class PavimentoDiagramaDwg
{
    private const string Modulo = "PAVIMENTO";
    public const string RegApp = "C3D_PAV_DIAGRAMA";
    private const string MarcaBarra = "BARRA", MarcaItem = "ITEM", MarcaAncora = "ANCORA";
    public const string LayerMoldura = "DL_MOLDURA", LayerTexto = "DL_TEXTO", LayerEstacas = "DL_ESTACAS", LayerGrade = "DL_GRADE";

    private static readonly AcColor PorLayer = AcColor.FromColorIndex(ColorMethod.ByLayer, 256);

    private static (ModeloPavimento Modelo, string Chave, DiagramaLinear Diagrama)? _cache;

    /// <summary>Contas do diagrama com os trechos de agora.</summary>
    public static DiagramaLinear Montar(ModeloPavimento m, PavDados dados, PavDiagrama d)
    {
        var trechos = dados.Trechos.Select(t => new TrechoDiagrama(t.Id, t.Faixa, t.AreaCodigo, t.Inicio, t.Fim, t.Modo == PavTrecho.Fatia, t.Solucao, t.Area));
        return DiagramaLinear.Montar(m, trechos, new OpcoesDiagrama
        {
            Texto = d.Texto, AlturaLinha = d.AlturaLinha, EscalaH = d.EscalaH,
            PrefixoFaixa = dados.Config.PrefixoFaixa ?? PavConfig.PrefixoPadrao,
            Titulo = d.Titulo ?? TituloPadrao(dados),
            ReguaCima = d.ReguaCimaLigada, ReguaBaixo = d.ReguaBaixoLigada, CadaEstaca = d.CadaEstaca,
            TextoSolucao = d.TextoSolucao, TextoExtensao = d.TextoExtensao, TextoArea = d.TextoArea, EstacasNasBarras = d.EstacasNasBarras, Linhas = d.Linhas,
        });
    }

    public static string TituloPadrao(PavDados dados)
        => "DIAGRAMA LINEAR DO PAVIMENTO" + (dados.Config.Alignment.Length > 0 ? " - " + dados.Config.Alignment : "");

    /// <summary>Text style de todos os textos do diagrama; criado em Arial na primeira vez e nunca mais mexido pelo plugin.</summary>
    public const string EstiloTexto = "PAV-DIAGRAMA";

    private static AcadDb.ObjectId GarantirEstilo(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.TextStyleTable)tr.GetObject(db.TextStyleTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(EstiloTexto)) return tab[EstiloTexto];
        tab.UpgradeOpen();
        var e = new AcadDb.TextStyleTableRecord
        {
            Name = EstiloTexto, TextSize = 0, XScale = 1,
            Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Arial", false, false, 0, 34),
        };
        AcadDb.ObjectId id = tab.Add(e);
        tr.AddNewlyCreatedDBObject(e, true);
        return id;
    }

    /// <summary>O diagrama como esta desenhado (para o station tracking); guardado ate o desenho dele mudar.</summary>
    public static DiagramaLinear? Desenhado(PavSessao s)
    {
        PavDiagrama? d = s.Dados.Diagrama;
        ModeloPavimento? m = s.Modelo;
        if (d == null || m == null) return null;
        if (_cache is { } c && ReferenceEquals(c.Modelo, m) && c.Chave == d.Assinatura) return c.Diagrama;
        DiagramaLinear g = Montar(m, s.Dados, d);
        _cache = (m, d.Assinatura, g);
        return g;
    }

    private static string Resumo(DiagramaLinear g, PavDados dados, PavDiagrama d)
    {
        var sb = new StringBuilder(g.Assinatura());
        sb.Append("|H").Append(d.Texto.ToString("R", CultureInfo.InvariantCulture));
        foreach (string nome in g.Barras.Select(b => b.Solucao).Distinct(StringComparer.CurrentCultureIgnoreCase))
        {
            PavSolucao? sol = dados.Solucao(nome);
            if (sol == null) continue;
            sb.Append(";S").Append(sol.Nome).Append(',').Append(sol.Descricao).Append(',').Append(sol.Padrao).Append(',')
                .Append(sol.Escala.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(sol.Angulo.ToString("R", CultureInfo.InvariantCulture))
                .Append(',').Append(PavCamada.Resumo(sol.ListaCamadas()));
        }
        foreach (PavTrecho t in dados.Trechos)
            sb.Append(";A").Append(t.Id).Append(',').Append(Math.Round(t.Area, 2).ToString("R", CultureInfo.InvariantCulture));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    private static AcadDb.ObjectId Achar(AcadDb.Database db, string handle)
    {
        if (!long.TryParse(handle, NumberStyles.HexNumber, null, out long v)) return AcadDb.ObjectId.Null;
        return db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) && !id.IsErased ? id : AcadDb.ObjectId.Null;
    }

    private static void ApagarEntidades(AcadDb.Database db, AcadDb.Transaction tr, PavDiagrama d)
    {
        foreach (string h in d.Entidades.Append(d.Ancora))
        {
            try
            {
                AcadDb.ObjectId id = Achar(db, h);
                if (!id.IsNull && tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is AcadDb.Entity e) e.Erase();
            }
            catch (System.Exception ex) { PluginLog.Diag(Modulo, "Diagrama: entidade antiga não apagada: " + ex.Message); }
        }
        d.Entidades.Clear();
        d.Ancora = "";
    }

    /// <summary>
    /// Canto de cima, a esquerda, do retangulo de fora como esta no desenho agora (o usuario pode ter movido o diagrama);
    /// null se o retangulo nao existe mais ou nao pode ser lido neste momento.
    /// </summary>
    public static Point2d? Canto(AcadDb.Database db, PavDiagrama d)
    {
        try
        {
            AcadDb.ObjectId id = Achar(db, d.Ancora);
            if (id.IsNull) return null;
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            return tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.Polyline pl && pl.NumberOfVertices > 0 ? pl.GetPoint2dAt(0) : null;
        }
        catch (System.Exception) { return null; }
    }

    /// <summary>Apaga o diagrama do desenho e dos dados.</summary>
    public static void Apagar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Diagrama == null) return;
        ApagarEntidades(db, tr, dados.Diagrama);
        dados.Diagrama = null;
        _cache = null;
    }

    /// <summary>Chamado a cada gravacao do modulo: refaz o diagrama se o conteudo dele mudou. Falha aqui nao impede gravar.</summary>
    public static void Atualizar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados)
    {
        if (dados.Diagrama == null) return;
        try
        {
            PavSessao? s = PavSessao.Aberta(db);
            if (s?.Modelo == null || !ReferenceEquals(s.Dados, dados)) return;
            Desenhar(db, tr, s, forcar: false);
        }
        catch (System.Exception ex) { PluginLog.Erro(Modulo, "Diagrama linear não atualizado", ex); }
    }

    /// <summary>
    /// Desenha (ou refaz) o diagrama de <see cref="PavDados.Diagrama"/>. Sem <paramref name="forcar"/>, so refaz se o conteudo
    /// mudou ou se o diagrama foi movido; se o usuario apagou o retangulo de fora, o diagrama deixa de existir.
    /// Devolve true se desenhou.
    /// </summary>
    public static bool Desenhar(AcadDb.Database db, AcadDb.Transaction tr, PavSessao s, bool forcar)
    {
        PavDados dados = s.Dados;
        PavDiagrama? d = dados.Diagrama;
        ModeloPavimento? m = s.Modelo;
        if (d == null || m == null) return false;

        bool ancora = false;
        if (d.Ancora.Length > 0)
        {
            AcadDb.ObjectId id = Achar(db, d.Ancora);
            if (!id.IsNull && tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is AcadDb.Polyline pl && pl.NumberOfVertices > 0)
            {
                ancora = true;
                Point2d p = pl.GetPoint2dAt(0);
                double x = p.X + d.LarguraTitulos, y = p.Y - d.ReguaCima;
                if (!forcar && (Math.Abs(x - d.X) > 1e-6 || Math.Abs(y - d.Y) > 1e-6))
                {
                    d.X = x; d.Y = y;   // movido pelo usuario: segue para o lugar novo
                    forcar = true;
                }
            }
            else if (!forcar)
            {
                Apagar(db, tr, dados);
                PluginLog.Info(Modulo, "Diagrama linear apagado do desenho: deixou de ser atualizado");
                return false;
            }
        }

        DiagramaLinear g = Montar(m, dados, d);
        string resumo = Resumo(g, dados, d);
        if (!forcar && ancora && resumo == d.Assinatura) return false;

        ApagarEntidades(db, tr, d);
        GarantirRegApp(tr, db);
        AcadDb.ObjectId lMoldura = Layer(tr, db, LayerMoldura, 7), lTexto = Layer(tr, db, LayerTexto, 7),
            lEstacas = Layer(tr, db, LayerEstacas, 7), lGrade = Layer(tr, db, LayerGrade, 8);
        AcadDb.ObjectId LayerDe(string camada) => camada switch
        {
            DiagramaLinear.Moldura => lMoldura, DiagramaLinear.Estacas => lEstacas, DiagramaLinear.Grade => lGrade, _ => lTexto,
        };
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        double ox = d.X, oy = d.Y;
        AcadDb.ObjectId estiloTexto = db.Textstyle;
        try { estiloTexto = GarantirEstilo(tr, db); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Text style do diagrama: " + ex.Message); }

        void Por(AcadDb.Entity e, AcadDb.ObjectId layer, string marca, int trecho = 0)
        {
            e.SetDatabaseDefaults(db);
            e.LayerId = layer;
            e.Color = PorLayer;
            e.LineWeight = AcadDb.LineWeight.ByLayer;
            ms.AppendEntity(e);
            tr.AddNewlyCreatedDBObject(e, true);
            e.XData = new AcadDb.ResultBuffer(
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, marca),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, trecho));
            if (marca == MarcaAncora) d.Ancora = e.Handle.Value.ToString("X");
            else d.Entidades.Add(e.Handle.Value.ToString("X"));
        }
        AcadDb.Polyline Retangulo(double x1, double x2, double yc, double yb)
        {
            var pl = new AcadDb.Polyline();
            pl.AddVertexAt(0, new Point2d(ox + x1, oy + yc), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(ox + x2, oy + yc), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(ox + x2, oy + yb), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(ox + x1, oy + yb), 0, 0, 0);
            pl.Closed = true;
            return pl;
        }

        // barras primeiro (ficam por baixo das linhas e dos textos); a de Alargamento vem depois da de faixa inteira
        AcadDb.ObjectId definicao = AcadDb.ObjectId.Null;
        try { definicao = PavimentoPropriedades.DefinicaoDiagrama(tr, db); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Property Set do diagrama não criado: " + ex.Message); }
        var porId = dados.Trechos.ToDictionary(t => t.Id);
        foreach (BarraDiagrama b in g.Barras)
        {
            if (!porId.TryGetValue(b.Trecho, out PavTrecho? t)) continue;
            PavSolucao sol = dados.Solucao(t.Solucao) ?? new PavSolucao { Nome = t.Solucao, Cor = 7 };
            try
            {
                var h = new AcadDb.Hatch();
                Por(h, PavimentoHatch.LayerDaSolucao(tr, db, dados.Config, sol), MarcaBarra, t.Id);
                PavPadroes.Aplicar(h, db, sol.Padrao, sol.Escala, sol.Angulo);
                h.Associative = false;
                h.HatchStyle = AcadDb.HatchStyle.Normal;
                var loop = new Point2dCollection
                {
                    new Point2d(ox + b.X1, oy + b.YCima), new Point2d(ox + b.X2, oy + b.YCima),
                    new Point2d(ox + b.X2, oy + b.YBaixo), new Point2d(ox + b.X1, oy + b.YBaixo), new Point2d(ox + b.X1, oy + b.YCima),
                };
                h.AppendLoop(AcadDb.HatchLoopTypes.External | AcadDb.HatchLoopTypes.Polyline, loop, new DoubleCollection { 0, 0, 0, 0, 0 });
                h.EvaluateHatch(true);
                if (!definicao.IsNull)
                {
                    try { PavimentoPropriedades.NaBarra(tr, h, definicao, t, sol); }
                    catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Property Set da barra do trecho {t.Id}: {ex.Message}"); }
                }
                // contorno da barra, para o Osnap e para a barra de padrao aberto continuar visivel
                Por(Retangulo(b.X1, b.X2, b.YCima, b.YBaixo), h.LayerId, MarcaItem, t.Id);
            }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Barra do trecho {t.Id} no diagrama: {ex.Message}"); }
        }

        foreach (QuadroDiagrama q in g.Quadros) Por(Retangulo(q.X1, q.X2, q.YCima, q.YBaixo), lGrade, MarcaItem);
        foreach (LinhaDiagrama l in g.Linhas)
            Por(new AcadDb.Line(new Point3d(ox + l.A.X, oy + l.A.Y, 0), new Point3d(ox + l.B.X, oy + l.B.Y, 0)), LayerDe(l.Camada), MarcaItem);
        Por(Retangulo(-g.LarguraTitulos, g.Largura, g.ReguaCima, g.Pe), lMoldura, MarcaAncora);
        foreach (TextoDiagrama t in g.Textos)
        {
            try
            {
                var txt = new AcadDb.MText
                {
                    Contents = t.Texto.Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}"),
                    TextHeight = t.Altura, Location = new Point3d(ox + t.Posicao.X, oy + t.Posicao.Y, 0),
                    Attachment = t.Centro ? AcadDb.AttachmentPoint.MiddleCenter : AcadDb.AttachmentPoint.MiddleLeft,
                };
                Por(txt, LayerDe(t.Camada), MarcaItem);
                txt.TextStyleId = estiloTexto;
                if (Math.Abs(t.Giro) > 1e-9) txt.Rotation = t.Giro;
                if (t.Fundo)
                {
                    // texto sobre a hachura da barra: mascara na cor do fundo da tela, como nas etiquetas do Civil
                    txt.BackgroundFill = true;
                    txt.UseBackgroundColor = true;
                    txt.BackgroundScaleFactor = 1.25;
                }
                if (t.Vao > 0)
                {
                    // largura medida no estilo de texto do desenho (a conta do Calc e so uma estimativa): o texto e a
                    // mascara ficam dentro da barra; se nao couber, encurta e, por fim, sai
                    string[] opcoes = { t.Medio, t.Curto };
                    int k = 0;
                    while (txt.ActualWidth + 0.5 * t.Altura > t.Vao)
                    {
                        while (k < opcoes.Length && opcoes[k].Length == 0) k++;
                        if (k >= opcoes.Length) { txt.Erase(); break; }
                        txt.Contents = opcoes[k++].Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}");
                    }
                }
            }
            catch (System.Exception ex) { PluginLog.Diag(Modulo, "Texto do diagrama: " + ex.Message); }
        }

        d.Assinatura = resumo;
        d.Inicio = g.Inicio; d.Fim = g.Fim; d.Largura = g.Largura; d.LarguraTitulos = g.LarguraTitulos;
        d.ReguaCima = g.ReguaCima; d.Pe = g.Pe;
        d.EscalaH = g.EscalaH; d.AlturaLinha = g.AlturaLinha;
        _cache = (m, resumo, g);
        PluginLog.Info(Modulo, $"Diagrama linear desenhado: {g.Titulos.Count} linhas, {g.Barras.Count} barras, {d.Entidades.Count + 1} entidades");
        return true;
    }

    /// <summary>True se a entidade e o retangulo de fora (ancora) do diagrama deste desenho.</summary>
    public static bool EAncora(AcadDb.Entity e)
    {
        if (e is not AcadDb.Polyline || e.ObjectId.IsNull || e.Database == null) return false;
        string ancora = PavSessao.Aberta(e.Database)?.Dados.Diagrama?.Ancora ?? "";
        return ancora.Length > 0 && e.Handle.Value.ToString("X") == ancora;
    }

    /// <summary>Trecho da barra do diagrama (0 se a entidade nao e barra).</summary>
    public static int TrechoDaBarra(AcadDb.Entity e)
    {
        using AcadDb.ResultBuffer? rb = e.GetXDataForApplication(RegApp);
        if (rb == null) return 0;
        foreach (AcadDb.TypedValue v in rb)
            if (v.TypeCode == (short)AcadDb.DxfCode.ExtendedDataInteger32 && v.Value is int i) return i;
        return 0;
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
