using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Civil.ApplicationServices;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Estado do modulo para um desenho aberto: dados gravados no DWG, ultima leitura da geometria e o modelo de faixas.
/// A leitura do desenho (segundos) fica em memoria ate o usuario mandar reler.
/// </summary>
internal sealed class PavSessao
{
    private const string Modulo = "PAVIMENTO";
    private static readonly Dictionary<Document, PavSessao> Sessoes = new();
    private static bool _ligado;

    public Document Doc { get; }
    public PavDados Dados { get; private set; }
    public PavLeitura? Leitura { get; private set; }
    public ModeloPavimento? Modelo { get; private set; }
    /// <summary>Solucao e limite usados no proximo trecho (lembrados enquanto o desenho esta aberto).</summary>
    public string SolucaoAtual { get; set; } = "";
    public string ModoAtual { get; set; } = PavTrecho.Inteira;
    /// <summary>Trecho novo com Largura cheia (opcao Cheia do C3DPAVTRECHO).</summary>
    public bool CheiaAtual { get; set; }

    /// <summary>Avisa o painel de que os dados ou o modelo mudaram.</summary>
    public static event Action? Mudou;
    public static void Avisar()
    {
        try { Mudou?.Invoke(); }
        catch (System.Exception ex) { PluginLog.Erro(Modulo, "Painel: falha ao atualizar", ex); }
    }

    private PavSessao(Document doc)
    {
        Doc = doc;
        Dados = PavimentoStore.Ler(doc.Database);
        // U / REDO mudam o que esta gravado no DWG: a copia em memoria acompanha
        doc.CommandEnded += (_, e) =>
        {
            string c = e.GlobalCommandName.ToUpperInvariant();
            if (c != "U" && c != "UNDO" && c != "REDO" && c != "MREDO") return;
            try { RelerDados(); }
            catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Releitura depois de desfazer: " + ex.Message); }
            Avisar();
        };
    }

    public static PavSessao De(Document doc)
    {
        if (!_ligado)
        {
            _ligado = true;
            AcApp.DocumentManager.DocumentToBeDestroyed += (_, e) => Sessoes.Remove(e.Document);
        }
        if (!Sessoes.TryGetValue(doc, out PavSessao? s))
        {
            s = new PavSessao(doc);
            Sessoes[doc] = s;
            PavimentoTracking.Ligar(doc);
        }
        return s;
    }

    /// <summary>Sessao ja aberta do desenho (nao cria); null se o modulo ainda nao foi usado nele.</summary>
    public static PavSessao? Aberta(Document? doc) => doc != null && Sessoes.TryGetValue(doc, out PavSessao? s) ? s : null;

    public static PavSessao? Aberta(AcadDb.Database db)
    {
        foreach (PavSessao s in Sessoes.Values)
        {
            try { if (s.Doc.Database == db) return s; }
            catch (System.Exception) { /* documento fechando */ }
        }
        return null;
    }

    /// <summary>Le de novo o que esta gravado no DWG (depois de um U, por exemplo).</summary>
    public void RelerDados()
    {
        Dados = PavimentoStore.Ler(Doc.Database);
        if (Leitura == null) return;
        // U de uma divisa manual ou do Prolongar faixas: as linhas PAV-DIVISA/PAV-BORDO mudaram, a leitura tem de ser refeita
        if (AssinaturaManuais() != _manuais) { Montar(true); return; }
        MontarModelo();
    }

    private string? _manuais;

