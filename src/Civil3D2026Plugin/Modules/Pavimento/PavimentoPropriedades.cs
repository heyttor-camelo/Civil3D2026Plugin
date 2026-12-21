using System.Collections.Specialized;
using System.Globalization;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using AecPropData = Autodesk.Aec.PropertyData;
using AecPropDb = Autodesk.Aec.PropertyData.DatabaseServices;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Property Sets do modulo: C3D_PAVIMENTO_TRECHO nas hachuras (dados do trecho) e C3D_PAVIMENTO nos solidos das camadas.
/// O das hachuras acompanha os dados: e conferido a cada gravacao (<see cref="PavimentoStore.Gravar"/>).
/// </summary>
internal static class PavimentoPropriedades
{
    private const string Modulo = "PAVIMENTO";
    public const string DoTrecho = "C3D_PAVIMENTO_TRECHO";
    public const string DoSolido = "C3D_PAVIMENTO";

    private static readonly (string Nome, AecPropData.DataType Tipo, string Descricao)[] CamposTrecho =
    {
        ("Trecho", AecPropData.DataType.Integer, "Número do trecho no painel de pavimentação."),
        ("Solucao", AecPropData.DataType.Text, "Solução de pavimentação."),
        ("Descricao", AecPropData.DataType.Text, "Descrição da solução."),
        ("Faixa", AecPropData.DataType.Text, "Faixa ou área do trecho."),
        ("Limite", AecPropData.DataType.Text, "Faixa inteira ou Alargamento."),
        ("Estaca_inicial", AecPropData.DataType.Text, "Estaca inicial do trecho."),
        ("Estaca_final", AecPropData.DataType.Text, "Estaca final do trecho."),
        ("Extensao_m", AecPropData.DataType.Real, "Diferença entre as estacas do trecho."),
        ("Camadas", AecPropData.DataType.Text, "Camadas da solução, na ordem da lista, com a espessura em centímetros."),
        ("Espessura_cm", AecPropData.DataType.Real, "Soma das camadas aplicadas (sem fresagem e remoção), em centímetros."),
        ("Area_m2", AecPropData.DataType.Real, "Área da hachura em planta."),
        ("Volume_m3", AecPropData.DataType.Real, "Área da hachura x espessura das camadas aplicadas."),
    };

    private static readonly (string Nome, AecPropData.DataType Tipo, string Descricao)[] CamposSolido =
    {
        ("Trecho", AecPropData.DataType.Integer, "Número do trecho no painel de pavimentação."),
        ("Solucao", AecPropData.DataType.Text, "Solução de pavimentação."),
        ("Descricao", AecPropData.DataType.Text, "Descrição da solução."),
        ("Faixa", AecPropData.DataType.Text, "Faixa ou área do trecho."),
        ("Limite", AecPropData.DataType.Text, "Faixa inteira ou Alargamento."),
        ("Estaca_inicial", AecPropData.DataType.Text, "Estaca inicial do trecho."),
        ("Estaca_final", AecPropData.DataType.Text, "Estaca final do trecho."),
        ("Camada", AecPropData.DataType.Text, "Material da camada."),
        ("Ordem", AecPropData.DataType.Integer, "Posição da camada, de cima para baixo."),
        ("Espessura_cm", AecPropData.DataType.Real, "Espessura da camada, em centímetros."),
        ("Profundidade_topo_cm", AecPropData.DataType.Real, "Distância do topo do pavimento ao topo da camada, em centímetros."),
        ("Area_m2", AecPropData.DataType.Real, "Área do trecho em planta."),
        ("Volume_m3", AecPropData.DataType.Real, "Volume do sólido."),
    };

    public static AcadDb.ObjectId DefinicaoSolido(AcadDb.Transaction tr, AcadDb.Database db)
        => Garantir(tr, db, DoSolido, "Camada de pavimento gerada pelo painel de pavimentação por faixas (Civil3D2026Plugin).", typeof(AcadDb.Solid3d), CamposSolido);

    private static AcadDb.ObjectId Garantir(AcadDb.Transaction tr, AcadDb.Database db, string conjunto, string texto, Type objeto,
        (string Nome, AecPropData.DataType Tipo, string Descricao)[] campos)
    {
        var dic = new AecPropDb.DictionaryPropertySetDefinitions(db);
        AecPropDb.PropertySetDefinition def;
        void Completar()
        {
            var tem = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (AecPropDb.PropertyDefinition p in def.Definitions) tem.Add(p.Name);
            var faltam = campos.Where(c => !tem.Contains(c.Nome)).ToList();
            if (faltam.Count > 0 && !def.IsWriteEnabled) def.UpgradeOpen();
            foreach ((string nome, AecPropData.DataType tipo, string descricao) in faltam)
            {
                var p = new AecPropDb.PropertyDefinition();
                p.SetToStandard(db);
                p.SubSetDatabaseDefaults(db);
                p.Name = nome; p.Description = descricao; p.DataType = tipo; p.IsVisible = true;
                def.Definitions.Add(p);
            }
        }
        if (dic.Has(conjunto, tr))
        {
            AcadDb.ObjectId id = dic.GetAt(conjunto);
            def = (AecPropDb.PropertySetDefinition)tr.GetObject(id, AcadDb.OpenMode.ForRead, false);
            Completar();
            return id;
        }
        def = new AecPropDb.PropertySetDefinition();
        def.SetToStandard(db);
        def.SubSetDatabaseDefaults(db);
        def.Description = texto;
        def.SetAppliesToFilter(new StringCollection { RXObject.GetClass(objeto).Name }, false);
        Completar();   // os campos entram antes de registrar a definicao
        dic.AddNewRecord(conjunto, def);
        tr.AddNewlyCreatedDBObject(def, true);
        return def.ObjectId;
    }

