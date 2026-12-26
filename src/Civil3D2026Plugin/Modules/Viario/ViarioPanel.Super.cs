using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WC = System.Windows.Controls;
using WI = System.Windows.Input;
using WM = System.Windows.Media;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Superelevacao no painel: a seta que se puxa na curva da vista 3D, as pontas da transicao, a ficha da curva e a tabela
/// das curvas de um eixo.
/// </summary>
internal sealed partial class ViarioPanel
{
    /// <summary>Quanto a seta sobe na vista para cada 1% de taxa (px).</summary>
    private const double AlturaPorCento = 12.0;

    /// <summary>Ponta da transicao que se arrasta na vista 3D.</summary>
    private sealed record PontaPega(CurvaPega Curva, PontaSuper Ponta);

    /// <summary>Curva sendo mudada na vista 3D, a superelevacao como esta ficando (nula = sem ela) e a ponta arrastada (nula = a taxa).</summary>
    private (CurvaPega Curva, AxisEvent? Novo, PontaSuper? Ponta)? _mudaSuper;

    /// <summary>Curvas da rede que esta na vista 3D.</summary>
    private (ViarioRelevo Relevo, List<CurvaPega> Curvas)? _curvas3D;

    // ------------------------------------------------------------------
    // Alcas na vista 3D
    // ------------------------------------------------------------------

    /// <summary>
    /// No bordo de fora de cada curva: a seta da taxa no meio dela, apagada nas curvas sem superelevacao, e um quadradinho em
    /// cada estaca da transicao.
    /// </summary>
    private IEnumerable<Alca3D> AlcasDaSuper(Rede3D rede)
    {
        ViarioRelevo relevo = rede.Relevo;
        if (_curvas3D is not (ViarioRelevo dela, var curvas) || !ReferenceEquals(dela, relevo))
        {
            curvas = relevo.Rede.Axes.SelectMany(a => ViarioSuper.Listar(a, relevo.Opcoes.Pista)).ToList();
            _curvas3D = (relevo, curvas);
        }

        string? escolhida = _current?.Data is (AxisInput _, AxisEvent { Kind: AxisEventKind.Superelevacao } ev) ? ev.Serialize() : null;
        foreach (CurvaPega c in curvas)
        {
            string eixo = c.Eixo.Key;
            bool mudando = _mudaSuper is (CurvaPega m, _, _) && m.Eixo.Key == eixo && m.Curva == c.Curva;
            Alca3D Em(double s, string texto, object dado, bool quente) => new(relevo.Lugar(eixo, c.Curva.Fora, EdgeLevel.Pista, s),
                relevo.Linha(eixo, c.Curva.Fora, EdgeLevel.Pista, s), texto, dado, quente);

            if (rede.Malha.NaJanela(eixo, c.Curva.Meio) && (c.Super is not null || mudando || _aoVivo is null))
            {
                yield return Em(c.Curva.Meio, ViarioSuper.Rotulo(c), c, mudando && _mudaSuper?.Ponta is null) with
                {
                    Haste = (c.Super?.Taxa ?? 0) * 100.0 * AlturaPorCento,
                    Apagada = c.Super is null,
                    EscalaMinima = c.Super is null ? Math.Max(2.5, 60.0 / c.Curva.Comprimento) : 1.2
                };
            }

            if (c.Super is not SuperDaCurva s)
                continue;
            foreach (PontaSuper ponta in Enum.GetValues<PontaSuper>())
            {
                double estaca = ViarioSuper.EstacaDa(s, ponta);
                bool esta = mudando && _mudaSuper?.Ponta == ponta;
                if (rede.Malha.NaJanela(eixo, estaca) && (esta || !ViarioSuper.Emendada(relevo.Super(eixo), s, ponta)))
                {
                    yield return Em(estaca, ViarioSuper.Rotulo(s, ponta), new PontaPega(c, ponta), esta) with
                    {
                        EscalaMinima = escolhida is not null && escolhida == c.Gravado?.Serialize() ? 1.2 : 3.0
                    };
                }
            }
        }
    }

    /// <summary>A seta da taxa foi puxada ate esta altura da via (px).</summary>
    private void ErgueuAlca(Alca3D alca, double altura)
    {
        if (alca.Dado is not CurvaPega pega || !PodeMudar())
            return;
        CurvaPega c = _mudaSuper?.Curva ?? pega;
        double taxa = Math.Round(altura / AlturaPorCento / 100.0 / ViarioSuper.Passo) * ViarioSuper.Passo;
        PreviaDaSuper(c, ViarioSuper.ComTaxa(c, Math.Clamp(taxa, 0, ViarioSuper.TaxaMaxima)));
    }

