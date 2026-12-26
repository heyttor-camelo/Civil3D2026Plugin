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
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Pontos de alargamento no painel: os quadradinhos que se arrastam na vista 3D, a medida digitada em cima deles e a
/// ficha do elemento, com os pontos numa tabela.
/// </summary>
internal sealed partial class ViarioPanel
{
    /// <summary>A largura arrastada no 3D anda de 5 em 5 cm.</summary>
    private const double PassoDaLargura = 0.05;

    private const string OutroComando = "Termine ou cancele o comando em andamento no desenho.";

    /// <summary>Ponto sendo mudado na vista 3D, e o alargamento como esta ficando (nulo = sem ele).</summary>
    private (PontoPego Pego, AxisEvent? Novo)? _muda3D;

    /// <summary>As previas ja pedidas: a vista mostra uma delas, nem sempre a ultima.</summary>
    private readonly HashSet<AxisEvent> _previas3D = new();

    /// <summary>A propria vista 3D esta mudando a rede: a camera fica parada.</summary>
    private bool Edita3D => _muda3D is not null || _edicao3D.Children.Count > 0;

    // ------------------------------------------------------------------
    // Alcas na vista 3D
    // ------------------------------------------------------------------

    private List<Alca3D> Alcas3D(Rede3D rede)
    {
        List<Alca3D> lista = new();
        foreach (ContornoInfo c in rede.Relevo.Rede.Contornos)
        {
            bool mudando = _previas3D.Contains(c.Evento);
            for (int i = 0; i < c.Pontos.Count; i++)
            {
                PontoContorno p = c.Pontos[i];
                if (rede.Janela is Box2 j && !j.Intersects(Box2.Empty.Add(p.P)))
                    continue;
                string raio = "   R " + N(p.RaioUsado) + (p.RaioUsado < p.Raio - 0.01 ? $" (pedido {N(p.Raio)})" : "");
                lista.Add(new Alca3D(p.P, TopoDoMeioFio(rede.Relevo, c.AxisKey, c.Side, p.S), ViarioPontos.Rotulo(c.Evento, i, p.S) + raio, (c, i),
                    mudando && i == _muda3D?.Pego.Indice));
            }
        }

        return lista;
    }

    private static double TopoDoMeioFio(ViarioRelevo relevo, string eixo, int lado, double s) =>
        relevo.Linha(eixo, lado, EdgeLevel.FaceMF, s) + relevo.AlturaMeioFio(eixo, lado);

    /// <summary>O ponto de uma alca, para mudar; nulo com um comando em andamento no desenho.</summary>
    private PontoPego? PegarAlca(Alca3D alca)
    {
        if (_muda3D is null && (_aoVivo is not null || AcApp.DocumentManager?.MdiActiveDocument?.CommandInProgress is { Length: > 0 }))
        {
            Say(OutroComando);
            return null;
        }

        return alca.Dado switch
        {
            PontoPego novo => novo,
            (ContornoInfo c, int i) => ViarioPontos.Pegar(_result, c, i),
            _ => null
        };
    }

    private void MoveuAlca(Alca3D alca, V2 p)
    {
        if ((_muda3D?.Pego ?? PegarAlca(alca)) is not PontoPego pego)
            return;
        (double u, double largura) = ViarioPontos.Medir(pego, p, PassoDaLargura);
        PreviaDoPonto(pego, ViarioPontos.Mover(pego, u, largura));
    }

    private void SoltouAlca(Alca3D alca, bool gravar)
    {
        if (_muda3D is not (PontoPego pego, var novo))
            return;
        if (gravar)
            GravarPonto(pego, novo);
        else
            LargarPonto();
    }

    private void ClicouAlca(Alca3D alca, SW.Rect area)
    {
        if (PegarAlca(alca) is PontoPego pego)
            PedirMedida(pego, area);
    }