    /// <summary>Handles das linhas de apoio (PAV-DIVISA, PAV-BORDO) no Model space: muda quando uma e criada ou desfeita.</summary>
    private string AssinaturaManuais()
    {
        var sb = new System.Text.StringBuilder();
        try
        {
            using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartOpenCloseTransaction();
            var ms = (AcadDb.BlockTableRecord)tr.GetObject(AcadDb.SymbolUtilityServices.GetBlockModelSpaceId(Doc.Database), AcadDb.OpenMode.ForRead);
            foreach (AcadDb.ObjectId id in ms)
            {
                if (!id.ObjectClass.IsDerivedFrom(Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(AcadDb.Curve)))) continue;
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is AcadDb.Entity e
                    && (e.Layer.Equals(PavConfig.LayerDivisaManual, StringComparison.OrdinalIgnoreCase) || e.Layer.Equals(PavConfig.LayerBordoManual, StringComparison.OrdinalIgnoreCase)))
                    sb.Append(id.Handle.ToString()).Append(';');
            }
            tr.Commit();
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Linhas de apoio: " + ex.Message); }
        return sb.ToString();
    }

    /// <summary>
    /// Zera o que o modulo guarda deste desenho (C3DPAVZERAR), dentro da transacao dada. Sempre: Corridor, Alignment, codes
    /// e layers voltam ao padrao e a leitura e descartada. Com <paramref name="tudo"/>: apaga tambem os trechos com as
    /// hachuras e os solidos, o diagrama linear, os textos das faixas, a legenda, a numeracao das faixas e as unioes de
    /// area. As solucoes (nome, cor, camadas) ficam. Devolve quantos trechos apagou.
    /// </summary>
    public int Zerar(AcadDb.Transaction tr, bool tudo)
    {
        AcadDb.Database db = Doc.Database;
        int n = 0;
        if (tudo)
        {
            foreach (PavTrecho t in Dados.Trechos)
            {
                try { PavimentoHatch.Apagar(db, tr, t); PavimentoSolidos.Apagar(db, tr, t); }
                catch (System.Exception ex) { PluginLog.Aviso(Modulo, $"Zerar: trecho {t.Id}: {ex.Message}"); }
                n++;
            }
            Dados.Trechos.Clear();
            Dados.Numeros.Clear();
            Dados.Unioes.Clear();
            Dados.Juncoes.Clear();
            Dados.ProximoId = 1;
            PavimentoDiagramaDwg.Apagar(db, tr, Dados);
            PavimentoAnotacoes.ApagarRotulos(db, tr, Dados);
            PavimentoAnotacoes.ApagarLegenda(db, tr, Dados);
        }
        PavConfig antiga = Dados.Config;
        // a aparencia das hachuras nao e do viario: fica
        Dados.Config = new PavConfig { LayerHachura = antiga.LayerHachura, Transparencia = antiga.Transparencia, TextoPlacas = antiga.TextoPlacas, PrefixoFaixa = antiga.PrefixoFaixa };
        Leitura = null; Modelo = null;
        _regioes.Clear();
        PavimentoStore.Gravar(db, tr, Dados);
        return n;
    }

    public PavSolucao? Solucao()
        => Dados.Solucao(SolucaoAtual) ?? Dados.Solucoes.FirstOrDefault();

    /// <summary>Preenche Corridor e Alignment quando ainda nao foram escolhidos e o desenho so deixa uma opcao razoavel.</summary>
    public bool SugerirConfig()
    {
        PavConfig cfg = Dados.Config;
        bool mudou = false;
        try
        {
            AcadDb.Database db = Doc.Database;
            using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            CivilDocument civil = CivilDocument.GetCivilDocument(db);
            CivilDb.Corridor? corredor = null;
            var corredores = new List<CivilDb.Corridor>();
            foreach (AcadDb.ObjectId id in civil.CorridorCollection)
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Corridor c) corredores.Add(c);
            if (cfg.Corridor.Length == 0 && cfg.Corridors.Count > 0) cfg.Corridor = cfg.Corridors[0];
            // sem Corridor de proposito (pavimento pelas polylines de bordo): nao sugere um
            if (cfg.Corridor.Length == 0 && !cfg.SemCorridor)
            {
                // um so, ou um so que nao e data shortcut (o do proprio desenho)
                static bool Ref(CivilDb.Corridor c) { try { return c.IsReferenceObject; } catch (System.Exception) { return false; } }
                var proprios = corredores.Where(c => !Ref(c)).ToList();
                CivilDb.Corridor? unico = corredores.Count == 1 ? corredores[0] : proprios.Count == 1 ? proprios[0] : null;
                if (unico != null) { cfg.Corridor = unico.Name; mudou = true; }
            }
            corredor = corredores.FirstOrDefault(c => c.Name.Equals(cfg.Corridor, StringComparison.CurrentCultureIgnoreCase));

            if (cfg.Alignment.Length == 0)
            {
                string? nome = null;
                if (corredor != null)
                    foreach (CivilDb.Baseline b in corredor.Baselines)
                    {
                        try
                        {
                            AcadDb.ObjectId alId = b.AlignmentId;
                            if (alId.IsNull || tr.GetObject(alId, AcadDb.OpenMode.ForRead) is not CivilDb.Alignment al) continue;
                            // pista em Offset Alignment: o eixo de referencia e o Alignment pai (o do centro)
                            if (al.IsOffsetAlignment
                                && tr.GetObject(al.OffsetAlignmentInfo.ParentAlignmentId, AcadDb.OpenMode.ForRead) is CivilDb.Alignment pai)
                                nome = pai.Name;
                            else nome ??= al.Name;
                            if (al.IsOffsetAlignment) break;
                        }
                        catch (System.Exception) { /* baseline por feature line: sem Alignment */ }
                    }
                if (nome == null)
                {
                    var ids = civil.GetAlignmentIds();
                    if (ids.Count == 1 && tr.GetObject(ids[0], AcadDb.OpenMode.ForRead) is CivilDb.Alignment unico) nome = unico.Name;
                }
                if (nome != null) { cfg.Alignment = nome; mudou = true; }
            }
        }
        catch (System.Exception ex) { PluginLog.Aviso(Modulo, "Sugestão de configuração: " + ex.Message); }
        return mudou;
    }

    /// <summary>Ha Alignment e de onde tirar o pavimento: Corridor ou, sem ele, polylines de bordo.</summary>
    public bool Configurado => Dados.Config.Alignment.Length > 0 && (Dados.Config.ListaCorridors().Count > 0 || Dados.Config.SemCorridor);

    /// <summary>Le o desenho (se pedido ou ainda nao lido) e monta as faixas. Devolve false se nao deu para montar.</summary>
    public bool Montar(bool reler)
    {
        if (reler || Leitura == null)
        {
            Leitura = null; Modelo = null;
            Leitura = PavimentoReader.Ler(Doc.Database, Dados.Config);
            _manuais = AssinaturaManuais();
        }
        return MontarModelo();
    }

    private readonly Dictionary<int, (string Assinatura, Regiao? Regiao)> _regioes = new();

    /// <summary>Regiao do trecho no modelo atual, guardada ate o trecho ou o modelo mudar (visor, highlight, selecao).</summary>
    public Regiao? RegiaoEmCache(PavTrecho t)
    {
        if (Modelo == null) return null;
        string a = FormattableString.Invariant($"{t.Faixa}|{t.AreaEstaca:R}|{t.AreaAfast:R}|{t.Inicio:R}|{t.Fim:R}|{t.Modo}");
        // o trecho de faixa inteira depende dos trechos de Alargamento no mesmo lugar
        foreach (PavTrecho o in Prevalecem(t))
            a += FormattableString.Invariant($"/{o.Id}|{o.Faixa}|{o.AreaEstaca:R}|{o.AreaAfast:R}|{o.Inicio:R}|{o.Fim:R}");
        if (_regioes.TryGetValue(t.Id, out var c) && c.Assinatura == a) return c.Regiao;
        Regiao? r = RegiaoDoTrecho(t);
        _regioes[t.Id] = (a, r);
        return r;
    }

    public bool MontarModelo()
    {
        Modelo = null;
        _regioes.Clear();
        if (Leitura == null || Leitura.Entrada.Eixo.Count < 2 || (Leitura.Entrada.Quads.Count == 0 && Leitura.Entrada.Bordos.Count == 0)) return false;
        try
        {
            using (PluginLog.Medir(Modulo, "Montagem das faixas"))
            {
                PavConfig cfg = Dados.Config;
                EntradaPavimento e = Leitura.Entrada;
                e.Numeros = Dados.Numeros;
                e.Unioes = Dados.Unioes;
                e.Juncoes = Dados.Juncoes;
                OpcoesModelo Opcoes() => new()
                {
                    ToleranciaVao = cfg.ToleranciaVao,
                    LarguraMinFaixa = cfg.LarguraMinFaixa,
                    DivisaMin = cfg.DivisaMin,
                    LarguraSarjetaExistente = Math.Clamp(cfg.LarguraSarjeta, 0, 1.5),
                };
                Modelo = ModeloPavimento.MontarSeguro(e, Opcoes(), out System.Exception? erro);
                if (erro != null) PluginLog.Erro(Modulo, "Montagem das faixas falhou com uma linha do PAV-DIVISA; montada sem ela (ver Pendências)", erro);
                SeguirFaixas(Modelo, () =>
                {
                    // faixas como eram ate a 2.190.1 (a ligacao de vao de divisa valia como linha desenhada)
                    OpcoesModelo antigas = Opcoes();
                    antigas.LigacaoPertoDoBordo = 0;
                    return ModeloPavimento.Montar(e, antigas);
                });
            }
            PluginLog.Info(Modulo, $"Modelo: {Modelo.NumerosDeFaixa.Count} faixas, {Modelo.Areas.Count} áreas à parte, " +
                $"{Modelo.Pendencias.Count} pendências, pavimento {Modelo.Pavimento.Area:0} m2");
            return true;
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, "Falha ao montar as faixas", ex);
            Modelo = null;
            return false;
        }
    }

    /// <summary>
    /// Mantem cada trecho na faixa em que foi lancado quando a numeracao muda (C3DPAVNUMERAR, regra nova do modulo): o
    /// trecho guarda um ponto no meio da faixa e passa para o numero da faixa que esta nesse ponto. Trecho de desenho antigo,
    /// sem o ponto, ganha o dele com as faixas montadas como eram (<paramref name="comoAntes"/>).
    /// </summary>
    private void SeguirFaixas(ModeloPavimento m, Func<ModeloPavimento> comoAntes)
    {
        List<PavTrecho> deFaixa = Dados.Trechos.Where(t => !t.DeArea).ToList();
        if (deFaixa.Count == 0) return;
        List<PavTrecho> semPonto = deFaixa.Where(t => t.RefEstaca == null || t.RefAfast == null).ToList();
        if (semPonto.Count > 0)
        {
            try
            {
                ModeloPavimento antes = comoAntes();
                foreach (PavTrecho t in semPonto)
                    if (antes.ReferenciaDaFaixa(t.Faixa, t.Inicio, t.Fim) is EstAf r) { t.RefEstaca = r.Estaca; t.RefAfast = r.Afast; }
            }
            catch (System.Exception ex) { PluginLog.Erro(Modulo, "Ponto de referência dos trechos antigos", ex); }
        }
        var mudaram = new List<string>();
        foreach (PavTrecho t in deFaixa)
        {
            if (t.RefEstaca is double s && t.RefAfast is double o && m.FaixaEm(s, o)?.Numero is int n && n > 0 && n != t.Faixa)
            {
                mudaram.Add($"{t.Id}: {t.Faixa} -> {n}");
                Trocas.RemoveAll(x => x.Id == t.Id);
                Trocas.Add((t.Id, t.Faixa, n));
                t.Faixa = n;
            }
            Referenciar(t);
        }
        if (mudaram.Count > 0) PluginLog.Info(Modulo, "Trechos que acompanharam a renumeração da faixa (trecho: faixa antiga -> nova): " + string.Join("; ", mudaram));
    }

    /// <summary>
    /// Trechos que passaram para outro numero de faixa ao montar o modelo e ainda nao foram avisados na linha de comando
    /// (<see cref="PavimentoCommands.AvisarTrocas"/>).
    /// </summary>
    public List<(int Id, int De, int Para)> Trocas { get; } = new();

    /// <summary>Atualiza o ponto de referencia do trecho de faixa (chamado sempre que o trecho e desenhado).</summary>
    public void Referenciar(PavTrecho t)
    {
        if (t.DeArea || Modelo?.ReferenciaDaFaixa(t.Faixa, t.Inicio, t.Fim) is not EstAf r) return;
        t.RefEstaca = r.Estaca; t.RefAfast = r.Afast;
    }

    /// <summary>
    /// Area (regiao) de um trecho no modelo atual; null quando a faixa ou a area nao existe mais. O Alargamento prevalece:
    /// de um trecho de faixa (ou area) inteira sai o que os trechos de Alargamento cobrem no mesmo lugar. Trecho com Largura
    /// cheia prevalece sobre todos os outros (Alargamento inclusive) e fica com a regiao inteira dele; entre dois de Largura
    /// cheia, vale o mais recente (Id maior).
    /// </summary>
    public Regiao? RegiaoDoTrecho(PavTrecho t)
    {
        Regiao? r = RegiaoBase(t);
        ModeloPavimento? m = Modelo;
        if (m == null || r == null || r.Vazia) return r;
        var cima = new List<Regiao>();
        if (!t.LarguraCheia && t.Modo != PavTrecho.Fatia)
            foreach (PavTrecho o in Prevalecem(t))
                if (RegiaoBase(o) is Regiao x && !x.Vazia) cima.Add(x);
        foreach (PavTrecho o in Cheios(t))
            if (RegiaoBase(o) is Regiao x && !x.Vazia) cima.Add(x);
        return cima.Count == 0 ? r : m.Menos(r, cima);
    }

    /// <summary>
    /// Trechos de Largura cheia que tiram area do trecho dado (no mesmo lugar; com Largura cheia, so os mais recentes). Trecho
    /// ainda sem Id (sendo criado) e o mais recente de todos.
    /// </summary>
    private List<PavTrecho> Cheios(PavTrecho t)
        => Dados.Trechos.Where(o => o.LarguraCheia && o.Id != t.Id && (!t.LarguraCheia || (t.Id > 0 && o.Id > t.Id)) && MesmoLugar(o, t)).ToList();

    /// <summary>
    /// Trechos de Largura cheia que se cruzam (o mais recente ganha): vao para Pendencias, no meio do pedaco comum.
    /// </summary>
    public List<Pendencia> ConflitosDeLarguraCheia()
    {
        var r = new List<Pendencia>();
        ModeloPavimento? m = Modelo;
        if (m == null) return r;
        var cheios = Dados.Trechos.Where(t => t.LarguraCheia).OrderBy(t => t.Id).ToList();
        for (int i = 0; i < cheios.Count; i++)
            for (int j = i + 1; j < cheios.Count; j++)
            {
                PavTrecho a = cheios[i], b = cheios[j];
                if (!MesmoLugar(a, b) || RegiaoBase(a) is not Regiao ra || RegiaoBase(b) is not Regiao rb || !m.Sobrepoe(ra, rb)) continue;
                double de = Math.Max(a.Inicio, b.Inicio), ate = Math.Min(a.Fim, b.Fim);
                double af = m.Eixo.Projetar(rb.PontoInterno()).Afast;
                r.Add(new Pendencia("Trecho", de, ate, af,
                    $"Trechos {a.Id} ({a.Solucao}) e {b.Id} ({b.Solucao}) com Largura cheia se cruzam: vale o {b.Id}, mais recente."));
            }
        return r;
    }

    /// <summary>
    /// Placas de concreto do trecho (juntas, cotas e etiquetas), quando a solucao dele e de pavimento rigido (Placa &gt; 0).
    /// O lado externo (das cotas) e o do bordo do pavimento; entre duas divisas, o mais longe do eixo.
    /// </summary>
    public PlacasPed? PlacasDoTrecho(PavTrecho t, Regiao? regiao)
    {
        ModeloPavimento? m = Modelo;
        if (m == null || regiao == null || regiao.Vazia) return null;
        double placa = Dados.Solucao(t.Solucao)?.PlacaM ?? 0;
        if (placa < 0.1) return null;
        int lado = 0;
        if (!t.DeArea)
        {
            double meio = 0.5 * (t.Inicio + t.Fim);
            Tira? tira = m.Faixas.FirstOrDefault(f => f.Numero == t.Faixa && f.Cobre(meio)) ?? m.Faixas.FirstOrDefault(f => f.Numero == t.Faixa);
            bool esq = tira?.Esq?.Tipo == Cadeia.Guia, dir = tira?.Dir?.Tipo == Cadeia.Guia;
            if (esq != dir) lado = dir ? 1 : -1;
        }
        // as distancias das pranchas de referencia valem para texto de 0,30 m: acompanham a altura do texto
        double k = Math.Clamp(Dados.Config.TextoPlacas, 0.05, 5) / 0.30;
        try
        {
            // sentido proprio: as placas seguem a direcao escolhida (eixo reto nela, estaca = distancia)
            SentidoArea? sen = t.SentidoDe();
            EixoRef eixo = sen is SentidoArea sa ? sa.ComoEixo(Math.Min(t.DistIni, t.DistFim) - 50, Math.Max(t.DistIni, t.DistFim) + 50) : m.Eixo;
            double p1 = sen != null ? Math.Min(t.DistIni, t.DistFim) : t.Inicio, p2 = sen != null ? Math.Max(t.DistIni, t.DistFim) : t.Fim;
            return PlacasPed.Calcular(eixo, regiao, p1, p2, new OpcoesPlacas
            {
                Placa = placa, LadoExterno = lado,
                DistCota = 0.55 * k, DistLargura = 0.60 * k, DistEtiqueta = 0.60 * k, DistEtiquetaExterna = 1.50 * k,
            });
        }
        catch (System.Exception ex)
        {
            PluginLog.Erro(Modulo, $"Placas do trecho {t.Id}", ex);
            return null;
        }
    }

    /// <summary>Linhas das pontas do trecho (Osnap): nas estacas, ou nas distancias do sentido proprio da area.</summary>
    public List<(Pt A, Pt B)>? PontasDoTrecho(PavTrecho t, Regiao reg)
        => t.SentidoDe() is SentidoArea sen ? Modelo?.Pontas(reg, t.DistIni, t.DistFim, sen.Medir) : Modelo?.Pontas(reg, t.Inicio, t.Fim);

    private static bool MesmoLugar(PavTrecho a, PavTrecho b) => a.Inicio < b.Fim - 0.01 && a.Fim > b.Inicio + 0.01;

    /// <summary>Trechos de Alargamento que podem tirar area do trecho dado (mesmas estacas).</summary>
    private List<PavTrecho> Prevalecem(PavTrecho t) => t.Modo == PavTrecho.Fatia
        ? new List<PavTrecho>()
        : Dados.Trechos.Where(o => o.Id != t.Id && o.Modo == PavTrecho.Fatia && MesmoLugar(o, t)).ToList();

    /// <summary>
    /// Trechos de faixa inteira que perdem (ou ganham de volta) area por causa dos trechos de Alargamento dados: tem de ser
    /// redesenhados quando um deles e criado, alterado ou apagado.
    /// </summary>
    public List<PavTrecho> Dependentes(IEnumerable<PavTrecho> alargamentos)
    {
        var r = new List<PavTrecho>();
        ModeloPavimento? m = Modelo;
        if (m == null) return r;
        var dados = alargamentos.ToList();
        // Largura cheia: tira area de qualquer trecho no mesmo lugar (ligar, desligar ou mover redesenha os vizinhos)
        foreach (PavTrecho f in dados.Where(f => f.LarguraCheia))
        {
            if (RegiaoBase(f) is not Regiao rf || rf.Vazia) continue;
            foreach (PavTrecho o in Dados.Trechos)
            {
                if (dados.Contains(o) || r.Contains(o) || !MesmoLugar(o, f)) continue;
                if (RegiaoBase(o) is Regiao ro && m.Sobrepoe(ro, rf)) r.Add(o);
            }
        }
        foreach (PavTrecho f in dados.Where(f => f.Modo == PavTrecho.Fatia))
        {
            if (RegiaoBase(f) is not Regiao rf || rf.Vazia) continue;
            foreach (PavTrecho o in Dados.Trechos)
            {
                if (o.Modo == PavTrecho.Fatia || dados.Contains(o) || r.Contains(o) || !MesmoLugar(o, f)) continue;
                if (RegiaoBase(o) is Regiao ro && m.Sobrepoe(ro, rf)) r.Add(o);
            }
        }
        return r;
    }

    // regiao do trecho sem descontar os trechos de Alargamento
    private Regiao? RegiaoBase(PavTrecho t)
    {
        ModeloPavimento? m = Modelo;
        if (m == null) return null;
        if (!t.DeArea)
            return t.Modo == PavTrecho.Fatia ? m.FatiaNovaFaixa(t.Faixa, t.Inicio, t.Fim) : m.RegiaoFaixa(t.Faixa, t.Inicio, t.Fim);
        AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
        if (a == null) return null;
        t.AreaCodigo = a.Codigo;
        if (t.SentidoDe() is SentidoArea sen)
        {
            Regiao rs = t.Modo == PavTrecho.Fatia ? m.FatiaNovaArea(a, sen, t.DistIni, t.DistFim) : m.RegiaoArea(a, sen, t.DistIni, t.DistFim);
            // diagrama e planilha mostram o pedaco pelas estacas que ele toca no eixo
            Regiao toda = m.RegiaoArea(a, sen, t.DistIni, t.DistFim);
            if (m.EstacasDa(toda) is var (de, ate)) { t.Inicio = Math.Round(de, 2); t.Fim = Math.Round(ate, 2); }
            return rs;
        }
        bool inteira = t.Inicio <= a.De + 0.01 && t.Fim >= a.Ate - 0.01;
        if (t.Modo == PavTrecho.Fatia) return inteira ? m.FatiaNovaArea(a) : m.FatiaNovaArea(a, t.Inicio, t.Fim);
        return inteira ? m.RegiaoArea(a) : m.RegiaoArea(a, t.Inicio, t.Fim);
    }

    /// <summary>Grava os dados no DWG. O documento tem de estar travado (dentro de comando ja esta).</summary>
    public void Gravar()
    {
        using AcadDb.Transaction tr = Doc.Database.TransactionManager.StartTransaction();
        PavimentoStore.Gravar(Doc.Database, tr, Dados);
        tr.Commit();
    }
}