    private void MoveuPonta(PontaPega pega, V2 p)
    {
        if (!PodeMudar())
            return;
        CurvaPega c = _mudaSuper?.Curva ?? pega.Curva;
        PreviaDaSuper(c, ViarioSuper.ComPonta(c, pega.Ponta, p), pega.Ponta);
    }

    private void ClicouSuper(Alca3D alca, SW.Rect area)
    {
        if (!PodeMudar())
            return;
        if (alca.Dado is PontaPega ponta)
            PedirPonta(ponta, area);
        else if (alca.Dado is CurvaPega c)
            PedirTaxa(c, area);
    }

    private void PedirTaxa(CurvaPega c, SW.Rect area) =>
        PedirValor3D(area, c.Taxa * 100.0, "Taxa da superelevacao (%). 0 = sem superelevacao.", ViarioSuper.Passo * 100.0, 0.0,
            v => PreviaDaSuper(c, ViarioSuper.ComTaxa(c, v / 100.0)), v => GravarSuper(c, ViarioSuper.ComTaxa(c, v / 100.0)),
            ViarioSuper.TaxaMaxima * 100.0, "%", proposta: c.Super is null);

    private void PedirPonta(PontaPega pega, SW.Rect area)
    {
        string onde = pega.Ponta switch { PontaSuper.Inicio => "antes da curva", PontaSuper.Fim => "depois da curva", _ => "dentro da curva" };
        AxisEvent Com(double v) => ViarioSuper.ComMedida(pega.Curva, pega.Ponta, v);
        PedirValor3D(area, ViarioSuper.MedidaDa(pega.Curva.Super!, pega.Ponta), $"Transicao {onde} (m).", 1.0, 0.0,
            v => PreviaDaSuper(pega.Curva, Com(v), pega.Ponta), v => GravarSuper(pega.Curva, Com(v)));
    }

    /// <summary>A rede com a curva assim, so na vista.</summary>
    private void PreviaDaSuper(CurvaPega c, AxisEvent? novo, PontaSuper? ponta = null)
    {
        if (_mudaSuper is (_, var antes, _) && antes?.Serialize() == novo?.Serialize())
            return;
        _mudaSuper = (c, novo, ponta);
        if (ponta is null)
            CorteNaEstaca(c.Eixo, c.Curva.Meio);
        AoVivo(_result.ComSuper(c.Eixo.Key, c.Gravado, novo));
    }

    private void GravarSuper(CurvaPega c, AxisEvent? novo)
    {
        if (c.Gravado?.Serialize() == novo?.Serialize())
            LargarPrevia();
        else
            TrocarElemento(c.Eixo.Key, c.Gravado, novo, "Superelevacao gravada.", () => ContarCurva(c));
    }

    /// <summary>Como a curva ficou, numa linha.</summary>
    private string ContarCurva(CurvaPega antes) => _axes.FirstOrDefault(a => a.Key == antes.Eixo.Key) is AxisInput a &&
        ViarioSuper.Listar(a, _relevoOpcoes.Pista).MinBy(c => Math.Abs(c.Curva.Meio - antes.Curva.Meio)) is CurvaPega ficou ? ViarioSuper.Contar(ficou) : "";

    // ------------------------------------------------------------------
    // Menu do 3D
    // ------------------------------------------------------------------

