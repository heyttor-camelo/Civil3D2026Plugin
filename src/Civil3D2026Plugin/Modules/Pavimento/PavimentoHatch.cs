using Autodesk.AutoCAD.Colors;

using AcColor = Autodesk.AutoCAD.Colors.Color;
using Autodesk.AutoCAD.Geometry;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>Hachura em planta de cada trecho, na cor e no padrao da solucao, num layer por solucao.</summary>
internal static class PavimentoHatch
{
    public const string RegApp = "C3D_PAVIMENTO";
    private const string Marca = "TRECHO";

    public static string LayerDe(PavConfig cfg, PavSolucao s)
    {
        string nome = (cfg.LayerHachura.Length == 0 ? "PAV-SOL" : cfg.LayerHachura) + "-" + s.Nome.Trim();
        foreach (char c in "<>/\\\":;?*|=,`")
            nome = nome.Replace(c, '_');
        return nome;
    }

    internal static void GarantirRegAppPublico(AcadDb.Transaction tr, AcadDb.Database db) => GarantirRegApp(tr, db);

    private static void GarantirRegApp(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.RegAppTable)tr.GetObject(db.RegAppTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(RegApp)) return;
        tab.UpgradeOpen();
        var r = new AcadDb.RegAppTableRecord { Name = RegApp };
        tab.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    private static readonly AcColor PorLayer = AcColor.FromColorIndex(ColorMethod.ByLayer, 256);

    private static AcadDb.LineWeight Peso(PavSolucao sol)
        => Array.IndexOf(PavSolucao.Espessuras, sol.Espessura) >= 0 ? (AcadDb.LineWeight)sol.Espessura : AcadDb.LineWeight.ByLineWeightDefault;