    /// <summary>A rede com o ponto noutro lugar, so na vista.</summary>
    private void PreviaDoPonto(PontoPego pego, AxisEvent novo)
    {
        if (_muda3D is (_, AxisEvent antes) && antes.Serialize() == novo.Serialize())
            return;
        _muda3D = (pego, novo);
        _previas3D.Add(novo);
        try
        {
            AoVivo(ViarioEngine.Compute(ViarioPreview.Near(ViarioPontos.Trocar(_axes, pego, novo), ViarioPontos.LugarDe(pego, novo.Pontos[pego.Indice])), _engine));
        }
        catch (Exception ex)
        {
            PluginLog.Erro("Viario", "Previa do alargamento no 3D", ex);
        }
    }

    /// <summary>Desiste da mudanca: a vista volta para a rede gravada.</summary>
    private void LargarPonto()
    {
        LargarAoVivo();
        Agendar3D();
    }

    private void GravarPonto(PontoPego pego, AxisEvent? novo)
    {
        novo = ViarioPontos.OuNada(novo);
        if (pego.Gravado is null && novo is null)
        {
            LargarPonto();
            Say("Sem largura a mais: nenhum alargamento criado.");
        }
        else if (novo is not null && pego.Gravado?.Serialize() == novo.Serialize())
        {
            LargarPonto();
        }
        else if (novo is { Cabe: false })
        {
            LargarPonto();
            Say("Este alargamento ja tem todos os pontos que cabem nele.");
        }
        else
        {
            TrocarPontos(pego.Eixo.Key, pego.Gravado, novo, "Alargamento gravado.", () => ViarioPontos.Contar(_result, pego, novo));
        }
    }

    /// <summary>Troca o alargamento no eixo (sem o novo, ele sai) e refaz a rede.</summary>
    private void TrocarPontos(string eixo, AxisEvent? antes, AxisEvent? novo, string oque, Func<string>? depois = null)
    {
        if (AcApp.DocumentManager?.MdiActiveDocument is not Document doc)
            return;
        bool? achou = null;
        Edit(oque, _ => ViarioElementCommands.ModifyAxisEvents(doc, eixo, eventos => achou = ViarioPontos.Trocar(eventos, antes, novo)));
        if (achou == false)
            Say("O alargamento mudou no desenho: nada foi gravado.");
        else if (achou == true && depois is not null && !_status.Text.Contains("Erro:", StringComparison.Ordinal))
            Say(depois());
    }

    // ------------------------------------------------------------------
    // Medida e raio digitados no 3D
    // ------------------------------------------------------------------

    /// <summary>Largura do ponto; numa ponta, a distancia dela ate o ponto vizinho.</summary>
    private void PedirMedida(PontoPego pego, SW.Rect area)
    {
        IReadOnlyList<PontoBordo> p = pego.Evento.Pontos;
        AxisEvent Com(double v) => pego.Ponta ? ViarioPontos.MoverPonta(pego, v) : ViarioPontos.Mover(pego, pego.Ponto.U, v);
        double atual = !pego.Ponta ? pego.Ponto.Largura : Math.Abs(pego.Ponto.U - p[pego.Indice == 0 ? 1 : pego.Indice - 1].U);
        PedirValor3D(area, atual, pego.Ponta ? "Distancia ate o ponto vizinho (m)." : "Largura a mais (m).", pego.Ponta ? 1.0 : 0.25, pego.Ponta ? ViarioPontos.Folga : 0.0,
            v => PreviaDoPonto(pego, Com(v)), v => GravarPonto(pego, Com(v)));
    }

    private void PedirRaio(PontoPego pego, SW.Rect area) =>
        PedirValor3D(area, pego.Ponto.Raio, "Raio da concordancia, medido na face do meio-fio (m). 0 = canto vivo.", 0.5, 0.0,
            v => PreviaDoPonto(pego, ViarioPontos.ComRaio(pego, v).Evento), v => GravarPonto(pego, ViarioPontos.ComRaio(pego, v).Evento));

