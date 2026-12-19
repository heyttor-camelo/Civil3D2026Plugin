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
        }
        return s;
    }

    /// <summary>Le de novo o que esta gravado no DWG (depois de um U, por exemplo).</summary>
    public void RelerDados()
    {
        Dados = PavimentoStore.Ler(Doc.Database);
        if (Leitura != null) MontarModelo();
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
            if (cfg.Corridor.Length == 0)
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

    public bool Configurado => Dados.Config.Corridor.Length > 0 && Dados.Config.Alignment.Length > 0;

    /// <summary>Le o desenho (se pedido ou ainda nao lido) e monta as faixas. Devolve false se nao deu para montar.</summary>
    public bool Montar(bool reler)
    {
        if (reler || Leitura == null)
        {
            Leitura = null; Modelo = null;
            Leitura = PavimentoReader.Ler(Doc.Database, Dados.Config);
        }
        return MontarModelo();
    }

    private readonly Dictionary<int, (string Assinatura, Regiao? Regiao)> _regioes = new();

    /// <summary>Regiao do trecho no modelo atual, guardada ate o trecho ou o modelo mudar (visor, highlight, selecao).</summary>
    public Regiao? RegiaoEmCache(PavTrecho t)
    {
        if (Modelo == null) return null;
        string a = FormattableString.Invariant($"{t.Faixa}|{t.AreaEstaca:R}|{t.AreaAfast:R}|{t.Inicio:R}|{t.Fim:R}|{t.Modo}");
        if (_regioes.TryGetValue(t.Id, out var c) && c.Assinatura == a) return c.Regiao;
        Regiao? r = RegiaoDoTrecho(t);
        _regioes[t.Id] = (a, r);
        return r;
    }

    public bool MontarModelo()
    {
        Modelo = null;
        _regioes.Clear();
        if (Leitura == null || Leitura.Entrada.Eixo.Count < 2 || Leitura.Entrada.Quads.Count == 0) return false;
        try
        {
            using (PluginLog.Medir(Modulo, "Montagem das faixas"))
            {
                PavConfig cfg = Dados.Config;
                EntradaPavimento e = Leitura.Entrada;
                e.Numeros = Dados.Numeros;
                e.Unioes = Dados.Unioes;
                var op = new OpcoesModelo
                {
                    ToleranciaVao = cfg.ToleranciaVao,
                    LarguraMinFaixa = cfg.LarguraMinFaixa,
                    DivisaMin = cfg.DivisaMin,
                    LarguraSarjetaExistente = Math.Clamp(cfg.LarguraSarjeta, 0, 1.5),
                };
                Modelo = ModeloPavimento.Montar(e, op);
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

    /// <summary>Area (regiao) de um trecho no modelo atual; null quando a faixa ou a area nao existe mais.</summary>
    public Regiao? RegiaoDoTrecho(PavTrecho t)
    {
        ModeloPavimento? m = Modelo;
        if (m == null) return null;
        if (!t.DeArea)
            return t.Modo == PavTrecho.Fatia ? m.FatiaNovaFaixa(t.Faixa, t.Inicio, t.Fim) : m.RegiaoFaixa(t.Faixa, t.Inicio, t.Fim);
        AreaAParte? a = m.AreaEm(m.Eixo.Ponto(t.AreaEstaca, t.AreaAfast));
        if (a == null) return null;
        t.AreaCodigo = a.Codigo;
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