    /// <summary>Layer da solucao. Criado na cor e no Lineweight da solucao; se ja existe, a cor dele so muda com <paramref name="cor"/>.</summary>
    private static AcadDb.ObjectId GarantirLayer(AcadDb.Transaction tr, AcadDb.Database db, string nome, PavSolucao sol, AcColor? cor = null)
    {
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome))
        {
            AcadDb.ObjectId existente = tab[nome];
            if (cor != null)
            {
                var reg = (AcadDb.LayerTableRecord)tr.GetObject(existente, AcadDb.OpenMode.ForWrite);
                reg.Color = cor;
            }
            return existente;
        }
        tab.UpgradeOpen();
        var l = new AcadDb.LayerTableRecord { Name = nome, Color = cor ?? PavCor.De(sol), LineWeight = Peso(sol) };
        AcadDb.ObjectId id = tab.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        return id;
    }

    /// <summary>Layer da solucao (criado se faltar), para o que mais for desenhado na cor dela (barras do diagrama linear).</summary>
    internal static AcadDb.ObjectId LayerDaSolucao(AcadDb.Transaction tr, AcadDb.Database db, PavConfig cfg, PavSolucao sol)
        => GarantirLayer(tr, db, LayerDe(cfg, sol), sol);

    private static IEnumerable<AcadDb.Entity> HachurasDe(AcadDb.Database db, AcadDb.Transaction tr, PavTrecho t, AcadDb.OpenMode modo)
    {
        foreach (string h in t.Hachuras)
        {
            if (!long.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out long v)) continue;
            if (!db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) || id.IsErased) continue;
            if (tr.GetObject(id, modo, false, true) is AcadDb.Entity e) yield return e;
        }
    }

    /// <summary>ObjectIds das hachuras dos trechos (para selecionar no desenho).</summary>
    public static List<AcadDb.ObjectId> Ids(AcadDb.Database db, IEnumerable<PavTrecho> trechos)
    {
        var r = new List<AcadDb.ObjectId>();
        foreach (PavTrecho t in trechos)
            foreach (string h in t.Hachuras)
                if (long.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out long v)
                    && db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) && !id.IsErased) r.Add(id);
        return r;
    }

    /// <summary>
    /// A cor e o Lineweight da solucao sao os do LAYER dela (as hachuras sao ByLayer). Le os layers que ja existem para a
    /// solucao acompanhar o que foi mudado no Layer Properties. So leitura do desenho. Devolve true se algo mudou.
    /// </summary>
    public static bool LerCoresDosLayers(AcadDb.Database db, PavDados dados)
    {
        bool mudou = false;
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        foreach (PavSolucao sol in dados.Solucoes)
        {
            string nome = LayerDe(dados.Config, sol);
            if (!tab.Has(nome)) continue;
            var reg = (AcadDb.LayerTableRecord)tr.GetObject(tab[nome], AcadDb.OpenMode.ForRead);
            mudou |= PavCor.Por(sol, reg.Color);
            int peso = (int)reg.LineWeight;
            if (peso != sol.Espessura && Array.IndexOf(PavSolucao.Espessuras, peso) >= 0) { sol.Espessura = peso; mudou = true; }
        }
        return mudou;
    }

    /// <summary>Troca a cor da solucao: muda a cor do layer dela e deixa as hachuras ByLayer.</summary>
    public static void DefinirCor(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavSolucao sol, AcColor cor)
    {
        PavCor.Por(sol, cor);
        GarantirLayer(tr, db, LayerDe(dados.Config, sol), sol, PavCor.De(sol));
        PorLayerNasHachuras(db, tr, dados.Trechos.Where(t => t.Solucao.Equals(sol.Nome, StringComparison.CurrentCultureIgnoreCase)));
    }

    /// <summary>Troca o Lineweight da solucao: muda o do layer dela e deixa as hachuras com Lineweight ByLayer.</summary>
    public static void DefinirEspessura(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavSolucao sol, int espessura)
    {
        sol.Espessura = Array.IndexOf(PavSolucao.Espessuras, espessura) >= 0 ? espessura : -3;
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        string nome = LayerDe(dados.Config, sol);
        // layer ainda nao existe: nasce com o Lineweight no primeiro trecho da solucao
        if (tab.Has(nome)) ((AcadDb.LayerTableRecord)tr.GetObject(tab[nome], AcadDb.OpenMode.ForWrite)).LineWeight = Peso(sol);
        foreach (PavTrecho t in dados.Trechos.Where(t => t.Solucao.Equals(sol.Nome, StringComparison.CurrentCultureIgnoreCase)))
            foreach (AcadDb.Entity e in HachurasDe(db, tr, t, AcadDb.OpenMode.ForWrite))
            {
                try
                {
                    if (e.LineWeight != AcadDb.LineWeight.ByLayer) e.LineWeight = AcadDb.LineWeight.ByLayer;
                    e.RecordGraphicsModified(true);
                }
                catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura sem Lineweight ByLayer: " + ex.Message); }
            }
    }

    /// <summary>Hachuras de versoes antigas tinham a cor gravada nelas: passam a ByLayer. Devolve quantas mudaram.</summary>
    public static int PorLayerNasHachuras(AcadDb.Database db, AcadDb.Transaction tr, IEnumerable<PavTrecho> trechos)
    {
        int n = 0;
        foreach (PavTrecho t in trechos)
            foreach (AcadDb.Entity e in HachurasDe(db, tr, t, AcadDb.OpenMode.ForWrite))
            {
                try
                {
                    if (!e.Color.IsByLayer) { e.Color = PorLayer; n++; }
                    e.RecordGraphicsModified(true);
                }
                catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura não passou a ByLayer: " + ex.Message); }
            }
        return n;
    }

    /// <summary>Apaga as hachuras antigas do trecho (as que ainda existirem).</summary>
    public static void Apagar(AcadDb.Database db, AcadDb.Transaction tr, PavTrecho t)
    {
        foreach (string h in t.Hachuras)
        {
            try
            {
                if (!long.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out long v)) continue;
                if (!db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) || id.IsErased) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is AcadDb.Entity e) e.Erase();
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura antiga não apagada: " + ex.Message); }
        }
        t.Hachuras.Clear();
    }

    /// <summary>Layer das juntas das placas de concreto da solucao.</summary>
    public static string LayerJuntas(PavConfig cfg, PavSolucao s) => LayerDe(cfg, s) + "-JUNTAS";

    /// <summary>Layer das cotas e das etiquetas de junta das placas de concreto da solucao.</summary>
    public static string LayerCotas(PavConfig cfg, PavSolucao s) => LayerDe(cfg, s) + "-COTAS";

    private static AcadDb.ObjectId GarantirLayerAuxiliar(AcadDb.Transaction tr, AcadDb.Database db, string nome)
    {
        var tab = (AcadDb.LayerTable)tr.GetObject(db.LayerTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(nome)) return tab[nome];
        tab.UpgradeOpen();
        var l = new AcadDb.LayerTableRecord { Name = nome, Color = AcColor.FromColorIndex(ColorMethod.ByAci, 7) };
        AcadDb.ObjectId id = tab.Add(l);
        tr.AddNewlyCreatedDBObject(l, true);
        return id;
    }

    // entidade do trecho: ByLayer, marcada com o id do trecho e guardada na lista dele (apagada e refeita com a hachura)
    private static void Anexar(AcadDb.Database db, AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, PavTrecho t, AcadDb.Entity e, AcadDb.ObjectId layer)
    {
        e.SetDatabaseDefaults(db);
        e.LayerId = layer;
        e.Color = PorLayer;
        e.LineWeight = AcadDb.LineWeight.ByLayer;
        ms.AppendEntity(e);
        tr.AddNewlyCreatedDBObject(e, true);
        e.XData = new AcadDb.ResultBuffer(
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
            new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
        t.Hachuras.Add(e.Handle.Value.ToString("X"));
    }

    /// <summary>Dimension style e Text style proprios das cotas e etiquetas das placas (pedido do Heyvid em 22/12/2026).</summary>
    public const string EstiloCotas = "PAV-COTAS";

    /// <summary>
    /// Dimension style das cotas das placas. Criado uma vez, com as medidas das pranchas de referencia para a altura de
    /// texto da Config, e nunca mais mexido pelo plugin: a cota nao leva ajuste proprio, entao editar o estilo muda todas.
    /// </summary>
    private static AcadDb.ObjectId GarantirEstiloCotas(AcadDb.Transaction tr, AcadDb.Database db, double h, AcadDb.ObjectId texto)
    {
        var tab = (AcadDb.DimStyleTable)tr.GetObject(db.DimStyleTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(EstiloCotas)) return tab[EstiloCotas];
        double k = h / 0.30;
        tab.UpgradeOpen();
        var e = new AcadDb.DimStyleTableRecord { Name = EstiloCotas };
        AcadDb.ObjectId id = tab.Add(e);
        tr.AddNewlyCreatedDBObject(e, true);
        e.Dimscale = 1; e.Dimlfac = 1;
        e.Dimtxt = h; e.Dimasz = 0.5 * h;
        e.Dimexo = 0.35 * k; e.Dimexe = 0.20 * k; e.Dimgap = 0.25 * h;
        e.Dimdec = 2; e.Dimzin = 0; e.Dimdsep = ',';
        e.Dimtad = 1; e.Dimtih = false; e.Dimtoh = false; e.Dimtix = true;
        if (!texto.IsNull) e.Dimtxsty = texto;
        return id;
    }

    /// <summary>Text style das cotas e das etiquetas de junta; criado em Arial uma vez e nunca mais mexido.</summary>
    private static AcadDb.ObjectId GarantirTextoCotas(AcadDb.Transaction tr, AcadDb.Database db)
    {
        var tab = (AcadDb.TextStyleTable)tr.GetObject(db.TextStyleTableId, AcadDb.OpenMode.ForRead);
        if (tab.Has(EstiloCotas)) return tab[EstiloCotas];
        tab.UpgradeOpen();
        var e = new AcadDb.TextStyleTableRecord
        {
            Name = EstiloCotas, TextSize = 0, XScale = 1,
            Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Arial", false, false, 0, 34),
        };
        AcadDb.ObjectId id = tab.Add(e);
        tr.AddNewlyCreatedDBObject(e, true);
        return id;
    }

    /// <summary>
    /// Placas de concreto do trecho (pavimento rigido): contorno e juntas transversais no layer "-JUNTAS"; cotas (Dimension
    /// alinhada, medida real) e etiquetas do tipo de junta (II, IV, V em circulo) no layer "-COTAS". Cotas no Dimension
    /// style PAV-COTAS, sem ajuste proprio; etiquetas com a altura de texto desse estilo. Tudo marcado com o trecho: e
    /// apagado e refeito junto com a hachura.
    /// </summary>
    private static void DesenharPlacas(AcadDb.Database db, AcadDb.Transaction tr, AcadDb.BlockTableRecord ms, PavDados dados, PavSolucao sol,
        PavTrecho t, PlacasPed placas)
    {
        AcadDb.ObjectId juntas = GarantirLayerAuxiliar(tr, db, LayerJuntas(dados.Config, sol));
        AcadDb.ObjectId cotas = GarantirLayerAuxiliar(tr, db, LayerCotas(dados.Config, sol));
        AcadDb.ObjectId estiloTexto = GarantirTextoCotas(tr, db);
        AcadDb.ObjectId estilo = GarantirEstiloCotas(tr, db, Math.Clamp(dados.Config.TextoPlacas, 0.05, 5), estiloTexto);
        // etiquetas de junta acompanham a altura de texto do Dimension style (a da Config so vale ao criar o estilo)
        double h = Math.Clamp(dados.Config.TextoPlacas, 0.05, 5);
        try
        {
            var reg = (AcadDb.DimStyleTableRecord)tr.GetObject(estilo, AcadDb.OpenMode.ForRead);
            double escala = reg.Dimscale > 1e-9 ? reg.Dimscale : 1;
            if (reg.Dimtxt * escala > 1e-6) h = reg.Dimtxt * escala;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Dimension style das placas: " + ex.Message); }
        double k = h / 0.30;
        static Point3d P(Pt p) => new(p.X, p.Y, 0);

        foreach (List<Pt> anel in placas.Contorno)
        {
            var (loop, _) = Laco(anel);
            if (loop.Count < 4) continue;
            var pl = new AcadDb.Polyline();
            for (int i = 0; i < loop.Count - 1; i++) pl.AddVertexAt(i, loop[i], 0, 0, 0);
            pl.Closed = true;
            Anexar(db, tr, ms, t, pl, juntas);
        }
        foreach (JuntaPed j in placas.Juntas)
            Anexar(db, tr, ms, t, new AcadDb.Line(P(j.A), P(j.B)), juntas);

        foreach (CotaPed c in placas.Cotas)
        {
            try
            {
                // sem ajuste proprio: tudo vem do Dimension style PAV-COTAS, para a edicao do estilo valer em todas
                var dim = new AcadDb.AlignedDimension(P(c.A), P(c.B), P(c.Linha), "", estilo);
                Anexar(db, tr, ms, t, dim, cotas);
                // placa: a cota mostra o comprimento pelo eixo (de junta a junta em estaca), nao o do bordo curvo
                if (c.Valor > 0) dim.DimensionText = c.Valor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
                dim.RecomputeDimensionBlock(true);
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", $"Cota da placa do trecho {t.Id}: {ex.Message}"); }
        }

        foreach (EtiquetaPed e in placas.Etiquetas)
        {
            try
            {
                Anexar(db, tr, ms, t, new AcadDb.Circle(P(e.Centro), Vector3d.ZAxis, 0.32 * k), cotas);
                var txt = new AcadDb.MText
                {
                    Contents = e.Texto, TextHeight = 0.9 * h, Location = P(e.Centro),
                    Attachment = AcadDb.AttachmentPoint.MiddleCenter, Rotation = e.Direcao,
                };
                Anexar(db, tr, ms, t, txt, cotas);
                txt.TextStyleId = estiloTexto;
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", $"Etiqueta de junta do trecho {t.Id}: {ex.Message}"); }
        }
    }

    /// <summary>
    /// Redesenha a hachura do trecho e atualiza area/perimetro nele. Devolve quantas hachuras criou. Com
    /// <paramref name="pontas"/>, desenha tambem uma Line em cada ponta do trecho (estaca inicial e final), no layer da
    /// solucao, para o Osnap; elas sao apagadas e redesenhadas junto com a hachura. Com <paramref name="placas"/>
    /// (pavimento rigido), desenha o contorno, as juntas, as cotas e as etiquetas das placas no lugar das linhas das pontas.
    /// </summary>
    public static int Desenhar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavTrecho t, Regiao regiao,
        IReadOnlyList<(Pt A, Pt B)>? pontas = null, PlacasPed? placas = null)
    {
        // as hachuras que ja existem sao reaproveitadas (so o contorno muda): assim guardam o Property Set, que custa
        // 2 a 15 s para pôr numa hachura nova (AddPropertySet refaz os indices do Model Space)
        var velhas = new Queue<AcadDb.Hatch>();
        foreach (string hx in t.Hachuras)
        {
            try
            {
                if (!long.TryParse(hx, System.Globalization.NumberStyles.HexNumber, null, out long v)) continue;
                if (!db.TryGetObjectId(new AcadDb.Handle(v), out AcadDb.ObjectId id) || id.IsErased) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is not AcadDb.Entity e) continue;
                if (e is AcadDb.Hatch velha) velhas.Enqueue(velha); else e.Erase();
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura antiga não apagada: " + ex.Message); }
        }
        t.Hachuras.Clear();
        try { return DesenharPartes(db, tr, dados, t, regiao, pontas, placas, velhas); }
        finally
        {
            while (velhas.Count > 0)
            {
                try { velhas.Dequeue().Erase(); } catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Hachura antiga não apagada: " + ex.Message); }
            }
        }
    }

    private static int DesenharPartes(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, PavTrecho t, Regiao regiao,
        IReadOnlyList<(Pt A, Pt B)>? pontas, PlacasPed? placas, Queue<AcadDb.Hatch> velhas)
    {
        t.Area = regiao.Area; t.Perimetro = regiao.Perimetro();
        if (regiao.Vazia) return 0;
        PavSolucao sol = dados.Solucao(t.Solucao) ?? new PavSolucao { Nome = t.Solucao, Cor = 7 };
        GarantirRegApp(tr, db);
        AcadDb.ObjectId layer = GarantirLayer(tr, db, LayerDe(dados.Config, sol), sol);
        var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(db), AcadDb.OpenMode.ForWrite);
        var criadas = new AcadDb.ObjectIdCollection();
        int feitas = 0;
        foreach (Regiao parte in regiao.Partes())
        {
            var aneis = parte.Aneis();
            if (aneis.Count == 0 || parte.Area < 0.01) continue;
            AcadDb.Hatch h;
            bool nova = velhas.Count == 0;
            if (!nova)
            {
                h = velhas.Dequeue();
                while (h.NumberOfLoops > 0) h.RemoveLoopAt(0);
            }
            else
            {
                h = new AcadDb.Hatch();
                h.SetDatabaseDefaults(db);
                ms.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
            }
            h.LayerId = layer;
            h.Color = PorLayer;
            h.LineWeight = AcadDb.LineWeight.ByLayer;
            PavPadroes.Aplicar(h, db, sol.Padrao, sol.Escala, sol.Angulo);
            h.Associative = false;
            h.HatchStyle = AcadDb.HatchStyle.Normal;
            for (int i = 0; i < aneis.Count; i++)
            {
                // furo de area desprezivel (fiapo de emenda): com ele o Hatch.Area deixa de responder
                if (i > 0 && AreaDoAnel(aneis[i]) < 0.01) continue;
                var (loop, bulges) = Laco(aneis[i]);
                if (loop.Count < 4) continue;
                h.AppendLoop((i == 0 ? AcadDb.HatchLoopTypes.External : AcadDb.HatchLoopTypes.Default) | AcadDb.HatchLoopTypes.Polyline, loop, bulges);
            }
            h.EvaluateHatch(true);
            int pct = Math.Clamp(dados.Config.Transparencia, 0, 90);
            h.Transparency = pct > 0 ? new Transparency((byte)Math.Round(255.0 * (100 - pct) / 100.0)) : new Transparency(TransparencyMethod.ByLayer);
            h.XData = new AcadDb.ResultBuffer(
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
                new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
            feitas++;
            // so a hachura nova vai para tras; a reaproveitada numa edicao fica na ordem de desenho em que estava
            if (nova) criadas.Add(h.ObjectId);
            t.Hachuras.Add(h.Handle.Value.ToString("X"));
        }
        if (placas != null && feitas > 0)
        {
            // o contorno das placas ja tem as pontas
            pontas = null;
            try { DesenharPlacas(db, tr, ms, dados, sol, t, placas); }
            catch (System.Exception ex) { PluginLog.Erro("PAVIMENTO", $"Placas do trecho {t.Id}", ex); }
        }
        if (pontas != null && feitas > 0)
            foreach (var (a, b) in pontas)
            {
                var linha = new AcadDb.Line(new Point3d(a.X, a.Y, 0), new Point3d(b.X, b.Y, 0));
                linha.SetDatabaseDefaults(db);
                linha.LayerId = layer;
                linha.Color = PorLayer;
                linha.LineWeight = AcadDb.LineWeight.ByLayer;
                ms.AppendEntity(linha);
                tr.AddNewlyCreatedDBObject(linha, true);
                linha.XData = new AcadDb.ResultBuffer(
                    new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataRegAppName, RegApp),
                    new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataAsciiString, Marca),
                    new AcadDb.TypedValue((int)AcadDb.DxfCode.ExtendedDataInteger32, t.Id));
                t.Hachuras.Add(linha.Handle.Value.ToString("X"));
            }
        if (criadas.Count > 0)
        {
            try
            {
                var ordem = (AcadDb.DrawOrderTable)tr.GetObject(ms.DrawOrderTableId, AcadDb.OpenMode.ForWrite);
                ordem.MoveToBottom(criadas);
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Ordem de desenho: " + ex.Message); }
        }
        return feitas;
    }

    private static double AreaDoAnel(List<Pt> anel)
    {
        if (anel.Count < 3) return 0;
        // relativo ao primeiro ponto: com coordenadas UTM o produto direto perde os milimetros
        double a = 0, ox = anel[0].X, oy = anel[0].Y;
        for (int i = 0; i < anel.Count; i++)
        {
            Pt p = anel[i], q = anel[(i + 1) % anel.Count];
            a += (p.X - ox) * (q.Y - oy) - (q.X - ox) * (p.Y - oy);
        }
        return Math.Abs(a) / 2;
    }

    internal static (Point2dCollection, DoubleCollection) Laco(List<Pt> anel)
    {
        var loop = new Point2dCollection(); var bulges = new DoubleCollection();
        Pt? ant = null;
        foreach (Pt p in anel)
        {
            if (ant != null && Math.Abs(ant.Value.X - p.X) < 1e-6 && Math.Abs(ant.Value.Y - p.Y) < 1e-6) continue;
            loop.Add(new Point2d(p.X, p.Y)); bulges.Add(0);
            ant = p;
        }
        if (loop.Count >= 3) { loop.Add(loop[0]); bulges.Add(0); }
        return (loop, bulges);
    }

    /// <summary>Id do trecho gravado na hachura (0 se a entidade nao e hachura do modulo).</summary>
    public static int TrechoDe(AcadDb.Entity e)
    {
        using AcadDb.ResultBuffer? rb = e.GetXDataForApplication(RegApp);
        if (rb == null) return 0;
        foreach (AcadDb.TypedValue v in rb)
            if (v.TypeCode == (short)AcadDb.DxfCode.ExtendedDataInteger32 && v.Value is int i) return i;
        return 0;
    }
}

/// <summary>Cor da solucao (ACI ou True Color) de e para a cor do AutoCAD.</summary>
internal static class PavCor
{
    public static AcColor De(PavSolucao s)
        => s.Rgb is int v
            ? AcColor.FromRgb((byte)((v >> 16) & 255), (byte)((v >> 8) & 255), (byte)(v & 255))
            : AcColor.FromColorIndex(ColorMethod.ByAci, (short)Math.Clamp(s.Cor, 1, 255));

    /// <summary>RGB (0xRRGGBB) igual ao do indice ACI: cor inicial de solucao nova, ja em True Color.</summary>
    public static int RgbDoIndice(int aci)
    {
        System.Drawing.Color c = AcColor.FromColorIndex(ColorMethod.ByAci, (short)Math.Clamp(aci, 1, 255)).ColorValue;
        return (c.R << 16) | (c.G << 8) | c.B;
    }

    /// <summary>Grava a cor na solucao (indice quando for ACI, RGB nos outros casos). Devolve true se mudou.</summary>
    public static bool Por(PavSolucao s, AcColor c)
    {
        if (c.IsByLayer || c.IsByBlock || c.IsNone) return false;
        if (c.IsByAci)
        {
            int i = Math.Clamp((int)c.ColorIndex, 1, 255);
            if (s.Rgb == null && s.Cor == i) return false;
            s.Cor = i; s.Rgb = null;
            return true;
        }
        System.Drawing.Color v = c.ColorValue;
        int rgb = (v.R << 16) | (v.G << 8) | v.B;
        if (s.Rgb == rgb) return false;
        s.Rgb = rgb;
        return true;
    }

    /// <summary>Componentes R, G, B para desenhar a cor fora do AutoCAD (legenda, lista, janelas).</summary>
    public static (byte R, byte G, byte B) Rgb(PavSolucao s)
    {
        if (s.Rgb is int v) return ((byte)((v >> 16) & 255), (byte)((v >> 8) & 255), (byte)(v & 255));
        try
        {
            System.Drawing.Color c = AcColor.FromColorIndex(ColorMethod.ByAci, (short)Math.Clamp(s.Cor, 1, 255)).ColorValue;
            return (c.R, c.G, c.B);
        }
        catch (System.Exception) { return (200, 200, 200); }
    }
}