    /// <summary>O que o botao direito oferece em cima de uma curva ou das alcas dela.</summary>
    private void MenuDaSuper(WC.ContextMenu menu, Func<string, Action, WC.MenuItem> item)
    {
        if (_aoVivo is not null)
            return;
        Alca3D? alca = _vista3D.AlcaSobre;
        CurvaPega? c = alca?.Dado switch
        {
            CurvaPega dela => dela,
            PontaPega ponta => ponta.Curva,
            null when _sob3D is V2 p => ViarioSuper.Pegar(_axes, p, 0.0, 0.0, _relevoOpcoes.Pista),
            _ => null
        };
        if (c is null)
            return;

        SW.Rect area = alca is not null ? _vista3D.LugarDe(alca) : new SW.Rect(WI.Mouse.GetPosition(_vista3D), new SW.Size(1, 1));
        void Mudar(string texto, Action acao) => menu.Items.Add(item(texto, Logo(() =>
        {
            if (PodeMudar())
                acao();
        })));

        menu.Items.Add(new WC.MenuItem { Header = $"Curva de {ViarioSuper.Nome(c.Curva)}, {AxisLabel(c.Eixo.Key)}", IsEnabled = false });
        if (c.Super is null)
        {
            Mudar($"Superelevar com {ViarioSuper.Porcento(c.Taxa, false)}", () => GravarSuper(c, ViarioSuper.ComTaxa(c, c.Taxa)));
            Mudar("Superelevar com outra taxa...", () => PedirTaxa(c, area));
        }
        else
        {
            Mudar("Taxa...", () => PedirTaxa(c, area));
            if (c.Pedida > 0 && Math.Abs(c.Pedida - c.Super.Taxa) > 1e-6)
                Mudar("Taxa da norma: " + ViarioSuper.Porcento(c.Pedida, false), () => GravarSuper(c, ViarioSuper.ComTaxa(c, c.Pedida)));
            if (alca?.Dado is PontaPega ponta)
                Mudar("Medida desta ponta da transicao...", () => PedirPonta(ponta, area));
            if (c.Gravado is { Entrada: not null } or { Saida: not null })
                Mudar("Transicao automatica", () => GravarSuper(c, ViarioSuper.ComTransicao(c.Gravado!, null, null)));
            Mudar("Apagar superelevacao", () => GravarSuper(c, null));
            menu.Items.Add(item("Ver na lista", () => MostrarNaLista(c.Eixo.Key, c.Gravado!)));
        }

        menu.Items.Add(new WC.Separator());
    }

    // ------------------------------------------------------------------
    // Ficha da curva
    // ------------------------------------------------------------------

    private static string Percentual(double taxa) => N(taxa * 100.0);

    /// <summary>De onde veio a transicao de uma curva.</summary>
    private static string OrigemDaTransicao(AxisEvent ev) => (ev.Entrada, ev.Saida) switch
    {
        (null, null) => "automatica",
        (not null, not null) => "digitada",
        (not null, null) => "entrada digitada, saida automatica",
        _ => "entrada automatica, saida digitada"
    };

    /// <summary>As recomendacoes da curva deste elemento (o eixo pode ter varias).</summary>
    private IEnumerable<Hint> AvisosDaSuper(AxisInput a, AxisEvent ev)
    {
        string texto = ev.Serialize();
        SuperDaCurva? s = ViarioSuper.Listar(a, _relevoOpcoes.Pista).FirstOrDefault(c => c.Gravado?.Serialize() == texto)?.Super;
        double de = (s?.Inicio ?? ev.S) - 1.0, ate = (s?.Fim ?? ev.S) + 1.0;
        return HintsOf(a.Key).Where(h => h.Topic == "Elemento" && h.Message.StartsWith(KindName(ev.Kind), StringComparison.Ordinal) &&
                                         h.Where is V2 p && a.Path.Project(p).S is double onde && onde >= de && onde <= ate);
    }