    /// <summary>
    /// Caixa de um valor por cima da vista 3D, com a previa enquanto se digita. Enter grava; Esc, ou um clique fora, desiste.
    /// </summary>
    /// <param name="gravar">So e chamado com o valor diferente; a previa fica na tela ate a rede gravada chegar.</param>
    private void PedirValor3D(SW.Rect area, double atual, string oque, double passo, double minimo, Action<double> previa, Action<double> gravar)
    {
        FecharEdicao3D();
        WC.TextBox caixa = new()
        {
            Text = N(atual), Width = 54, Padding = new SW.Thickness(3, 1, 3, 1), Background = T.Input, Foreground = T.Text, BorderBrush = HighlightBrush,
            CaretBrush = T.Text, FontFamily = MonoFont, ToolTip = $"{oque} Enter grava, Esc cancela, a roda do mouse muda de {N(passo)} em {N(passo)} m."
        };

        double? Valor() => double.TryParse(caixa.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v is >= 0 and <= 500 ? v : null;

        bool fechada = false;
        void Fechar()
        {
            if (fechada)
                return;
            fechada = true;
            FecharEdicao3D();
            if (_aoVivo is not null)
                LargarPonto();
        }

        caixa.TextChanged += (_, _) =>
        {
            if (!fechada && Valor() is double v)
                previa(v);
        };
        caixa.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            caixa.Text = N(Math.Max(minimo, Math.Round(((Valor() ?? atual) + (e.Delta > 0 ? passo : -passo)) / passo) * passo));
            caixa.SelectAll();
        };
        caixa.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == WI.Key.Escape)
            {
                e.Handled = true;
                Fechar();
            }
            else if (e.Key == WI.Key.Enter)
            {
                e.Handled = true;
                if (Valor() is not double v)
                {
                    Say("Valor invalido.");
                    return;
                }

                fechada = true;
                FecharEdicao3D();
                if (Math.Abs(v - atual) > 1e-6)
                    gravar(v);
                else
                    LargarPonto();
            }
        };
        caixa.LostKeyboardFocus += (_, _) => Fechar();

        double x = Math.Clamp(area.X - 4, 2, Math.Max(2, _vista3D.ActualWidth - 60)), y = Math.Clamp(area.Y - 2, 2, Math.Max(2, _vista3D.ActualHeight - 26));
        _edicao3D.Children.Add(caixa.At(x, y));
        caixa.Focus();
        WI.Keyboard.Focus(caixa);
        caixa.SelectAll();
    }

    private void FecharEdicao3D()
    {
        _edicao3D.Children.Clear();
        if (_vista3D.Editando is null)
            return;
        _vista3D.Editando = null;
        _vista3D.InvalidateVisual();
    }

    // ------------------------------------------------------------------
    // Menu do 3D
    // ------------------------------------------------------------------

    /// <summary>O que o botao direito oferece em cima de um ponto ou do meio-fio.</summary>
    private void MenuDosPontos(WC.ContextMenu menu, Func<string, Action, WC.MenuItem> item)
    {
        // Depois de o menu fechar e devolver o foco.
        Action Logo(Action acao) => () => Dispatcher.BeginInvoke(acao, WT.DispatcherPriority.Input);

        if (_aoVivo is not null)
            return;
        if (_vista3D.AlcaSobre is Alca3D alca && alca.Dado is (ContornoInfo c, int i))
        {
            SW.Rect area = _vista3D.LugarDe(alca);
            WC.MenuItem Mudar(string texto, Action<PontoPego> acao) => item(texto, Logo(() =>
            {
                if (PegarAlca(alca) is PontoPego pego)
                    acao(pego);
            }));

            bool ponta = i == 0 || i == c.Pontos.Count - 1;
            menu.Items.Add(new WC.MenuItem { Header = (ponta ? "Ponta do alargamento" : "Ponto de alargamento") + ", " + AxisLabel(c.AxisKey), IsEnabled = false });
            menu.Items.Add(Mudar(ponta ? "Distancia ate o vizinho..." : "Largura...", pego => PedirMedida(pego, area)));
            menu.Items.Add(Mudar("Raio da concordancia...", pego => PedirRaio(pego, area)));
            if (!ponta && c.Pontos.Count > 3)
                menu.Items.Add(Mudar("Apagar ponto", pego => GravarPonto(pego, ViarioPontos.SemPonto(pego))));
            menu.Items.Add(Mudar("Apagar alargamento", pego => GravarPonto(pego, null)));
            menu.Items.Add(item("Ver na lista", () => MostrarNaLista(c)));
            menu.Items.Add(new WC.Separator());
        }
        else if (_sob3D is V2 p && _vista3D.Rede is Rede3D rede && ViarioPontos.Pegar(_result, p, 0.0, Math.Max(1.5, 14.0 / _vista3D.Escala)) is { Existe: false } novo)
        {
            menu.Items.Add(item(novo.Gravado is null ? "Alargar o meio-fio aqui" : "Novo ponto no alargamento", Logo(() =>
            {
                Alca3D nova = new(novo.Lugar, TopoDoMeioFio(rede.Relevo, novo.Eixo.Key, novo.Lado, novo.Estaca), "", novo);
                if (PegarAlca(nova) is null)
                    return;
                _vista3D.Seguir(nova);
                Say("Leve o ponto ate onde o meio-fio deve ir e clique. Esc desiste.");
            })));
            menu.Items.Add(new WC.Separator());
        }
    }

    private void MostrarNaLista(ContornoInfo c)
    {
        SelectCategory("ELEMENTOS");
        string texto = c.Evento.Serialize();
        if (_list.Items.OfType<Row>().FirstOrDefault(r => r.Data is ValueTuple<AxisInput, AxisEvent> x && x.Item1.Key == c.AxisKey && x.Item2.Serialize() == texto) is not Row linha)
            return;
        _list.SelectedItem = linha;
        _list.ScrollIntoView(linha);
    }

    // ------------------------------------------------------------------
    // Ficha do alargamento por pontos
    // ------------------------------------------------------------------

    private static string LadoDoEixo(AxisEvent ev) => ev.Side > 0 ? "LE do eixo" : "LD do eixo";

    /// <summary>Tabela dos pontos: estaca, largura a mais e raio, um por linha.</summary>
    private void ShowPontos(AxisInput a, AxisEvent ev)
    {
        ContornoInfo? c = _result.Contornos.FirstOrDefault(x => x.AxisKey == a.Key && ReferenceEquals(x.Evento, ev)) ??
                          _result.Contornos.FirstOrDefault(x => x.AxisKey == a.Key && x.Evento.Serialize() == ev.Serialize());
        double ancora = c?.Ancora ?? ev.S;
        List<V2> lugares = c is not null
            ? c.Pontos.Select(p => p.P).ToList()
            : ev.Pontos.Select(p => a.Path.PointAt(a.Path.Wrap(ancora + p.U))).ToList();

        Category("Elemento");
        Prop("Tipo", KindName(ev.Kind));
        Prop("Eixo", AxisLabel(a.Key));
        Prop("Lado", LadoDoEixo(ev));
        Prop("Maior largura a mais", N(ev.Width) + " m");
        Prop("Comprimento", N(ev.Length) + " m");
        Prop("Posicao", ev.Preso ? "anda com a intersecao da estaca " + Estaca(ancora, true) : "fixa na estaca do eixo");
        if (c is null)
            Prop("Situacao", "fora do eixo: nao entrou na rede");

        Category("Pontos, no sentido do eixo");
        WC.Grid tabela = new();
        for (int k = 0; k < 3; k++)
            tabela.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new SW.GridLength(1, SW.GridUnitType.Star) });
        _props.Children.Add(tabela);

        void Celula(int linha, int coluna, SW.UIElement conteudo)
        {
            while (tabela.RowDefinitions.Count <= linha)
                tabela.RowDefinitions.Add(new WC.RowDefinition { Height = SW.GridLength.Auto });
            WC.Border borda = new() { BorderBrush = T.Line, BorderThickness = new SW.Thickness(0, 0, coluna < 2 ? 1 : 0, 1), Child = conteudo };
            WC.Grid.SetRow(borda, linha);
            WC.Grid.SetColumn(borda, coluna);
            tabela.Children.Add(borda);
        }

        WC.TextBlock Rotulo(string texto, string? dica = null) => new() { Text = texto, Margin = new SW.Thickness(4, 2, 4, 2), Foreground = T.Muted, ToolTip = dica };

        Celula(0, 0, Rotulo("Estaca", "20 m por estaca (2+5.20) ou metros a partir do inicio do eixo (45.2 m)."));
        Celula(0, 1, Rotulo("Largura a mais (m)", "Quanto o meio-fio se afasta da secao da via. Nas pontas e sempre 0."));
        Celula(0, 2, Rotulo("Raio (m)", "Concordancia medida na face do meio-fio. 0 = canto vivo."));

        Box2 box = EventBox(a, ev);
        void Desenha(int? qual) => _render = () => RenderMap(box, sh =>
        {
            sh.Highlight(lugares.Zip(lugares.Skip(1), (x, y) => Seg.Line(x, y)));
            if (qual is int i && i < lugares.Count)
                sh.Marker(lugares[i]);
        });

        WC.TextBox Campo(string nome, int i, string valor)
        {
            WC.TextBox caixa = new()
            {
                Text = valor, BorderThickness = new SW.Thickness(0), Padding = new SW.Thickness(3, 2, 3, 2), Background = T.Input, Foreground = T.Text, CaretBrush = T.Text
            };
            caixa.GotKeyboardFocus += (_, _) =>
            {
                Desenha(i);
                _render?.Invoke();
            };
            _fields[nome + i.ToString(CultureInfo.InvariantCulture)] = caixa;
            return caixa;
        }

        for (int i = 0; i < ev.Pontos.Count; i++)
        {
            PontoBordo p = ev.Pontos[i];
            Celula(i + 1, 0, Campo("PtEstaca", i, Estaca(a.Path.Wrap(ancora + p.U), true)));
            Celula(i + 1, 1, i == 0 || i == ev.Pontos.Count - 1 ? Rotulo("0") : Campo("PtLargura", i, N(p.Largura, 2)));
            WC.TextBox raio = Campo("PtRaio", i, N(p.Raio));
            if (c?.Pontos.ElementAtOrDefault(i) is PontoContorno saiu && saiu.RaioUsado < saiu.Raio - 0.01)
            {
                raio.Foreground = T.Warn;
                raio.ToolTip = $"Coube {N(saiu.RaioUsado)} m: falta espaco ate o ponto vizinho ou a intersecao.";
            }

            Celula(i + 1, 2, raio);
        }

        Act("Aplicar", () => AplicarPontos(a, ev, ancora), true);
        Act("Arrastar no desenho", () => Send("C3DVIARIOPONTO ", "Clique num ponto ou no meio-fio e arraste."));
        Act("Zoom", () => ZoomTo(box));
        Act("Remover elemento", () =>
        {
            _selectedRow = null;
            TrocarPontos(a.Key, ev, null, "Alargamento removido.");
        });
        Desenha(null);
    }

    private void AplicarPontos(AxisInput a, AxisEvent ev, double ancora)
    {
        List<(double, double, double)> linhas = new();
        for (int i = 0; i < ev.Pontos.Count; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            WC.TextBox estaca = (WC.TextBox)_fields["PtEstaca" + n];
            bool leu = LerEstaca(estaca.Text, out double s);
            estaca.Foreground = leu ? T.Text : System.Windows.Media.Brushes.Red;
            double? largura = _fields.ContainsKey("PtLargura" + n) ? Number("PtLargura" + n) : 0.0, raio = Number("PtRaio" + n);
            if (!leu || largura is null || raio is null)
            {
                Say("Corrija os valores em vermelho.");
                return;
            }

            // Sem mexer no campo, a estaca continua a gravada, sem o arredondamento do texto.
            double antes = a.Path.Wrap(ancora + ev.Pontos[i].U);
            linhas.Add((estaca.Text.Trim() == Estaca(antes, true) ? antes : s, largura.Value, raio.Value));
        }

        if (ViarioPontos.DaTabela(a.Path, ev, ancora, linhas, out string motivo) is not AxisEvent novo)
        {
            Say(motivo);
            return;
        }

        if (novo.Serialize() == ev.Serialize())
            Say("Nada mudou.");
        else if (ViarioPontos.OuNada(novo) is null)
            Say("Sem largura a mais: use Remover elemento.");
        else
            TrocarPontos(a.Key, ev, novo, $"Alargamento: ate {N(novo.Width)} m em {N(novo.Length)} m.");
    }

    /// <summary>"2+5.20", "2" (estaca inteira) ou metros com o m ("45.2 m").</summary>
    private static bool LerEstaca(string texto, out double s) => Civil3D2026Plugin.Modules.Pavimento.Estaca.Ler(texto, out s);
}
