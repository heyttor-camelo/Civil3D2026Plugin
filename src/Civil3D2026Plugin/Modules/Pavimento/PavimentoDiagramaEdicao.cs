using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;

using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
// No .NET 10 o WinForms voltou a ter System.Windows.Forms.MenuItem (using global): fixa o do AutoCAD.
using MenuItem = Autodesk.AutoCAD.Windows.MenuItem;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Edicao dos trechos pelo proprio desenho, sem ir ao painel: grips nas barras do diagrama linear (triangulo em cada ponta =
/// estaca inicial e final; losango = mover o trecho) e menu do botao direito nas barras e nas hachuras da planta.
/// Toda mudanca roda dentro do comando interno do modulo (um U desfaz) e passa pelo mesmo caminho do painel.
/// </summary>
internal static class PavimentoEdicao
{
    private const string Modulo = "PAVIMENTO";

    /// <summary>Roda a acao dentro do comando interno do modulo, no desenho ativo.</summary>
    public static void Executar(Action<Document, PavSessao> acao)
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc == null) return;
        PavimentoCommands.AcaoDoPainel = acao;
        doc.SendStringToExecute(C3DCommands.Pavimento.Executar + " ", true, false, false);
    }

    /// <summary>Estacas entre as quais o trecho pode ficar: as da faixa (com a area unida) ou as da area dele.</summary>
    public static (double De, double Ate)? Limites(ModeloPavimento m, PavTrecho t)
    {
        if (!t.DeArea)
        {
            var tiras = m.Faixas.Where(x => x.Numero == t.Faixa).ToList();
            if (tiras.Count == 0) return null;
            return m.ExtensaoDaFaixa(t.Faixa) ?? (tiras.Min(x => x.De), tiras.Max(x => x.Ate));
        }
        AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
        if (a == null) return null;
        // sentido proprio: distancias ao longo dele
        if (t.SentidoDe() is SentidoArea sen) { var l = sen.Limites(a.Area); return (Math.Round(l.DMin, 2), Math.Round(l.DMax, 2)); }
        return (a.De, a.Ate);
    }

    /// <summary>Inicio e fim do trecho na medida em que ele e editado: estacas, ou distancias no sentido proprio da area.</summary>
    public static (double Ini, double Fim) Pos(PavTrecho t) => t.SentidoDe() != null ? (t.DistIni, t.DistFim) : (t.Inicio, t.Fim);

    /// <summary>Muda o inicio e o fim na medida do trecho (ver <see cref="Pos"/>).</summary>
    public static void PorPos(PavTrecho t, double ini, double fim)
    {
        if (t.SentidoDe() != null) { t.DistIni = ini; t.DistFim = fim; }
        else { t.Inicio = ini; t.Fim = fim; }
    }

    private static bool MesmoSentido(PavTrecho a, PavTrecho b)
    {
        SentidoArea? x = a.SentidoDe(), y = b.SentidoDe();
        if (x == null || y == null) return x == null && y == null;
        // mesma direcao e mesma origem medida nela (a origem pode andar ao longo da linha)
        return Math.Abs(SentidoArea.Normalizar(x.Value.Angulo - y.Value.Angulo)) < 1e-4
            && Math.Abs(x.Value.Lateral(y.Value.Origem)) < 0.01 && Math.Abs(x.Value.Medir(y.Value.Origem)) < 0.01;
    }

    /// <summary>Trecho de area com sentido proprio: as edicoes por estaca nao valem (so grips, Editar a solucao e U).</summary>
    private static bool SoPorGrip(Document doc, PavTrecho t)
    {
        if (t.SentidoDe() == null) return false;
        doc.Editor.WriteMessage($"\n  Trecho {t.Id}: tem sentido próprio na área {t.AreaCodigo}. Mude-o pelos grips na planta, ou apague e lance de novo.");
        return true;
    }

    /// <summary>Area de cada trecho no mesmo lugar dos dados (mesma faixa ou area, estacas em comum), depois de uma mudanca.</summary>
    public static void InformarNoLugar(Document doc, PavSessao s, IReadOnlyCollection<int> ids)
    {
        var alvo = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
        var junto = s.Dados.Trechos.Where(o => alvo.Any(t => o.Id == t.Id
            || (o.DeArea == t.DeArea && (t.DeArea ? o.AreaCodigo == t.AreaCodigo : o.Faixa == t.Faixa) && o.Inicio < t.Fim - 0.01 && o.Fim > t.Inicio + 0.01))).ToList();
        foreach (PavTrecho t in junto)
            doc.Editor.WriteMessage($"\n  Trecho {t.Id} ({t.Solucao}{(t.LarguraCheia ? ", largura cheia" : "")}): {Estaca.N(t.Area, "#,##0.00")} m².");
        doc.Editor.WriteMessage(" U desfaz.");
    }

    /// <summary>Muda os trechos e redesenha as hachuras deles e as dos que dependem deles (ja dentro de comando).</summary>
    public static void Alterar(Document doc, PavSessao s, IReadOnlyCollection<int> ids, Action<PavTrecho> mudar)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
        var alvo = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
        if (alvo.Count == 0) return;
        List<PavTrecho> dep = s.Dependentes(alvo);
        foreach (PavTrecho t in alvo) mudar(t);
        foreach (PavTrecho t in s.Dependentes(alvo)) if (!dep.Contains(t)) dep.Add(t);
        PavimentoCommands.Redesenhar(doc, s, alvo.Concat(dep));
        foreach (PavTrecho t in alvo) PavimentoCommands.AvisarSobrepostos(doc.Editor, t, PavimentoCommands.Sobrepostos(s, t));
    }

    private const double Colado = ArrasteTrecho.Colado, Minimo = ArrasteTrecho.Minimo;

    private static bool MesmoAlvo(PavTrecho a, PavTrecho b)
        => a.DeArea == b.DeArea && a.Modo == b.Modo && (a.DeArea ? a.AreaCodigo == b.AreaCodigo && MesmoSentido(a, b) : a.Faixa == b.Faixa);

    /// <summary>
    /// Trechos vizinhos na mesma faixa (ou area) e com o mesmo limite: o que acaba antes do inicio e o que comeca depois do
    /// fim. Os que ja se sobrepoem ao trecho nao contam.
    /// </summary>
    public static (PavTrecho? Antes, PavTrecho? Depois) Vizinhos(PavSessao s, PavTrecho t)
    {
        PavTrecho? antes = null, depois = null;
        (double ti, double tf) = Pos(t);
        foreach (PavTrecho o in s.Dados.Trechos)
        {
            if (o.Id == t.Id || !MesmoAlvo(o, t)) continue;
            (double oi, double of) = Pos(o);
            if (of <= ti + Colado && (antes == null || of > Pos(antes).Fim)) antes = o;
            if (oi >= tf - Colado && (depois == null || oi < Pos(depois).Ini)) depois = o;
        }
        return (antes, depois);
    }

    /// <summary>Vizinhos que encostam no trecho (divisa comum): e onde aparece o losango que move os dois juntos.</summary>
    public static (PavTrecho? Antes, PavTrecho? Depois) Encostados(PavSessao s, PavTrecho t)
    {
        (PavTrecho? a, PavTrecho? d) = Vizinhos(s, t);
        return (a != null && Math.Abs(Pos(a).Fim - Pos(t).Ini) <= Colado ? a : null, d != null && Math.Abs(Pos(d).Ini - Pos(t).Fim) <= Colado ? d : null);
    }

    /// <summary>
    /// Estacas novas para o arraste de um grip (ds em metros de via): 0 = inicio, 1 = fim, 2 = mover, 3 = divisa com o
    /// trecho anterior, 4 = divisa com o seguinte (mudam os dois). O trecho so para na ponta da faixa: ao crescer ou ao
    /// ser movido ele toma o lugar dos vizinhos da mesma faixa e limite, que encolhem; vizinho coberto inteiro sai (vem
    /// na lista com Inicio = Fim). Ao mover, o vizinho que estava encostado atras estica e continua encostado
    /// (pedido do Heyvid em 21/12/2026: com a via toda preenchida o arraste nao servia para nada).
    /// </summary>
    public static List<(PavTrecho Trecho, double Inicio, double Fim)> Calcular(PavSessao s, PavTrecho t, int grip, double ds)
    {
        var r = new List<(PavTrecho, double, double)>();
        if (s.Modelo == null || Limites(s.Modelo, t) is not var (de, ate)) return r;
        (PavTrecho? antes, PavTrecho? depois) = Vizinhos(s, t);
        // na medida do trecho: estacas, ou distancias no sentido proprio da area
        (double ini, double fim) = Pos(t);
        switch (grip)
        {
            case 0 or 1 or 2:
                var outros = s.Dados.Trechos.Where(o => o.Id != t.Id && MesmoAlvo(o, t)).ToList();
                foreach ((int id, double i, double f) in ArrasteTrecho.Calcular(t.Id, ini, fim, de, ate, grip, ds, outros.Select(o => (o.Id, Pos(o).Ini, Pos(o).Fim))))
                    r.Add((id == t.Id ? t : outros.First(o => o.Id == id), i, f));
                break;
            case 3 when antes != null && Math.Abs(Pos(antes).Fim - ini) <= Colado:
                ini = Math.Clamp(ini + ds, Math.Min(ini, Pos(antes).Ini + Minimo), Math.Max(ini, fim - Minimo));
                r.Add((t, Math.Round(ini, 2), fim));
                r.Add((antes, Pos(antes).Ini, Math.Round(ini, 2)));
                break;
            case 4 when depois != null && Math.Abs(Pos(depois).Ini - fim) <= Colado:
                fim = Math.Clamp(fim + ds, Math.Min(fim, ini + Minimo), Math.Max(fim, Pos(depois).Fim - Minimo));
                r.Add((t, ini, Math.Round(fim, 2)));
                r.Add((depois, Math.Round(fim, 2), Pos(depois).Fim));
                break;
            default: return r;
        }
        r.RemoveAll(x => Math.Abs(x.Item2 - Pos(x.Item1).Ini) < 0.005 && Math.Abs(x.Item3 - Pos(x.Item1).Fim) < 0.005);
        return r;
    }

    /// <summary>Arraste de um grip da barra (ver <see cref="Calcular"/>), ja dentro de comando.</summary>
    public static void Arrastar(Document doc, PavSessao s, int trecho, int grip, double dx)
    {
        Editor ed = doc.Editor;
        if (!PavimentoCommands.Garantir(s, ed)) return;
        PavDiagrama? d = s.Dados.Diagrama;
        if (d == null || d.EscalaH <= 0) return;
        ArrastarEstaca(doc, s, trecho, grip, dx / d.EscalaH);
    }

    /// <summary>O mesmo arraste, com o deslocamento ja em metros de via (grips das hachuras em planta).</summary>
    public static void ArrastarEstaca(Document doc, PavSessao s, int trecho, int grip, double ds)
    {
        Editor ed = doc.Editor;
        if (!PavimentoCommands.Garantir(s, ed)) return;
        PavTrecho? t = s.Dados.Trechos.FirstOrDefault(x => x.Id == trecho);
        if (t == null) return;
        if (Limites(s.Modelo!, t) == null) { ed.WriteMessage($"\n  Trecho {t.Id}: {t.AlvoTexto} não existe na geometria lida."); return; }
        var novos = Calcular(s, t, grip, ds);
        if (novos.Count == 0) return;
        // vizinho coberto inteiro pelo trecho arrastado: sai (o mesmo U do arraste traz de volta)
        List<PavTrecho> cobertos = novos.Where(x => x.Fim - x.Inicio < 0.5 * Minimo).Select(x => x.Trecho).ToList();
        novos.RemoveAll(x => cobertos.Contains(x.Trecho));
        if (cobertos.Count > 0) PavimentoCommands.ApagarTrechos(doc, s, cobertos, confirmar: false);
        Dictionary<int, (double Ini, double Fim)> por = novos.ToDictionary(x => x.Trecho.Id, x => (x.Inicio, x.Fim));
        if (por.Count > 0) Alterar(doc, s, por.Keys.ToList(), x => PorPos(x, por[x.Id].Ini, por[x.Id].Fim));
        if (cobertos.Count > 0)
            ed.WriteMessage($"\n  Trecho {string.Join(", ", cobertos.Select(x => x.Id))} coberto inteiro: apagado.");
        foreach (var (x, _, _) in novos)
            ed.WriteMessage($"\n  Trecho {x.Id}: {Estaca.Texto(x.Inicio)} a {Estaca.Texto(x.Fim)}, {Estaca.N(x.Fim - x.Inicio, "0.00")} m, {Estaca.N(x.Area, "#,##0.00")} m².");
        ed.WriteMessage(" U desfaz.");
        PluginLog.Info(Modulo, $"Grip: {string.Join("; ", novos.Select(x => $"trecho {x.Trecho.Id} {Estaca.Texto(x.Trecho.Inicio)} a {Estaca.Texto(x.Trecho.Fim)}"))}");
    }

    /// <summary>
    /// Grips de um trecho em planta, no meio da largura da faixa (ou da area): os mesmos tipos do diagrama (0 e 1 = inicio
    /// e fim, 2 = mover, 3 e 4 = divisa com o trecho encostado). Dir = sentido crescente das estacas no ponto. Vazio quando
    /// o modelo nao esta montado ou a faixa nao existe mais.
    /// </summary>
    public static List<(int Tipo, Pt Ponto, Pt Dir)> PontosEmPlanta(PavSessao s, PavTrecho t)
    {
        var r = new List<(int, Pt, Pt)>(5);
        ModeloPavimento? m = s.Modelo;
        if (m != null && t.SentidoDe() is SentidoArea sen) return PontosNoSentido(s, m, t, sen);
        if (m == null || t.Fim - t.Inicio < 0.02) return r;
        Func<double, double?> meio;
        if (!t.DeArea)
        {
            var tiras = m.Faixas.Where(x => x.Numero == t.Faixa).ToList();
            if (tiras.Count == 0) return r;
            meio = e =>
            {
                Tira? tira = tiras.FirstOrDefault(x => x.Cobre(e));
                return tira == null ? null : 0.5 * (tira.AfastEsq(e) + tira.AfastDir(e));
            };
        }
        else
        {
            AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
            if (a == null) return r;
            double af = 0.5 * (a.AfastMin + a.AfastMax);
            meio = _ => af;
        }
        double folga = Math.Min(0.05, 0.25 * (t.Fim - t.Inicio));
        void Por(int tipo, double estaca)
        {
            // o afastamento e lido um pouco para dentro do trecho: na estaca da ponta a faixa pode nao existir
            double dentro = Math.Clamp(estaca, t.Inicio + folga, t.Fim - folga);
            if ((meio(dentro) ?? meio(0.5 * (t.Inicio + t.Fim))) is not double af) return;
            Pt p = m.Eixo.Ponto(estaca, af), a = m.Eixo.Ponto(estaca - 0.5, af), b = m.Eixo.Ponto(estaca + 0.5, af);
            double dx = b.X - a.X, dy = b.Y - a.Y, n = Math.Sqrt(dx * dx + dy * dy);
            r.Add((tipo, p, n > 1e-9 ? new Pt(dx / n, dy / n) : new Pt(1, 0)));
        }
        (PavTrecho? antes, PavTrecho? depois) = Encostados(s, t);
        double recuo = Math.Min(1.0, 0.2 * (t.Fim - t.Inicio));
        if (antes != null) { Por(3, t.Inicio); Por(0, t.Inicio + recuo); } else Por(0, t.Inicio);
        if (depois != null) { Por(4, t.Fim); Por(1, t.Fim - recuo); } else Por(1, t.Fim);
        Por(2, 0.5 * (t.Inicio + t.Fim));
        return r;
    }

    /// <summary>Grips do trecho com sentido proprio: no meio de cada corte (perpendicular ao sentido), Dir = o sentido.</summary>
    private static List<(int Tipo, Pt Ponto, Pt Dir)> PontosNoSentido(PavSessao s, ModeloPavimento m, PavTrecho t, SentidoArea sen)
    {
        var r = new List<(int, Pt, Pt)>(5);
        AreaAParte? a = m.AreaEm(m.Eixo.PontoLivre(t.AreaEstaca, t.AreaAfast));
        (double ini, double fim) = (Math.Min(t.DistIni, t.DistFim), Math.Max(t.DistIni, t.DistFim));
        if (a == null || fim - ini < 0.02) return r;
        var dir = new Pt(sen.Dx, sen.Dy);
        var (_, _, l1, l2) = sen.Limites(a.Area);
        double folga = Math.Min(0.05, 0.25 * (fim - ini));
        void Por(int tipo, double d)
        {
            // meio do corte da area, um pouco para dentro do trecho
            double dd = Math.Clamp(d, ini + folga, fim - folga);
            var cortes = a.Area.Corte(sen.Ponto(dd, l1 - 1), sen.Ponto(dd, l2 + 1));
            double meio = cortes.Count == 0 ? 0.5 * (l1 + l2) : 0.5 * (sen.Lateral(cortes[0].A) + sen.Lateral(cortes[^1].B));
            r.Add((tipo, sen.Ponto(d, meio), dir));
        }
        (PavTrecho? antes, PavTrecho? depois) = Encostados(s, t);
        double recuo = Math.Min(1.0, 0.2 * (fim - ini));
        if (antes != null) { Por(3, ini); Por(0, ini + recuo); } else Por(0, ini);
        if (depois != null) { Por(4, fim); Por(1, fim - recuo); } else Por(1, fim);
        Por(2, 0.5 * (ini + fim));
        return r;
    }

    /// <summary>Contornos em planta dos trechos com as estacas novas (previa durante o arraste do grip).</summary>
    public static List<(IReadOnlyList<Pt>, bool)> Previa(PavSessao s, List<(PavTrecho Trecho, double Inicio, double Fim)> novos)
    {
        var r = new List<(IReadOnlyList<Pt>, bool)>();
        foreach (var (t, ini, fim) in novos)
        {
            if (fim - ini < 0.01) continue;
            var copia = new PavTrecho
            {
                Id = t.Id, Solucao = t.Solucao, Faixa = t.Faixa, AreaEstaca = t.AreaEstaca, AreaAfast = t.AreaAfast,
                AreaCodigo = t.AreaCodigo, RefEstaca = t.RefEstaca, RefAfast = t.RefAfast, Modo = t.Modo, Inicio = ini, Fim = fim,
            };
            copia.CopiarSentido(t);
            if (copia.SentidoDe() != null) { copia.DistIni = ini; copia.DistFim = fim; }
            if (s.RegiaoDoTrecho(copia) is not Regiao reg || reg.Vazia) continue;
            foreach (List<Pt> anel in reg.Aneis()) r.Add((anel, true));
        }
        return r;
    }

    /// <summary>
    /// Estaca pedida na linha de comando: clique no diagrama linear ou na planta, ou estaca digitada (27+15,40 ou 555,40m).
    /// </summary>
    public static double? PedirEstaca(Document doc, PavSessao s, string texto, double de, double ate, double? base_ = null, int sinal = 1,
        double? pontaInicio = null, double? pontaFim = null)
    {
        Editor ed = doc.Editor;
        return new EntradaEstaca
        {
            Mensagem = $"\n{texto} (clique no diagrama ou na planta{(base_ != null ? ", extensão no campo" : "")} ou estaca; entre {Estaca.Texto(de)} e {Estaca.Texto(ate)})",
            De = de, Ate = ate, Base = base_, Sinal = sinal, PontaInicio = pontaInicio, PontaFim = pontaFim,
            Ler = q => Lugar(doc, s, q),
            PontoBase = base_ is double bp && s.Modelo != null ? PavimentoCommands.PontoNoEixo(s.Modelo, bp) : null,
        }.Pedir(ed);
    }

    /// <summary>
    /// Estaca sob o ponto (WCS): na barra do diagrama linear pela horizontal (EscalaH), fora dele pela planta. O ponto de
    /// cada estaca fica no mesmo espaco (para a cota do Dynamic Input).
    /// </summary>
    internal static LugarEstaca? Lugar(Document doc, PavSessao s, Point3d q)
    {
        PavDiagrama? d = s.Dados.Diagrama;
        if (d != null && d.Largura > 0 && d.EscalaH > 0)
        {
            double ox = d.X, oy = d.Y;
            if (PavimentoDiagramaDwg.Canto(doc.Database, d) is Point2d c) { ox = c.X + d.LarguraTitulos; oy = c.Y - d.ReguaCima; }
            if (q.X - ox >= 0 && q.X - ox <= d.Largura && q.Y - oy <= d.ReguaCima && q.Y - oy >= d.Pe)
            {
                double ini = d.Inicio, esc = d.EscalaH, y = q.Y;
                return new LugarEstaca(ini + (q.X - ox) / esc, x => new Point3d(ox + (x - ini) * esc, y, q.Z));
            }
        }
        return s.Modelo != null ? PavimentoCommands.LugarNaPlanta(s.Modelo, q) : null;
    }

    /// <summary>
    /// Arraste de um grip da moldura do diagrama linear: 10 = mover, 11 = escala horizontal (lado direito), 12 = altura
    /// das linhas (lado de baixo). Ja dentro de comando; um U desfaz.
    /// </summary>
    public static void Redimensionar(Document doc, PavSessao s, int grip, double dx, double dy)
    {
        Editor ed = doc.Editor;
        if (!PavimentoCommands.Garantir(s, ed)) return;
        PavDiagrama? d = s.Dados.Diagrama;
        if (d == null || d.Largura <= 0 || d.EscalaH <= 0) return;
        switch (grip)
        {
            case 10: d.X += dx; d.Y += dy; break;
            case 11:
                d.EscalaH = Math.Round(Math.Clamp(d.EscalaH * Math.Max(0.02 * d.Largura, d.Largura + dx) / d.Largura, 0.01, 100), 4);
                break;
            case 12:
                // so as linhas na altura padrao acompanham (a band com Height proprio fica como esta)
                DiagramaLinear? g = PavimentoDiagramaDwg.Desenhado(s);
                int linhas = g?.Chaves.Count(k => d.Linhas?.FirstOrDefault(o => o.Chave == k) is not { Altura: > 0 }) ?? 0;
                if (linhas == 0) return;
                d.AlturaLinha = Math.Round(Math.Clamp(d.AlturaLinha - dy / linhas, 2.2 * d.Texto, 200), 2);
                break;
            default: return;
        }
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
        {
            PavimentoDiagramaDwg.Desenhar(doc.Database, tr, s, forcar: true);
            PavimentoStore.Gravar(doc.Database, tr, s.Dados);
            tr.Commit();
        }
        ed.WriteMessage(grip == 10 ? "\n  Diagrama linear movido. U desfaz."
            : $"\n  Diagrama linear: escala horizontal 1:{Estaca.N(1 / d.EscalaH, "0.###")}, altura da linha {Estaca.N(d.AlturaLinha, "0.00")}. U desfaz.");
    }

    private static PavTrecho? Um(PavSessao s, int id) => s.Dados.Trechos.FirstOrDefault(x => x.Id == id);

    /// <summary>
    /// Estaca inicial (ponta 0) ou final (ponta 1) pedida na linha de comando. Vale a regra do arraste: so para na ponta
    /// da faixa e toma o lugar dos vizinhos.
    /// </summary>
    public static void MudarEstaca(Document doc, PavSessao s, int trecho, int ponta)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor) || Um(s, trecho) is not { } t || Limites(s.Modelo!, t) is not var (de, ate)) return;
        if (SoPorGrip(doc, t)) return;
        double lo = ponta == 0 ? Math.Min(t.Inicio, de) : t.Inicio + Minimo;
        double hi = ponta == 0 ? t.Fim - Minimo : Math.Max(t.Fim, ate);
        if (PedirEstaca(doc, s, ponta == 0 ? "Estaca inicial" : "Estaca final", lo, hi, ponta == 0 ? t.Fim : t.Inicio, ponta == 0 ? -1 : 1) is not double v) return;
        ArrastarEstaca(doc, s, trecho, ponta, v - (ponta == 0 ? t.Inicio : t.Fim));
    }

    /// <summary>Leva o inicio (ponta 0) ou o fim (ponta 1) ate o trecho vizinho ou, sem vizinho, ate a ponta da faixa.</summary>
    public static void Estender(Document doc, PavSessao s, int trecho, int ponta)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor) || Um(s, trecho) is not { } t || Limites(s.Modelo!, t) is not var (de, ate)) return;
        if (SoPorGrip(doc, t)) return;
        (PavTrecho? antes, PavTrecho? depois) = Vizinhos(s, t);
        double v = Math.Round(ponta == 0 ? Math.Max(de, antes?.Fim ?? de) : Math.Min(ate, depois?.Inicio ?? ate), 2);
        if (Math.Abs(v - (ponta == 0 ? t.Inicio : t.Fim)) < 0.005) { doc.Editor.WriteMessage("\n  O trecho já vai até lá."); return; }
        Alterar(doc, s, new[] { t.Id }, x => { if (ponta == 0) x.Inicio = v; else x.Fim = v; });
        doc.Editor.WriteMessage($"\n  Trecho {t.Id}: {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}. U desfaz.");
    }

    private static PavTrecho Copia(PavTrecho t) => new()
    {
        Solucao = t.Solucao, Faixa = t.Faixa, AreaEstaca = t.AreaEstaca, AreaAfast = t.AreaAfast, AreaCodigo = t.AreaCodigo,
        Modo = t.Modo, Inicio = t.Inicio, Fim = t.Fim,
    };

    /// <summary>Divide o trecho em dois na estaca pedida (mesma solucao e limite nos dois).</summary>
    public static void Dividir(Document doc, PavSessao s, int trecho)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor) || Um(s, trecho) is not { } t) return;
        if (SoPorGrip(doc, t)) return;
        if (t.Fim - t.Inicio < 2 * Minimo) return;
        if (PedirEstaca(doc, s, "Dividir na estaca", t.Inicio + Minimo, t.Fim - Minimo, t.Inicio) is not double v) return;
        PavTrecho novo = Copia(t);
        novo.Inicio = v;
        Alterar(doc, s, new[] { t.Id }, x => x.Fim = v);
        if (PavimentoCommands.Criar(doc, s, novo)) doc.Editor.WriteMessage($"\n  Trecho {t.Id} dividido em {Estaca.Texto(v)}: novo trecho {novo.Id}. U desfaz.");
    }

    /// <summary>Junta o trecho com o vizinho encostado (lado 0 = anterior, 1 = seguinte); fica a solucao deste trecho.</summary>
    public static void Unir(Document doc, PavSessao s, int trecho, int lado)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor) || Um(s, trecho) is not { } t) return;
        if (SoPorGrip(doc, t)) return;
        (PavTrecho? antes, PavTrecho? depois) = Encostados(s, t);
        PavTrecho? o = lado == 0 ? antes : depois;
        if (o == null) { doc.Editor.WriteMessage("\n  Não há trecho encostado desse lado."); return; }
        double ini = Math.Min(t.Inicio, o.Inicio), fim = Math.Max(t.Fim, o.Fim);
        int outro = o.Id;
        PavimentoCommands.ApagarTrechos(doc, s, new List<PavTrecho> { o }, confirmar: false);
        Alterar(doc, s, new[] { t.Id }, x => { x.Inicio = ini; x.Fim = fim; });
        doc.Editor.WriteMessage($"\n  Trecho {outro} unido ao {t.Id}: {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}, {t.Solucao}. U desfaz.");
    }

    /// <summary>Leva o trecho de faixa para outra faixa (copiar = cria outro trecho la e deixa este), nas mesmas estacas.</summary>
    public static void ParaFaixa(Document doc, PavSessao s, int trecho, int faixa, bool copiar)
    {
        Editor ed = doc.Editor;
        if (!PavimentoCommands.Garantir(s, ed) || Um(s, trecho) is not { } t || t.DeArea || t.Faixa == faixa) return;
        PavTrecho novo = Copia(t);
        novo.Faixa = faixa;
        if (Limites(s.Modelo!, novo) is not var (de, ate) || Math.Min(ate, t.Fim) - Math.Max(de, t.Inicio) < Minimo)
        {
            ed.WriteMessage($"\n  A faixa {faixa} não existe entre {Estaca.Texto(t.Inicio)} e {Estaca.Texto(t.Fim)}.");
            return;
        }
        novo.Inicio = Math.Max(de, t.Inicio); novo.Fim = Math.Min(ate, t.Fim);
        if (copiar) { PavimentoCommands.Criar(doc, s, novo); return; }
        Alterar(doc, s, new[] { t.Id }, x => { x.Faixa = faixa; x.RefEstaca = null; x.RefAfast = null; x.Inicio = novo.Inicio; x.Fim = novo.Fim; });
        ed.WriteMessage($"\n  Trecho {t.Id} na faixa {faixa}: {Estaca.Texto(t.Inicio)} a {Estaca.Texto(t.Fim)}. U desfaz.");
    }

    /// <summary>Janela do trecho (solucao, limite e estacas), a mesma do painel.</summary>
    public static void Editar(Document doc, PavSessao s, int trecho)
    {
        if (!PavimentoCommands.Garantir(s, doc.Editor)) return;
        PavTrecho? t = s.Dados.Trechos.FirstOrDefault(x => x.Id == trecho);
        if (t == null) return;
        if (Limites(s.Modelo!, t) is not var (de, ate)) { doc.Editor.WriteMessage($"\n  Trecho {t.Id}: {t.AlvoTexto} não existe na geometria lida."); return; }
        var (janela, resultado) = PavimentoDialogos.CriarTrecho(t, s.Dados.Solucoes.Select(x => x.Nome).ToList(), de, ate);
        using (janela)
        {
            if (AcApp.ShowModalDialog(janela) != WF.DialogResult.OK || resultado() is not { } e) return;
            bool sentido = t.SentidoDe() != null;
            if (sentido && (Math.Abs(e.Inicio - t.Inicio) > 0.005 || Math.Abs(e.Fim - t.Fim) > 0.005))
                doc.Editor.WriteMessage($"\n  Trecho {t.Id}: tem sentido próprio, as estacas não mudam (use os grips na planta).");
            Alterar(doc, s, new[] { t.Id }, x =>
            {
                x.Solucao = e.Solucao; x.Modo = e.Modo;
                if (!sentido) { x.Inicio = e.Inicio; x.Fim = e.Fim; }
            });
        }
    }

    /// <summary>Zoom na planta, na janela das hachuras dos trechos.</summary>
    public static void ZoomNaPlanta(Document doc, PavSessao s, IReadOnlyCollection<int> ids)
    {
        double x1 = double.MaxValue, y1 = double.MaxValue, x2 = double.MinValue, y2 = double.MinValue;
        using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartOpenCloseTransaction())
            foreach (AcadDb.ObjectId id in PavimentoHatch.Ids(doc.Database, s.Dados.Trechos.Where(t => ids.Contains(t.Id))))
            {
                try
                {
                    if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is not AcadDb.Entity e) continue;
                    AcadDb.Extents3d ex = e.GeometricExtents;
                    x1 = Math.Min(x1, ex.MinPoint.X); y1 = Math.Min(y1, ex.MinPoint.Y);
                    x2 = Math.Max(x2, ex.MaxPoint.X); y2 = Math.Max(y2, ex.MaxPoint.Y);
                }
                catch (System.Exception) { /* entidade sem extensao */ }
            }
        if (x2 < x1) { doc.Editor.WriteMessage("\n  Trecho sem hachura na planta."); return; }
        double folga = Math.Max(4, 0.12 * Math.Max(x2 - x1, y2 - y1));
        x1 -= folga; x2 += folga; y1 -= folga; y2 += folga;
        using AcadDb.ViewTableRecord v = doc.Editor.GetCurrentView();
        v.CenterPoint = new Point2d(0.5 * (x1 + x2) - v.Target.X, 0.5 * (y1 + y2) - v.Target.Y);
        double razao = v.Width / Math.Max(1e-9, v.Height);
        double h = Math.Max(y2 - y1, (x2 - x1) / Math.Max(1e-9, razao));
        v.Height = h; v.Width = h * razao;
        doc.Editor.SetCurrentView(v);
    }

    /// <summary>Trechos das entidades (hachuras da planta e barras do diagrama), sem repetir.</summary>
    public static List<int> TrechosDe(AcadDb.Database db, IEnumerable<AcadDb.ObjectId> objetos, int maximo = 400)
    {
        var ids = new List<int>();
        int vistos = 0;
        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        foreach (AcadDb.ObjectId id in objetos)
        {
            if (++vistos > maximo) break;
            if (id.IsErased || tr.GetObject(id, AcadDb.OpenMode.ForRead, false, true) is not AcadDb.Entity e) continue;
            int t = Math.Max(PavimentoHatch.TrechoDe(e), PavimentoDiagramaDwg.TrechoDaBarra(e));
            if (t > 0 && !ids.Contains(t)) ids.Add(t);
        }
        return ids;
    }
}