    private void ShowSuper(AxisInput a, AxisEvent ev)
    {
        Category("Elemento");
        Prop("Tipo", KindName(ev.Kind));
        Prop("Eixo", AxisLabel(a.Key));
        void Remover() => Act("Remover elemento", () =>
        {
            _selectedRow = null;
            TrocarElemento(a.Key, ev, null, "Superelevacao removida.");
        });

        string texto = ev.Serialize();
        if (ViarioSuper.Listar(a, _relevoOpcoes.Pista).FirstOrDefault(x => x.Gravado?.Serialize() == texto) is not { Super: SuperDaCurva s } c)
        {
            Prop("Curva", $"nenhuma: era de R {N(ev.Width)} m");
            Prop("Taxa", ViarioSuper.Porcento(ev.Taxa, false));
            Box2 onde = EventBox(a, ev);
            Act("Zoom", () => ZoomTo(onde), true);
            Remover();
            _render = () => RenderMap(onde, sh => sh.Marker(EventPoint(a, ev)));
            return;
        }

        Prop("Curva", $"{ViarioSuper.Nome(c.Curva)}, {N(c.Curva.Comprimento)} m");
        Prop("Estacas", $"{Estaca(c.Curva.S0, true)} a {Estaca(c.Curva.S1, true)}");
        EditProp("SuperTaxa", "Taxa (%)", Percentual(s.Taxa)).ToolTip = "Caimento da pista inteira na curva, do bordo de fora para o de dentro. 0 = sem superelevacao.";
        Prop("Norma", ViarioSuper.Norma(c));
        Prop("Atende ate", $"{N(ViarioSuper.Atende(c.Curva.Raio, s.Taxa), 0)} km/h");

        Category("Transicao (m)");
        GPath trecho = a.Path.Sub(s.Inicio, s.Fim);
        void Desenha(double? estaca) => _render = () => RenderMap(trecho.Bounds().Inflate(a.Section.TotalWidth), sh =>
        {
            sh.Highlight(trecho.Segs);
            if (estaca is double x)
                sh.Marker(a.Path.PointAt(x));
        });

        void Medida(PontaSuper ponta, string rotulo, string nomeNoCivil)
        {
            WC.TextBox caixa = EditProp("Super" + ponta, rotulo, N(ViarioSuper.MedidaDa(s, ponta)));
            caixa.ToolTip = nomeNoCivil;
            caixa.GotKeyboardFocus += (_, _) =>
            {
                Desenha(ViarioSuper.EstacaDa(s, ponta));
                _render?.Invoke();
            };
        }

        Medida(PontaSuper.Inicio, "Entrada, antes da curva", "End normal crown: onde a secao comeca a girar.");
        Medida(PontaSuper.CheiaDe, "Entrada, dentro da curva", "Begin full super: onde a taxa cheia comeca.");
        Medida(PontaSuper.CheiaAte, "Saida, dentro da curva", "End full super: onde a taxa cheia termina.");
        Medida(PontaSuper.Fim, "Saida, depois da curva", "Begin normal crown: onde a secao volta ao caimento normal.");
        Prop("Origem", OrigemDaTransicao(ev));

        Category("Caimentos");
        Action<int, int, SW.UIElement> Celula = Tabela(_props, 1.1, 0.8, 0.8, 1.6);
        Celula(0, 0, Rotulo("Estaca"));
        Celula(0, 1, Rotulo("LE", "Lado esquerdo do eixo; negativo = desce do eixo para o bordo."));
        Celula(0, 2, Rotulo("LD", "Lado direito do eixo; negativo = desce do eixo para o bordo."));
        Celula(0, 3, Rotulo("Superelevation"));
        List<EstacaSuper> estacas = SuperDoEixo.Calcular(a, _relevoOpcoes.Pista).Estacas.Where(e => e.S >= s.Inicio - 0.02 && e.S <= s.Fim + 0.02).ToList();
        WC.TextBlock Valor(string v) => new() { Text = v, Margin = new SW.Thickness(4, 2, 4, 2), Foreground = T.Text };
        for (int i = 0; i < estacas.Count; i++)
        {
            Celula(i + 1, 0, Valor(Estaca(estacas[i].S, true)));
            Celula(i + 1, 1, Valor(ViarioSuper.Porcento(-estacas[i].Esquerda)));
            Celula(i + 1, 2, Valor(ViarioSuper.Porcento(-estacas[i].Direita)));
            Celula(i + 1, 3, Valor(estacas[i].Nome));
        }

        LinhasDeElevacao(() => RampasNoNivel(a, estacas));

        Act("Aplicar", () => AplicarSuper(c), true);
        if (c.Pedida > 0 && Math.Abs(c.Pedida - s.Taxa) > 1e-6)
            Act("Taxa da norma", () => GravarSuper(c, ViarioSuper.ComTaxa(c, c.Pedida)), dica: ViarioSuper.Norma(c) + " numa curva deste raio.");
        if (ev.Entrada is not null || ev.Saida is not null)
            Act("Transicao automatica", () => GravarSuper(c, ViarioSuper.ComTransicao(ev, null, null)), dica: "Volta ao comprimento que a velocidade e a largura da via pedem.");
        Act("Zoom", () => ZoomTo(trecho.Bounds().Inflate(a.Section.TotalWidth)));
        Remover();
        Desenha(null);
    }