    private static AecPropDb.PropertySet? Conjunto(AcadDb.Transaction tr, AcadDb.Entity e, AcadDb.ObjectId definicao)
    {
        // procura na lista: GetPropertySet dispara excecao quando o objeto nao tem o conjunto
        foreach (AcadDb.ObjectId id in AecPropDb.PropertyDataServices.GetPropertySets(e))
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is AecPropDb.PropertySet ps && ps.PropertySetDefinition == definicao) return ps;
        return null;
    }

    private static void Preencher(AecPropDb.PropertySet ps, Dictionary<string, object> valores)
    {
        foreach ((string nome, object valor) in valores)
        {
            int i = ps.PropertyNameToId(nome);
            if (Igual(ps.GetAt(i), valor)) continue;
            if (!ps.IsWriteEnabled) ps.UpgradeOpen();
            ps.SetAt(i, valor);
        }
    }

    private static bool Igual(object? a, object b) => a switch
    {
        null => false,
        double d => Math.Abs(d - Convert.ToDouble(b, CultureInfo.InvariantCulture)) < 1e-9,
        _ => a.Equals(b),
    };

    private static Dictionary<string, object> Comuns(PavTrecho t, PavSolucao sol) => new()
    {
        ["Trecho"] = t.Id, ["Solucao"] = sol.Nome, ["Descricao"] = sol.Descricao ?? "", ["Faixa"] = t.AlvoTexto,
        ["Limite"] = t.Modo == PavTrecho.Fatia ? "Alargamento" : "Faixa inteira",
        ["Estaca_inicial"] = Estaca.Texto(t.Inicio), ["Estaca_final"] = Estaca.Texto(t.Fim),
    };

    public const string DoDiagrama = "C3D_PAVIMENTO_DIAGRAMA";

    /// <summary>Property Set das barras do diagrama linear: os mesmos campos da hachura, com a area do trecho inteiro.</summary>
    public static AcadDb.ObjectId DefinicaoDiagrama(AcadDb.Transaction tr, AcadDb.Database db)
        => Garantir(tr, db, DoDiagrama, "Barra do diagrama linear do pavimento: dados do trecho (Civil3D2026Plugin).", typeof(AcadDb.Hatch), CamposDiagrama);

    private static readonly (string Nome, AecPropData.DataType Tipo, string Descricao)[] CamposDiagrama = CamposTrecho.Select(c => c.Nome switch
    {
        "Area_m2" => (c.Nome, c.Tipo, "Área do trecho em planta."),
        "Volume_m3" => (c.Nome, c.Tipo, "Área do trecho x espessura das camadas aplicadas."),
        _ => c,
    }).ToArray();

    public static void NaBarra(AcadDb.Transaction tr, AcadDb.Entity e, AcadDb.ObjectId definicao, PavTrecho t, PavSolucao sol)
    {
        AecPropDb.PropertyDataServices.AddPropertySet(e, definicao);
        if (Conjunto(tr, e, definicao) is not { } ps) return;
        double esp = PavimentoSolidos.CamadasSolidas(sol).Sum(c => c.Espessura);
        Dictionary<string, object> v = Comuns(t, sol);
        v["Extensao_m"] = Math.Round(t.Fim - t.Inicio, 2);
        v["Camadas"] = PavCamada.Resumo(sol.ListaCamadas());
        v["Espessura_cm"] = esp;
        v["Area_m2"] = Math.Round(t.Area, 2);
        v["Volume_m3"] = Math.Round(t.Area * esp / 100.0, 3);
        Preencher(ps, v);
    }

    public static void NoSolido(AcadDb.Transaction tr, AcadDb.Entity e, AcadDb.ObjectId definicao, PavTrecho t, PavSolucao sol, PavCamada cam,
        int ordem, double acima, double volume)
    {
        AecPropDb.PropertyDataServices.AddPropertySet(e, definicao);
        if (Conjunto(tr, e, definicao) is not { } ps) return;
        Dictionary<string, object> v = Comuns(t, sol);
        v["Camada"] = cam.Material; v["Ordem"] = ordem; v["Espessura_cm"] = cam.Espessura; v["Profundidade_topo_cm"] = Math.Round(acima * 100.0, 2);
        v["Area_m2"] = Math.Round(t.Area, 2); v["Volume_m3"] = Math.Round(volume, 3);
        Preencher(ps, v);
    }

    /// <summary>
    /// Poe o Property Set nas hachuras que ainda nao tem e acerta o que mudou nas outras (solucao, camadas, estacas...).
    /// A hachura e refeita quando o contorno muda, entao a area so e lida ao colocar o conjunto. Falha aqui nao impede gravar.
    /// </summary>
    public static void Atualizar(AcadDb.Database db, AcadDb.Transaction tr, PavDados dados, IReadOnlyCollection<int>? soEstes = null)
    {
        if (dados.Trechos.Count == 0) return;
        var rel = System.Diagnostics.Stopwatch.StartNew();
        long tGet = 0, tAdd = 0, tPre = 0; int nh = 0;
        AcadDb.ObjectId definicao;
        try { definicao = Garantir(tr, db, DoTrecho, "Trecho com solução de pavimentação por faixas (Civil3D2026Plugin).", typeof(AcadDb.Hatch), CamposTrecho); }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Property Set das hachuras não criado: " + ex.Message); return; }
        long tDef = rel.ElapsedMilliseconds;
        foreach (PavTrecho t in dados.Trechos)
        {
            if (soEstes != null && !soEstes.Contains(t.Id)) continue;
            PavSolucao sol = dados.Solucao(t.Solucao) ?? new PavSolucao { Nome = t.Solucao };
            Dictionary<string, object>? valores = null;
            double esp = 0;
            // quantas hachuras o trecho tem (a lista tambem guarda as linhas das pontas): com uma so, a area e a do trecho e
            // o Hatch.Area (lento, 2 s numa hachura grande) nao e lido
            int partes = 0;
            foreach (string h in t.Hachuras)
                if (long.TryParse(h, NumberStyles.HexNumber, null, out long hn) && db.TryGetObjectId(new AcadDb.Handle(hn), out AcadDb.ObjectId hid)
                    && !hid.IsErased && hid.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(AcadDb.Hatch)))) partes++;
            foreach (string h in t.Hachuras)
            {
                try
                {
                    if (!long.TryParse(h, NumberStyles.HexNumber, null, out long n)) continue;
                    if (!db.TryGetObjectId(new AcadDb.Handle(n), out AcadDb.ObjectId id) || id.IsErased) continue;
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is not AcadDb.Hatch hatch) continue;
                    if (valores == null)
                    {
                        esp = PavimentoSolidos.CamadasSolidas(sol).Sum(c => c.Espessura);
                        valores = Comuns(t, sol);
                        valores["Extensao_m"] = Math.Round(t.Fim - t.Inicio, 2);
                        valores["Camadas"] = PavCamada.Resumo(sol.ListaCamadas());
                        valores["Espessura_cm"] = esp;
                    }
                    nh++; long a0 = rel.ElapsedMilliseconds;
                    AecPropDb.PropertySet? ps = Conjunto(tr, hatch, definicao);
                    tGet += rel.ElapsedMilliseconds - a0; a0 = rel.ElapsedMilliseconds;
                    double area;
                    if (ps == null)
                    {
                        area = t.Area;   // um trecho de uma hachura so: a area dele
                        if (partes > 1) { try { if (hatch.Area > 0) area = hatch.Area; } catch (System.Exception) { } }
                        area = Math.Round(area, 2);
                        // hachura em layer travado tambem recebe
                        if (tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true) is not AcadDb.Hatch escrita) continue;
                        AecPropDb.PropertyDataServices.AddPropertySet(escrita, definicao);
                        ps = Conjunto(tr, escrita, definicao);
                        if (ps == null) continue;
                    }
                    else if (soEstes != null)
                    {
                        // trecho editado: a hachura foi reaproveitada com contorno novo
                        area = t.Area;
                        if (partes > 1) { try { if (hatch.Area > 0) area = hatch.Area; } catch (System.Exception) { } }
                        area = Math.Round(area, 2);
                    }
                    else area = Convert.ToDouble(ps.GetAt(ps.PropertyNameToId("Area_m2")), CultureInfo.InvariantCulture);
                    tAdd += rel.ElapsedMilliseconds - a0; a0 = rel.ElapsedMilliseconds;
                    valores["Area_m2"] = area;
                    valores["Volume_m3"] = Math.Round(area * esp / 100.0, 3);
                    Preencher(ps, valores);
                    tPre += rel.ElapsedMilliseconds - a0;
                }
                catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Property Set da hachura do trecho {t.Id}: {ex.Message}"); }
            }
        }
        PluginLog.Diag(Modulo, $"Property Set: definicao {tDef} ms, {nh} hachuras, ler {tGet} ms, criar {tAdd} ms, preencher {tPre} ms, total {rel.ElapsedMilliseconds} ms");
    }
}