/// <summary>
/// Grips das barras do diagrama linear, no lugar dos grips de Hatch: triangulo na ponta inicial e na final (esticam a barra =
/// mudam a estaca) e losango na borda de cima (move o trecho pela via). O desenho fica em PavimentoGripMarcas.
/// Durante o arraste so a copia de arraste e esticada; a mudanca de verdade e feita depois, dentro do comando do modulo.
/// Tudo protegido: excecao aqui derrubaria o Civil 3D.
/// </summary>
internal sealed class PavimentoDiagramaGrips : AcadDb.GripOverrule
{
    private static PavimentoDiagramaGrips? _instancia;
    private static (Document Doc, int Trecho, int Grip, double Dx, double Dy, bool EmEstaca)? _pendente;
    private static readonly HashSet<Document> Ouvindo = new();

    public static void Initialize()
    {
        if (_instancia != null) return;
        try
        {
            _instancia = new PavimentoDiagramaGrips();
            _instancia.SetXDataFilter(PavimentoDiagramaDwg.RegApp);
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia, false);
            AddOverrule(RXObject.GetClass(typeof(AcadDb.Polyline)), _instancia, false);   // moldura do diagrama
            Overruling = true;
            PavimentoGripMarcas.Initialize();
            PavimentoCliqueBarra.Initialize();
            PavimentoPlantaGrips.Initialize();
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("PAVIMENTO", "Grips do diagrama linear não registrados: " + ex.Message);
            _instancia = null;
        }
    }

    public static void Terminate()
    {
        PavimentoGripMarcas.Terminate();
        PavimentoCliqueBarra.Terminate();
        PavimentoPlantaGrips.Terminate();
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Polyline)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        try { if (_instancia != null) RemoveOverrule(RXObject.GetClass(typeof(AcadDb.Hatch)), _instancia); }
        catch (System.Exception) { /* encerramento */ }
        _instancia = null;
    }

    public override void GetGripPoints(AcadDb.Entity entity, AcadDb.GripDataCollection grips, double curViewUnitSize, int gripSize, Vector3d curViewDir, AcadDb.GetGripPointsFlags bitFlags)
    {
        try
        {
            if (PavimentoDiagramaDwg.EAncora(entity))
            {
                foreach ((int tipo, Point3d ponto) in PavimentoGripMarcas.PontosDaMoldura(entity))
                    grips.Add(new GripDaBarra(tipo, ponto));
                return;
            }
            if (entity is AcadDb.Hatch && !entity.ObjectId.IsNull && PavimentoDiagramaDwg.TrechoDaBarra(entity) > 0)
            {
                foreach ((int tipo, Point3d ponto) in PavimentoGripMarcas.Pontos(entity))
                    grips.Add(new GripDaBarra(tipo, ponto));
                return;
            }
            // contorno das barras e quadros do diagrama: sem grips (ficam sob os grips da barra e iam junto no arraste);
            // o diagrama e refeito pelo plugin
            if (entity is AcadDb.Polyline && !entity.ObjectId.IsNull) return;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Grips da barra: " + ex.Message); }
        base.GetGripPoints(entity, grips, curViewUnitSize, gripSize, curViewDir, bitFlags);
    }

    public override void MoveGripPointsAt(AcadDb.Entity entity, AcadDb.GripDataCollection grips, Vector3d offset, AcadDb.MoveGripPointsFlags bitFlags)
    {
        GripDaBarra? nosso = null;
        var outros = new AcadDb.GripDataCollection();
        foreach (AcadDb.GripData g in grips)
        {
            if (g is GripDaBarra b) nosso ??= b; else outros.Add(g);
        }
        if (nosso == null)
        {
            base.MoveGripPointsAt(entity, grips, offset, bitFlags);
            return;
        }
        try
        {
            Document? doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            Ouvir(doc);
            if (nosso.Tipo >= 10)
            {
                // moldura do diagrama: a copia de arraste mostra o retangulo novo; o diagrama e refeito depois, num comando
                if (entity.ObjectId.IsNull) EsticarMoldura(entity, nosso.Tipo, offset);
                else if (doc.Database == entity.Database) _pendente = (doc, 0, nosso.Tipo, offset.X, offset.Y, false);
                return;
            }
            int trecho = PavimentoDiagramaDwg.TrechoDaBarra(entity);
            if (entity.ObjectId.IsNull)
            {
                // copia de arraste: a barra estica ja com as travas (vizinho, ponta da faixa) e a planta acompanha
                Esticar(entity, nosso.Tipo, AoVivo(doc, trecho, nosso.Tipo, offset.X));
                return;
            }
            if (trecho <= 0 || doc.Database != entity.Database) return;
            // a barra de verdade nao e mexida aqui: o trecho muda depois do arraste, num comando so (um U desfaz tudo)
            _pendente = (doc, trecho, nosso.Tipo, offset.X, 0, false);
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Arraste do grip da barra: " + ex.Message); }
    }

    private static void Ouvir(Document doc)
    {
        if (!Ouvindo.Add(doc)) return;
        doc.CommandEnded += AoTerminar;
        doc.CommandCancelled += (_, _) => Soltar();
        doc.CommandFailed += (_, _) => Soltar();
    }

    /// <summary>Grip de hachura em planta solto: o trecho muda depois, num comando so (ds em metros de via).</summary>
    internal static void PendenteEmPlanta(Document doc, int trecho, int grip, double ds)
    {
        Ouvir(doc);
        _pendente = (doc, trecho, grip, ds, 0, true);
    }

    /// <summary>Previa em planta durante o arraste de um grip de hachura em planta (ds em metros de via).</summary>
    internal static void AoVivoEmPlanta(Document doc, int trecho, int grip, double ds)
    {
        Ouvir(doc);
        PavSessao? s = PavSessao.Aberta(doc);
        PavTrecho? t = trecho > 0 ? s?.Dados.Trechos.FirstOrDefault(x => x.Id == trecho) : null;
        if (s?.Modelo == null || t == null) return;
        long agora = Environment.TickCount64;
        // so pula o que nao muda: pular por tempo deixava a previa parada antes do ponto final do cursor
        if (_previa && _vivo.Trecho == trecho && _vivo.Grip == grip && Math.Abs(_vivo.Dx - ds) < 0.02) return;
        _vivo = (trecho, grip, ds, agora);
        _previa = true;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        PavimentoDestaque.Mostrar(PavimentoDestaque.Cursor, doc, PavimentoEdicao.Previa(s, PavimentoEdicao.Calcular(s, t, grip, ds)), emComando: true);
        if (sw.ElapsedMilliseconds > 10) PluginLog.Diag("PAVIMENTO", $"Previa do grip em planta: {sw.ElapsedMilliseconds} ms");
    }

    /// <summary>Previa do arraste de um grip de barra feito pelo plugin (clique na marca); devolve o deslocamento travado.</summary>
    internal static double AoVivoNaBarra(Document doc, int trecho, int grip, double dx)
    {
        Ouvir(doc);
        return AoVivo(doc, trecho, grip, dx);
    }

    /// <summary>Tira a previa do arraste.</summary>
    internal static void LimparPrevia() => Soltar();

    private static (int Trecho, int Grip, double Dx, long Quando) _vivo;
    private static bool _previa;

    private static void Soltar()
    {
        _pendente = null;
        if (!_previa) return;
        _previa = false;
        try { PavimentoDestaque.Limpar(PavimentoDestaque.Cursor); } catch (System.Exception) { /* so visual */ }
    }

    // Planta ao vivo: contorno do trecho (e do vizinho, no losango da divisa) com as estacas do arraste. Devolve o
    // deslocamento ja travado, para a barra da previa parar onde o trecho vai parar.
    private static double AoVivo(Document doc, int trecho, int grip, double dx)
    {
        PavSessao? s = PavSessao.Aberta(doc);
        PavDiagrama? d = s?.Dados.Diagrama;
        PavTrecho? t = trecho > 0 ? s?.Dados.Trechos.FirstOrDefault(x => x.Id == trecho) : null;
        if (s?.Modelo == null || d == null || t == null || d.EscalaH <= 0) return dx;
        var novos = PavimentoEdicao.Calcular(s, t, grip, dx / d.EscalaH);
        double ini = t.Inicio, fim = t.Fim;
        foreach (var (x, a, b) in novos) if (x.Id == t.Id) { ini = a; fim = b; }
        double travado = (grip is 1 or 4 ? fim - t.Fim : ini - t.Inicio) * d.EscalaH;
        long agora = Environment.TickCount64;
        if (_previa && _vivo.Trecho == trecho && _vivo.Grip == grip && Math.Abs(_vivo.Dx - travado) < 0.02 * d.EscalaH) return travado;
        _vivo = (trecho, grip, travado, agora);
        _previa = true;
        PavimentoDestaque.Mostrar(PavimentoDestaque.Cursor, doc, PavimentoEdicao.Previa(s, novos), emComando: true);
        return travado;
    }

    private static void AoTerminar(object? sender, CommandEventArgs e)
    {
        try
        {
            var pend = _pendente;
            Soltar();
            if (pend is not { } p || !ReferenceEquals(sender, p.Doc)) return;
            if (e.GlobalCommandName.Equals(C3DCommands.Pavimento.Executar, StringComparison.OrdinalIgnoreCase)) return;
            if (p.Grip >= 10) PavimentoEdicao.Executar((doc, s) => PavimentoEdicao.Redimensionar(doc, s, p.Grip, p.Dx, p.Dy));
            else if (p.EmEstaca) PavimentoEdicao.Executar((doc, s) => PavimentoEdicao.ArrastarEstaca(doc, s, p.Trecho, p.Grip, p.Dx));
            else PavimentoEdicao.Executar((doc, s) => PavimentoEdicao.Arrastar(doc, s, p.Trecho, p.Grip, p.Dx));
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Grip da barra: " + ex.Message); }
    }

    // previa da moldura: move o retangulo todo (10), o lado direito (11) ou o lado de baixo (12)
    private static void EsticarMoldura(AcadDb.Entity entity, int tipo, Vector3d offset)
    {
        if (entity is not AcadDb.Polyline pl || pl.NumberOfVertices < 4) return;
        if (tipo == 10) { pl.TransformBy(Matrix3d.Displacement(new Vector3d(offset.X, offset.Y, 0))); return; }
        AcadDb.Extents3d ex = pl.GeometricExtents;
        double largura = ex.MaxPoint.X - ex.MinPoint.X, altura = ex.MaxPoint.Y - ex.MinPoint.Y;
        for (int i = 0; i < pl.NumberOfVertices; i++)
        {
            Point2d p = pl.GetPoint2dAt(i);
            if (tipo == 11 && Math.Abs(p.X - ex.MaxPoint.X) < 1e-6) pl.SetPointAt(i, new Point2d(ex.MinPoint.X + Math.Max(0.05 * largura, largura + offset.X), p.Y));
            else if (tipo == 12 && Math.Abs(p.Y - ex.MinPoint.Y) < 1e-6) pl.SetPointAt(i, new Point2d(p.X, ex.MaxPoint.Y - Math.Max(0.2 * altura, altura - offset.Y)));
        }
    }

    // previa: refaz o contorno da copia com a ponta (ou a barra toda) deslocada em x
    private static void Esticar(AcadDb.Entity entity, int tipo, double dx)
    {
        if (entity is not AcadDb.Hatch h || h.NumberOfLoops < 1) return;
        AcadDb.Extents3d ex = h.GeometricExtents;
        double x1 = ex.MinPoint.X, x2 = ex.MaxPoint.X, y1 = ex.MinPoint.Y, y2 = ex.MaxPoint.Y;
        if (tipo is 0 or 3) x1 = Math.Min(x1 + dx, x2 - 0.05);
        else if (tipo is 1 or 4) x2 = Math.Max(x2 + dx, x1 + 0.05);
        else { x1 += dx; x2 += dx; }
        var loop = new Point2dCollection { new Point2d(x1, y2), new Point2d(x2, y2), new Point2d(x2, y1), new Point2d(x1, y1), new Point2d(x1, y2) };
        while (h.NumberOfLoops > 0) h.RemoveLoopAt(0);
        h.AppendLoop(AcadDb.HatchLoopTypes.External | AcadDb.HatchLoopTypes.Polyline, loop, new DoubleCollection { 0, 0, 0, 0, 0 });
        h.EvaluateHatch(true);
    }

    /// <summary>Grip da barra: 0 = estaca inicial, 1 = estaca final (triangulos), 2 = mover (quadrado), 3 e 4 = divisa com o trecho anterior e com o seguinte (losango); 10 a 12 = moldura do diagrama (mover, escala horizontal, altura das linhas).</summary>
    private sealed class GripDaBarra : AcadDb.GripData
    {
        public int Tipo { get; }

        public GripDaBarra(int tipo, Point3d ponto)
        {
            Tipo = tipo;
            GripPoint = ponto;
        }

        // O Civil 2026 nao mostra o desenho de GripData proprio numa Hatch (nem o grip padrao): o hover e o arraste
        // continuam aqui, e o que se ve sao as marcas de PavimentoGripMarcas, nas mesmas posicoes.
        public override bool ViewportDraw(ViewportDraw worldDraw, AcadDb.ObjectId entityId, DrawType type, Point3d? imageGripPoint, int gripSizeInPixels) => true;
    }
}

/// <summary>
/// Menu "Pavimento" no botao direito quando ha hachura de trecho (planta) ou barra do diagrama linear selecionada. Entra
/// no menu das Hatch so enquanto a selecao tem algo do modulo, para nao aparecer nas outras hachuras do desenho.
/// </summary>
internal static class PavimentoMenuContexto
{
    private static ContextMenuExtension? _menu;
    private static bool _ligado, _registrado;
    private static readonly HashSet<Document> Ouvindo = new();

    public static void Initialize()
    {
        if (_ligado) return;
        _ligado = true;
        try
        {
            foreach (Document doc in AcApp.DocumentManager) Ouvir(doc);
            AcApp.DocumentManager.DocumentCreated += (_, e) => Ouvir(e.Document);
            AcApp.DocumentManager.DocumentToBeDestroyed += (_, e) => Ouvindo.Remove(e.Document);
            AcApp.DocumentManager.DocumentActivated += (_, _) => Tirar();
        }
        catch (System.Exception ex) { PluginLog.Aviso("PAVIMENTO", "Menu de contexto não registrado: " + ex.Message); }
    }

    public static void Terminate() => Tirar();

    private static void Ouvir(Document? doc)
    {
        if (doc == null || !Ouvindo.Add(doc)) return;
        try { doc.ImpliedSelectionChanged += AoMudarSelecao; }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Menu de contexto: " + ex.Message); }
    }

    private static void Tirar()
    {
        if (!_registrado || _menu == null) return;
        try { AcApp.RemoveObjectContextMenuExtension(RXObject.GetClass(typeof(AcadDb.Hatch)), _menu); }
        catch (System.Exception) { /* ja removido */ }
        _registrado = false;
    }

    private static void AoMudarSelecao(object? sender, EventArgs e)
    {
        try
        {
            if (sender is not Document doc || !ReferenceEquals(doc, AcApp.DocumentManager.MdiActiveDocument)) return;
            Tirar();
            PavSessao? s = PavSessao.Aberta(doc);
            if (s == null || s.Dados.Trechos.Count == 0) return;
            PromptSelectionResult r = doc.Editor.SelectImplied();
            if (r.Status != PromptStatus.OK || r.Value == null || r.Value.Count == 0) return;
            List<int> ids = PavimentoEdicao.TrechosDe(doc.Database, r.Value.GetObjectIds());
            if (ids.Count == 0) return;
            _menu = Montar(s, ids);
            AcApp.AddObjectContextMenuExtension(RXObject.GetClass(typeof(AcadDb.Hatch)), _menu);
            _registrado = true;
        }
        catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Menu de contexto: " + ex.Message); }
    }

    private static ContextMenuExtension Montar(PavSessao s, List<int> ids)
    {
        var menu = new ContextMenuExtension { Title = "Pavimento" };
        // os itens ficam num submenu proprio, para nao se misturar com os da Hatch
        var raiz = new MenuItem("Pavimento");
        var trechos = s.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList();
        string alvo = ids.Count == 1 ? "trecho " + ids[0].ToString(CultureInfo.InvariantCulture) : ids.Count.ToString(CultureInfo.InvariantCulture) + " trechos";

        void Item(Menu onde, string texto, Action<Document, PavSessao> acao, bool marcado = false, bool ativo = true)
        {
            var item = new MenuItem(texto) { Checked = marcado, Enabled = ativo };
            item.Click += (_, _) =>
            {
                try { PavimentoEdicao.Executar(acao); }
                catch (System.Exception ex) { PluginLog.Erro("PAVIMENTO", "Menu de contexto", ex); }
            };
            onde.MenuItems.Add(item);
        }
        void Comando(string texto, string comando)
        {
            var item = new MenuItem(texto);
            // sem cancelar antes: a selecao clicada continua valendo como pickfirst do comando
            item.Click += (_, _) => AcApp.DocumentManager.MdiActiveDocument?.SendStringToExecute(comando + " ", true, false, false);
            raiz.MenuItems.Add(item);
        }

        int unico = ids[0];
        bool um = ids.Count == 1;
        PavTrecho? t1 = um ? trechos.FirstOrDefault() : null;
        (PavTrecho? antes, PavTrecho? depois) = t1 != null ? PavimentoEdicao.Encostados(s, t1) : (null, null);
        Item(raiz, "Editar trecho...", (doc, x) => PavimentoEdicao.Editar(doc, x, unico), ativo: um);
        Item(raiz, "Estaca inicial...", (doc, x) => PavimentoEdicao.MudarEstaca(doc, x, unico, 0), ativo: um);
        Item(raiz, "Estaca final...", (doc, x) => PavimentoEdicao.MudarEstaca(doc, x, unico, 1), ativo: um);

        var estender = new MenuItem("Estender") { Enabled = um };
        Item(estender, "Início até o vizinho", (doc, x) => PavimentoEdicao.Estender(doc, x, unico, 0), ativo: um && antes == null);
        Item(estender, "Fim até o vizinho", (doc, x) => PavimentoEdicao.Estender(doc, x, unico, 1), ativo: um && depois == null);
        raiz.MenuItems.Add(estender);
        Item(raiz, "Dividir...", (doc, x) => PavimentoEdicao.Dividir(doc, x, unico), ativo: um);
        var unir = new MenuItem("Unir") { Enabled = antes != null || depois != null };
        Item(unir, antes != null ? $"Ao anterior ({antes.Solucao})" : "Ao anterior", (doc, x) => PavimentoEdicao.Unir(doc, x, unico, 0), ativo: antes != null);
        Item(unir, depois != null ? $"Ao seguinte ({depois.Solucao})" : "Ao seguinte", (doc, x) => PavimentoEdicao.Unir(doc, x, unico, 1), ativo: depois != null);
        raiz.MenuItems.Add(unir);
        raiz.MenuItems.Add(new MenuItem(""));

        var solucao = new MenuItem("Solução");
        foreach (PavSolucao sol in s.Dados.Solucoes)
        {
            string nome = sol.Nome;
            bool todos = trechos.Count > 0 && trechos.All(t => t.Solucao.Equals(nome, StringComparison.CurrentCultureIgnoreCase));
            Item(solucao, nome, (doc, x) =>
            {
                PavimentoEdicao.Alterar(doc, x, ids, t => t.Solucao = nome);
                doc.Editor.WriteMessage($"\n  Solução {nome} no {alvo}. U desfaz.");
            }, marcado: todos);
        }
        raiz.MenuItems.Add(solucao);

        var limite = new MenuItem("Limite");
        foreach ((string texto, string modo) in new[] { ("Faixa inteira", PavTrecho.Inteira), ("Alargamento", PavTrecho.Fatia) })
            Item(limite, texto, (doc, x) =>
            {
                PavimentoEdicao.Alterar(doc, x, ids, t => t.Modo = modo);
                doc.Editor.WriteMessage($"\n  Limite {texto} no {alvo}. U desfaz.");
            }, marcado: trechos.Count > 0 && trechos.All(t => t.Modo == modo));
        raiz.MenuItems.Add(limite);
        bool cheios = trechos.Count > 0 && trechos.All(t => t.LarguraCheia);
        Item(raiz, "Largura cheia", (doc, x) =>
        {
            PavimentoEdicao.Alterar(doc, x, ids, t => t.LarguraCheia = !cheios);
            doc.Editor.WriteMessage(cheios ? $"\n  Largura cheia desligada no {alvo}: os outros trechos voltam a ocupar o lugar."
                : $"\n  Largura cheia no {alvo}: interrompe os outros trechos no mesmo lugar.");
            PavimentoEdicao.InformarNoLugar(doc, x, ids);
        }, marcado: cheios);

        List<int> faixas = s.Modelo?.NumerosDeFaixa ?? new List<int>();
        bool deFaixa = t1 != null && !t1.DeArea && faixas.Count > 1;
        foreach ((string titulo, bool copiar) in new[] { ("Mover para a faixa", false), ("Copiar para a faixa", true) })
        {
            var sub = new MenuItem(titulo) { Enabled = deFaixa };
            if (deFaixa)
                foreach (int n in faixas)
                {
                    int faixa = n;
                    Item(sub, "Faixa " + n.ToString(CultureInfo.InvariantCulture), (doc, x) => PavimentoEdicao.ParaFaixa(doc, x, unico, faixa, copiar),
                        marcado: n == t1!.Faixa, ativo: n != t1.Faixa);
                }
            raiz.MenuItems.Add(sub);
        }

        raiz.MenuItems.Add(new MenuItem(""));
        Comando("Marcar no painel", C3DCommands.Pavimento.Selecionar);
        Item(raiz, "Zoom na planta", (doc, x) => PavimentoEdicao.ZoomNaPlanta(doc, x, ids));
        Item(raiz, "Redesenhar hachura", (doc, x) =>
        {
            if (PavimentoCommands.Garantir(x, doc.Editor)) PavimentoCommands.Redesenhar(doc, x, x.Dados.Trechos.Where(t => ids.Contains(t.Id)).ToList());
        });
        Comando("Novo trecho...", C3DCommands.Pavimento.Trecho);
        // janela das bands e demais propriedades do diagrama linear (sem precisar da linha de comando)
        if (s.Dados.Diagrama != null) Comando("Propriedades do diagrama...", C3DCommands.Pavimento.Diagrama + " Propriedades");
        raiz.MenuItems.Add(new MenuItem(""));
        Comando("Apagar trecho...", C3DCommands.Pavimento.Apagar);
        menu.MenuItems.Add(raiz);
        return menu;
    }
}