    /// <summary>Onde um lado da pista fica sem caimento, a agua so sai pela rampa da via.</summary>
    private IEnumerable<(string Rotulo, string Valor)> RampasNoNivel(AxisInput a, List<EstacaSuper> estacas)
    {
        const double pouca = 0.005;
        if (!_3dLigado || _vista3D.Rede?.Relevo is not { TemElevacao: true } relevo || !ReferenceEquals(relevo.Rede, _result))
            yield break;
        foreach (EstacaSuper e in estacas.Where(e => e.Tipo == EstacaCritica.LevelCrown))
        {
            double de = Math.Max(e.S - 1.0, 0), ate = Math.Min(e.S + 1.0, a.Path.Length), rampa = Math.Abs(relevo.Eixo(a.Key, ate) - relevo.Eixo(a.Key, de)) / Math.Max(ate - de, 0.01);
            yield return ("Rampa no Level crown", $"{N(rampa * 100.0, 1)}% na estaca {Estaca(e.S, true)}" + (rampa < pouca ? ": pouca para escoar (minimo 0.5%)" : ""));
        }
    }

    private void AplicarSuper(CurvaPega c)
    {
        SuperDaCurva s = c.Super!;
        double? taxa = LerTaxa((WC.TextBox)_fields["SuperTaxa"]);
        double?[] medidas = Enum.GetValues<PontaSuper>().Select(p => Number("Super" + p)).ToArray();
        if (taxa is null || medidas.Any(m => m is null))
        {
            Say($"Corrija os valores em vermelho (taxa de 0 a {Percentual(ViarioSuper.TaxaMaxima)}%).");
            return;
        }

        // Campo que ficou como estava: a transicao automatica continua automatica.
        TransicaoSuper? Lida(bool entrada, TransicaoSuper tem, TransicaoSuper? gravada, double fora, double dentro) =>
            N(fora) == N(tem.Fora) && N(dentro) == N(tem.Dentro) ? gravada : ViarioSuper.NoQueCabe(c, entrada, new TransicaoSuper(fora, dentro));

        AxisEvent? novo = Percentual(taxa.Value) == Percentual(s.Taxa) ? s.Evento : ViarioSuper.ComTaxa(c, taxa.Value);
        if (novo is not null)
        {
            novo = ViarioSuper.ComTransicao(novo, Lida(true, s.Entrada, s.Evento.Entrada, medidas[0]!.Value, medidas[1]!.Value),
                Lida(false, s.Saida, s.Evento.Saida, medidas[3]!.Value, medidas[2]!.Value));
        }

        if (novo?.Serialize() == s.Evento.Serialize())
            Say("Nada mudou.");
        else
            GravarSuper(c, novo);
    }

    /// <summary>Taxa digitada em %; nula (e em vermelho) fora do que se aceita.</summary>
    private double? LerTaxa(WC.TextBox caixa)
    {
        bool leu = double.TryParse(caixa.Text.Trim().TrimEnd('%', ' ').Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) &&
                   v >= 0 && v <= ViarioSuper.TaxaMaxima * 100.0;
        caixa.Foreground = leu ? T.Text : WM.Brushes.Red;
        return leu ? v / 100.0 : null;
    }

    // ------------------------------------------------------------------
    // Aba do eixo: as curvas dele
    // ------------------------------------------------------------------

    /// <summary>Todas as curvas de um eixo, com a taxa de cada uma para digitar.</summary>
    private SW.UIElement CurvasDoEixo(AxisInput a, List<CurvaPega> curvas)
    {
        WC.StackPanel lista = new();
        Action<int, int, SW.UIElement> Celula = Tabela(lista, 1.3, 1.6, 1.5, 0.8, 1.3);
        Celula(0, 0, Rotulo("Curva"));
        Celula(0, 1, Rotulo("Estacas"));
        Celula(0, 2, Rotulo("Norma", "Taxa que a velocidade da secao pede no raio da curva."));
        Celula(0, 3, Rotulo("Taxa (%)", "0 = sem superelevacao."));
        Celula(0, 4, Rotulo("Transicao (m)", "Entrada e saida; na ficha de cada curva se muda ponta por ponta."));
        List<WC.TextBox> taxas = new();
        for (int i = 0; i < curvas.Count; i++)
        {
            CurvaPega c = curvas[i];
            WC.TextBlock Texto(string v) => new() { Text = v, Margin = new SW.Thickness(4, 2, 4, 2), Foreground = T.Text };
            Celula(i + 1, 0, Texto(ViarioSuper.Nome(c.Curva)));
            Celula(i + 1, 1, Texto($"{Estaca(c.Curva.S0, true)} a {Estaca(c.Curva.S1, true)}"));
            Celula(i + 1, 2, Texto(ViarioSuper.Norma(c)));
            WC.TextBox caixa = CaixaDeTabela(Percentual(c.Super?.Taxa ?? 0));
            string gravada = caixa.Text;
            caixa.TextChanged += (_, _) => caixa.FontWeight = caixa.Text.Trim() == gravada ? SW.FontWeights.Normal : SW.FontWeights.Bold;
            caixa.GotKeyboardFocus += (_, _) =>
            {
                GPath trecho = a.Path.Sub(c.Super?.Inicio ?? c.Curva.S0, c.Super?.Fim ?? c.Curva.S1);
                _render = () => RenderMap(trecho.Bounds().Inflate(a.Section.TotalWidth + 10), sh => sh.Highlight(trecho.Segs));
                _render();
            };
            taxas.Add(caixa);
            Celula(i + 1, 3, caixa);
            Celula(i + 1, 4, Texto(c.Super is SuperDaCurva s
                ? $"{N(s.Entrada.Comprimento)} e {N(s.Saida.Comprimento)}" + (OrigemDaTransicao(s.Evento) == "automatica" ? "" : ", digitada") : "-"));
        }

        WC.WrapPanel botoes = new() { Margin = new SW.Thickness(4) };
        void Botao(string texto, string dica, Action acao, bool principal = false)
        {
            WC.Button b = new()
            {
                Content = texto, ToolTip = dica, Margin = new SW.Thickness(0, 0, 4, 4), Padding = new SW.Thickness(8, 2, 8, 2),
                FontWeight = principal ? SW.FontWeights.Bold : SW.FontWeights.Normal
            };
            b.Click += (_, _) => acao();
            botoes.Children.Add(b);
        }

        Botao("Aplicar", "Grava as taxas que mudaram (em negrito) e refaz a rede.", () => AplicarCurvas(a, curvas, taxas), true);
        Botao("Preencher com a norma", "Poe na tabela a taxa que cada curva pede; so vale depois de Aplicar.", () =>
        {
            for (int i = 0; i < curvas.Count; i++)
            {
                if (curvas[i].Pedida > 0)
                    taxas[i].Text = Percentual(curvas[i].Pedida);
            }

            Say(curvas.All(c => c.Pedida <= 0) ? "Nenhuma curva deste eixo pede superelevacao."
                : taxas.Any(t => t.FontWeight == SW.FontWeights.Bold) ? "Confira as taxas em negrito e use Aplicar." : "As curvas ja estao com a taxa da norma.");
        });

        WC.DockPanel dock = new();
        WC.DockPanel.SetDock(botoes, WC.Dock.Bottom);
        dock.Children.Add(botoes);
        dock.Children.Add(new WC.ScrollViewer { Content = lista, VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto });
        return dock;
    }

    private void AplicarCurvas(AxisInput a, List<CurvaPega> curvas, List<WC.TextBox> taxas)
    {
        if (AcApp.DocumentManager?.MdiActiveDocument is not Document doc)
            return;
        List<(AxisEvent? Antes, AxisEvent? Novo)> trocas = new();
        bool certo = true;
        for (int i = 0; i < curvas.Count; i++)
        {
            if (LerTaxa(taxas[i]) is not double taxa)
                certo = false;
            else if (Percentual(taxa) != Percentual(curvas[i].Super?.Taxa ?? 0))
                trocas.Add((curvas[i].Gravado, ViarioSuper.ComTaxa(curvas[i], taxa)));
        }

        if (!certo)
        {
            Say($"Corrija os valores em vermelho (de 0 a {Percentual(ViarioSuper.TaxaMaxima)}%).");
            return;
        }

        if (trocas.Count == 0)
        {
            Say("Nada mudou.");
            return;
        }

        int feitas = 0;
        Edit($"Superelevacao gravada em {trocas.Count} curva(s).", _ => ViarioElementCommands.ModifyAxisEvents(doc, a.Key,
            eventos => feitas = trocas.Count(t => ViarioPontos.Trocar(eventos, t.Antes, t.Novo))));
        if (feitas < trocas.Count && !_status.Text.Contains("Erro:", StringComparison.Ordinal))
            Say($"{feitas} de {trocas.Count} curva(s) gravada(s): as outras mudaram no desenho.");
    }
}
