using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

// =============================================================================
// Rede em 3D pronta para a vista (C# puro, sem AutoCAD): elevacoes, malha, cena
// e rotulos num pacote so, mais a camera presa as coordenadas do desenho e a
// escolha da intersecao a mostrar enquanto a rede e editada.
// =============================================================================

/// <summary>O que um rotulo da vista 3D diz. A ordem e a prioridade quando nao cabem todos.</summary>
internal enum TipoRotulo
{
    Raio = 0,
    PontoBaixo = 1,
    Rampa = 2,
    Caimento = 3,
    Elevacao = 4,
    Nome = 5
}

/// <summary>Texto preso a um ponto da rede.</summary>
internal sealed record Rotulo3D(TipoRotulo Tipo, V2 P, double Z, string Texto)
{
    /// <summary>Para onde desce (rampa e caimento).</summary>
    public V2? Desce { get; init; }

    /// <summary>Esquina do raio, ou intersecao de onde o rotulo saiu.</summary>
    public string Chave { get; init; } = "";

    /// <summary>Valor fora do recomendado.</summary>
    public bool Alerta { get; init; }
}

internal sealed class Rede3D
{
    /// <summary>Rampa na chegada de uma via secundaria: acima disso, fora do recomendado (IPR-718 8.4.1).</summary>
    public const double RampaRecomendada = 0.03;
    public const double RampaMaxima = 0.06;

    private Rede3D(ViarioMalha malha, Cena3D cena, List<Rotulo3D> rotulos, Box2? janela)
    {
        Malha = malha;
        Cena = cena;
        Rotulos = rotulos;
        Janela = janela;
    }

    public ViarioRelevo Relevo => Malha.Relevo;

    public ViarioMalha Malha { get; }

    public Cena3D Cena { get; }

    public List<Rotulo3D> Rotulos { get; }

    /// <summary>Parte da rede que foi montada (nulo = toda).</summary>
    public Box2? Janela { get; }

    /// <summary>
    /// Monta a rede toda ou so o que passa pela janela. A sinalizacao e a previa da rede, sem precisar estar gerada
    /// no desenho. Nulo quando nao ha via nenhuma.
    /// </summary>
    public static Rede3D? Montar(ViarioRelevo relevo, OpcoesCena opcoes, SignageOptions? sinalizacao = null, Box2? janela = null, Func<string, string>? nome = null)
    {
        ViarioMalha? malha = ViarioMalha.Montar(relevo, janela);
        return malha is null ? null : new Rede3D(malha, Cenario(malha, opcoes, sinalizacao, janela), MontarRotulos(malha, nome), janela);
    }

    /// <summary>A mesma malha com outras opcoes de vista.</summary>
    public Rede3D Recompor(OpcoesCena opcoes, SignageOptions? sinalizacao = null) =>
        new(Malha, Cenario(Malha, opcoes, sinalizacao, Janela), Rotulos, Janela);

    private static Cena3D Cenario(ViarioMalha malha, OpcoesCena opcoes, SignageOptions? sinalizacao, Box2? janela)
    {
        List<MarkLine>? pintura = null;
        if (opcoes.Sinalizacao && sinalizacao is not null)
        {
            ViarioResult rede = malha.Relevo.Rede;
            IReadOnlyList<AxisInput> eixos = rede.Axes;
            if (janela is Box2 caixa)
            {
                // Com folga: a faixa de pedestres depende da largura das vias vizinhas.
                caixa = caixa.Inflate(80.0);
                eixos = eixos.Where(a => a.Path.Bounds().Intersects(caixa)).ToList();
            }

            pintura = ViarioSignage.Build(eixos, rede, sinalizacao);
        }

        return ViarioCena3D.Montar(malha, opcoes, pintura);
    }

    // ------------------------------------------------------------------
    // Rotulos
    // ------------------------------------------------------------------

    private static string T(double v, string formato) => v.ToString(formato, CultureInfo.InvariantCulture);

    private static List<Rotulo3D> MontarRotulos(ViarioMalha malha, Func<string, string>? nome)
    {
        ViarioRelevo relevo = malha.Relevo;
        ViarioResult rede = relevo.Rede;
        List<Rotulo3D> lista = new();
        Dictionary<string, AxisInput> eixos = rede.Axes.ToDictionary(a => a.Key);
        ILookup<int, VoltaVertical> faces = relevo.Voltas.Where(v => v.Volta.Level == EdgeLevel.FaceMF && v.Volta.Concave).ToLookup(v => v.Volta.Node);
        ILookup<string, CornerInfo> esquinas = rede.Corners.ToLookup(c => c.Key);
        ILookup<string, (int No, double S)> encontros = rede.Nodes.SelectMany((n, i) => n.Legs.Select(l => (l.AxisKey, No: i, l.S))).ToLookup(x => x.AxisKey, x => (x.No, x.S));
        foreach (NoVertical no in relevo.Nos.Where(n => malha.TemNo(n.Indice)))
        {
            foreach (VoltaVertical v in faces[no.Indice])
            {
                Seg arco = v.Volta.Seg!;
                CornerInfo? esquina = esquinas[v.Volta.Key].FirstOrDefault(c => V2.Dist(c.Node, no.Ponto) < 0.5);
                if (esquina is not null)
                {
                    lista.Add(new Rotulo3D(TipoRotulo.Raio, arco.PointAt(0.5), v.Em(0.5) + v.Altura(0.5), $"R {T(esquina.Radius, "0.0#")} m")
                    {
                        Chave = esquina.Key, Alerta = esquina.Limit.Length > 0
                    });
                }

                if (!relevo.TemElevacao)
                    continue;
                if (v.PontoBaixo() is double u)
                    lista.Add(new Rotulo3D(TipoRotulo.PontoBaixo, arco.PointAt(u), v.Em(u), "PB " + T(v.Em(u), "0.000")) { Chave = no.Chave });
                foreach (double x in new[] { 0.0, 1.0 })
                    lista.Add(new Rotulo3D(TipoRotulo.Elevacao, arco.PointAt(x), v.Em(x), T(v.Em(x), "0.000")) { Chave = no.Chave });
            }

            if (relevo.TemElevacao)
            {
                AxisInput principal = eixos[no.Principal];
                double z = relevo.Eixo(no.Principal, principal.Path.Project(no.Ponto).S);
                lista.Add(new Rotulo3D(TipoRotulo.Elevacao, no.Ponto, z, T(z, "0.000")) { Chave = no.Chave });
                foreach (Amarracao a in no.Amarracoes.Where(a => a.NoBordo))
                    lista.Add(new Rotulo3D(TipoRotulo.Elevacao, a.Ponto, a.Elevacao, T(a.Elevacao, "0.000")) { Chave = no.Chave });
            }

            foreach (LegInfo ramo in rede.Nodes[no.Indice].Legs)
                Ramo(relevo, eixos[ramo.AxisKey], no, ramo, encontros[ramo.AxisKey].Where(x => x.No != no.Indice).Select(x => x.S), nome, lista);
        }

        // Nas curvas superelevadas, o caimento de cada lado no meio delas.
        foreach (AxisInput axis in rede.Axes)
        {
            foreach (SuperDaCurva c in relevo.Super(axis.Key).Curvas.Where(c => malha.NaJanela(axis.Key, c.Curva.Meio)))
                Caimentos(relevo, axis, c.Curva.Meio, axis.Key, lista);
        }

        return lista;
    }

    /// <summary>Rampa, caimento e nome de um ramo, logo depois da esquina.</summary>
    private static void Ramo(ViarioRelevo relevo, AxisInput axis, NoVertical no, LegInfo ramo, IEnumerable<double> outros, Func<string, string>? nome, List<Rotulo3D> lista)
    {
        GPath path = axis.Path;
        Amarracao? encontro = no.EhPrincipal(ramo.AxisKey) ? null : no.Amarracoes.FirstOrDefault(a => a.Eixo == ramo.AxisKey && a.Sentido == ramo.Dir);
        double vizinho = outros.Select(s => Adiante(path, ramo, s)).Where(d => d > 0.1).DefaultIfEmpty(double.MaxValue).Min();
        double livre = Math.Min(path.Closed ? path.Length : ramo.Dir > 0 ? path.Length - ramo.S : ramo.S, vizinho);
        double inicio = encontro is null ? 0 : Math.Max(0, Adiante(path, ramo, encontro.Estaca));
        double d = inicio + 13.0;
        if (d > livre - 4.0)
            d = (inicio + livre) / 2.0;
        if (d < inicio + 1.0 || d > livre - 1.0)
            return;

        double s = path.Wrap(ramo.S + (ramo.Dir * d));
        V2 p = path.PointAt(s), frente = path.TangentAt(s);
        if (relevo.TemElevacao)
        {
            // Na chegada em outra via, se passa do recomendado, vale a maior rampa do trecho.
            double rampa = (relevo.Eixo(ramo.AxisKey, s + 1.0) - relevo.Eixo(ramo.AxisKey, s - 1.0)) / 2.0;
            bool alerta = false;
            if (encontro is not null && relevo.RampaDeChegada(encontro) is double maior && Math.Abs(maior) > RampaRecomendada + 5e-4)
            {
                rampa = maior * ramo.Dir;
                alerta = true;
            }

            lista.Add(new Rotulo3D(TipoRotulo.Rampa, p, relevo.Eixo(ramo.AxisKey, s), T(Math.Abs(rampa) * 100.0, "0.0") + "%")
            {
                Desce = Math.Abs(rampa) < 5e-4 ? null : rampa > 0 ? -frente : frente,
                Chave = no.Chave,
                Alerta = alerta
            });
        }

        double sn = path.Wrap(ramo.S + (ramo.Dir * (d + 14.0)));
        if (nome is not null && d + 14.0 < livre - 4.0)
            lista.Add(new Rotulo3D(TipoRotulo.Nome, path.PointAt(sn), relevo.Eixo(ramo.AxisKey, sn), nome(ramo.AxisKey)) { Chave = ramo.AxisKey });

        // O caimento fica um pouco adiante.
        Caimentos(relevo, axis, path.Wrap(ramo.S + (ramo.Dir * Math.Min(d + 5.0, livre - 0.5))), no.Chave, lista);
    }

    /// <summary>O caimento de cada lado da pista numa estaca, no meio dele.</summary>
    private static void Caimentos(ViarioRelevo relevo, AxisInput axis, double s, string chave, List<Rotulo3D> lista)
    {
        foreach (int lado in new[] { 1, -1 })
        {
            double bordo = Math.Abs(relevo.Rede.Offsets.TryGetValue((axis.Key, lado, EdgeLevel.Pista), out Func<double, double>? f) ? f(s) : axis.Section.EdgeOffset(EdgeLevel.Pista, lado));
            double dentro = axis.Section.Canteiro / 2.0;
            if (bordo - dentro < 2.0)
                continue;
            V2 fora = axis.Path.TangentAt(s).Left * lado, q = axis.Path.PointAt(s) + (fora * ((bordo + dentro) / 2.0));
            double ze = relevo.Eixo(axis.Key, s), zb = relevo.Linha(axis.Key, lado, EdgeLevel.Pista, s), i = (ze - zb) / bordo;
            lista.Add(new Rotulo3D(TipoRotulo.Caimento, q, (ze + zb) / 2.0, T(Math.Abs(i) * 100.0, "0.0") + "%")
            {
                Desce = Math.Abs(i) < 5e-4 ? null : i > 0 ? fora : -fora, Chave = chave
            });
        }
    }

    /// <summary>Distancia de uma estaca ao no, no sentido do ramo (negativa = do outro lado).</summary>
    private static double Adiante(GPath path, LegInfo ramo, double s)
    {
        double d = (s - ramo.S) * ramo.Dir;
        return path.Closed && d < 0 ? d + path.Length : d;
    }
}

/// <summary>
/// Camera com o alvo em coordenadas do desenho: a vista nao pula quando a cena e refeita com outra origem ou outro
/// exagero.
/// </summary>
internal sealed class Navegacao3D
{
    public V2 Alvo { get; set; }
    public double Elevacao { get; set; }
    public double Giro { get; set; } = -25.0 * Math.PI / 180.0;
    public double Inclinacao { get; set; } = 40.0 * Math.PI / 180.0;

    /// <summary>Metros visiveis na altura da vista.</summary>
    public double Altura { get; set; } = 60.0;
    public bool Perspectiva { get; set; } = true;

    public Navegacao3D Clone() => (Navegacao3D)MemberwiseClone();

    public void Copiar(Navegacao3D de)
    {
        (Alvo, Elevacao, Altura) = (de.Alvo, de.Elevacao, de.Altura);
        (Giro, Inclinacao, Perspectiva) = (de.Giro, de.Inclinacao, de.Perspectiva);
    }

    public Camera3D Camera(Cena3D cena) => new()
    {
        X = Alvo.X - cena.Origem.X, Y = Alvo.Y - cena.Origem.Y, Z = (Elevacao - cena.Base) * cena.Exagero,
        Giro = Giro, Inclinacao = Inclinacao, Altura = Altura, Perspectiva = Perspectiva
    };

    /// <summary>Onde um ponto do desenho aparece numa tela de largura x altura; nulo atras do observador.</summary>
    public (double X, double Y)? NaTela(V2 p, double elevacao, int largura, int altura)
    {
        (float x, float y, float proximo) = new Camera3D { Giro = Giro, Inclinacao = Inclinacao, Altura = Altura, Perspectiva = Perspectiva }
            .Projetar(largura, altura).Ponto(p.X - Alvo.X, p.Y - Alvo.Y, elevacao - Elevacao);
        return Perspectiva && proximo <= 0 ? null : (x, y);
    }

    /// <summary>Parte da planta que aparece, com folga: um quadrado em volta do alvo, que serve para qualquer giro.</summary>
    public Box2 Alcance(double aspecto)
    {
        double lado = Altura * Math.Max(Math.Clamp(aspecto, 0.3, 4.0) * 0.6, 0.6 / Math.Max(Math.Sin(Inclinacao), 0.3));
        return Box2.Empty.Add(Alvo).Inflate(lado);
    }

    /// <summary>Gira em volta do alvo (arrasto em pixels).</summary>
    public void Girar(double dx, double dy)
    {
        Giro = Math.IEEERemainder(Giro - (dx * 0.0075), 2.0 * Math.PI);
        Inclinacao = Math.Clamp(Inclinacao + (dy * 0.006), 3.0 * Math.PI / 180.0, Math.PI / 2.0);
    }

    /// <summary>Anda no plano do chao (elevacao do alvo): o ponto agarrado vai junto com o cursor.</summary>
    public void Mover(double x0, double y0, double x1, double y1, int largura, int altura)
    {
        double k = Altura / Math.Max(altura, 1);
        V2 direita = new(Math.Cos(Giro), Math.Sin(Giro)), frente = direita.Left;
        V2 passo = (direita * ((x1 - x0) * k)) - (frente * ((y1 - y0) * k / Math.Max(Math.Sin(Inclinacao), 0.25)));
        Projecao vista = new Camera3D { Giro = Giro, Inclinacao = Inclinacao, Altura = Altura, Perspectiva = Perspectiva }.Projetar(largura, altura);
        if (vista.NoPlano(x0, y0, 0) is (double ax, double ay) && vista.NoPlano(x1, y1, 0) is (double bx, double by))
        {
            // Perto do horizonte a conta exata dispara (ou inverte): ali vale a aproximada.
            V2 exato = new(bx - ax, by - ay);
            if (V2.Dot(exato, passo) > 0 && exato.Length < 3.0 * passo.Length)
                passo = exato;
        }

        Alvo -= passo;
    }

    /// <summary>Aproxima (fator menor que 1) mantendo o ponto dado no mesmo lugar da tela.</summary>
    public void Aproximar(double fator, V2 ponto, double elevacao)
    {
        double nova = Math.Clamp(Altura * fator, 1.5, 20000.0);
        fator = nova / Altura;
        Altura = nova;
        Alvo = ponto + ((Alvo - ponto) * fator);
        Elevacao = elevacao + ((Elevacao - elevacao) * fator);
    }

    /// <summary>Faz a caixa caber na vista (aspecto = largura / altura), sem mudar de onde se olha.</summary>
    public void Enquadrar(Box2 caixa, double zMin, double zMax, double aspecto, double exagero = 1.0)
    {
        if (caixa.IsEmpty)
            return;
        Alvo = new V2((caixa.MinX + caixa.MaxX) / 2.0, (caixa.MinY + caixa.MaxY) / 2.0);
        Elevacao = (zMin + zMax) / 2.0;
        aspecto = Math.Clamp(aspecto, 0.1, 10.0);
        double cg = Math.Cos(Giro), sg = Math.Sin(Giro), ci = Math.Cos(Inclinacao), si = Math.Sin(Inclinacao);
        double x = (caixa.MaxX - caixa.MinX) / 2.0, y = (caixa.MaxY - caixa.MinY) / 2.0, z = (zMax - zMin) / 2.0 * exagero;
        Altura = Math.Max(2.0, 2.0 * Math.Sqrt((x * x) + (y * y)));
        for (int volta = 0; volta < 12; volta++)
        {
            double distancia = new Camera3D { Altura = Altura }.Distancia, maior = 0;
            foreach (double dx in new[] { -x, x })
            {
                foreach (double dy in new[] { -y, y })
                {
                    foreach (double dz in new[] { -z, z })
                    {
                        double u = (dx * cg) + (dy * sg), v = (-dx * sg * si) + (dy * cg * si) + (dz * ci), w = (-dx * sg * ci) + (dy * cg * ci) - (dz * si);
                        double k = Perspectiva ? 1.0 / Math.Max(1.0 + (w / distancia), 0.2) : 1.0;
                        maior = Math.Max(maior, Math.Max(Math.Abs(u) * k / aspecto, Math.Abs(v) * k));
                    }
                }
            }

            if (maior <= 0)
                break;
            double antes = Altura;
            Altura = Math.Clamp(Altura * (2.0 * maior / Altura) * 1.06, 2.0, 20000.0);
            if (Math.Abs(Altura - antes) < 0.002 * Altura)
                break;
        }
    }
}

/// <summary>Que intersecao mostrar enquanto a rede e editada.</summary>
internal static class Foco3D
{
    /// <summary>Caixa para ver uma intersecao: ate o fim das esquinas, com folga.</summary>
    public static Box2 Caixa(ViarioResult rede, int no)
    {
        Box2 b = Box2.Empty.Add(rede.Nodes[no].Point);
        foreach (TurnPiece t in rede.Turns.Where(t => t.Node == no && t.Level <= EdgeLevel.FaceMF && t.Concave))
            b = t.Seg is null ? b.Add(t.Point) : b.Add(t.Seg.A).Add(t.Seg.B);
        return b.Inflate(5.0);
    }

    /// <summary>Alargamento por pontos que a edicao criou ou mudou: a caixa dele, com folga. Nulo sem nenhum.</summary>
    public static Box2? Alargado(ViarioResult antes, ViarioResult agora)
    {
        if (agora.Contornos.Count == 0)
            return null;
        HashSet<string> velhos = new(antes.Contornos.Select(c => c.AxisKey + c.Evento.Serialize()), StringComparer.Ordinal);
        if (agora.Contornos.FirstOrDefault(c => c.Pontos.Count > 0 && !velhos.Contains(c.AxisKey + c.Evento.Serialize())) is not ContornoInfo novo)
            return null;
        Box2 b = Box2.Empty;
        foreach (PontoContorno p in novo.Pontos)
            b = b.Add(p.P);
        return b.Inflate(8.0);
    }

    /// <summary>Curva que a edicao superelevou ou mudou: a caixa dela, com a transicao. Nulo sem nenhuma.</summary>
    public static Box2? Superelevada(ViarioResult antes, ViarioResult agora)
    {
        static IEnumerable<(AxisInput Eixo, AxisEvent Evento)> Todas(ViarioResult rede) =>
            rede.Axes.SelectMany(a => a.Events.Where(e => e.Kind == AxisEventKind.Superelevacao).Select(e => (a, e)));
        HashSet<string> velhas = new(Todas(antes).Select(x => x.Eixo.Key + x.Evento.Serialize()), StringComparer.Ordinal);
        foreach ((AxisInput eixo, AxisEvent evento) in Todas(agora).Where(x => !velhas.Contains(x.Eixo.Key + x.Evento.Serialize())))
        {
            if (SuperDoEixo.Calcular(eixo, 0.03).Curvas.FirstOrDefault(c => ReferenceEquals(c.Evento, evento)) is SuperDaCurva c)
                return eixo.Path.Sub(c.Inicio, c.Fim).Bounds().Inflate(eixo.Section.EdgeOffset(EdgeLevel.Alinhamento) + 5.0);
        }

        return null;
    }

    /// <summary>
    /// Intersecao que a edicao criou entre um quadro e o seguinte, a mais perto do alvo; senao a que ela mexeu.
    /// Nulo quando nenhuma mudou.
    /// </summary>
    public static int? Mudou(ViarioResult antes, ViarioResult agora, V2 alvo, bool soNova = false)
    {
        Dictionary<string, double[]> marcas = new(StringComparer.Ordinal);
        double[][] velhas = Marcas(antes), novas = Marcas(agora);
        for (int i = 0; i < antes.Nodes.Count; i++)
            marcas[antes.Nodes[i].Key] = velhas[i];

        int? nova = null, mexida = null;
        double dNova = double.MaxValue, dMexida = double.MaxValue;
        for (int i = 0; i < agora.Nodes.Count; i++)
        {
            double d = V2.Dist(agora.Nodes[i].Point, alvo);
            if (!marcas.TryGetValue(agora.Nodes[i].Key, out double[]? marca))
            {
                if (d < dNova)
                    (nova, dNova) = (i, d);
            }
            else if (d < dMexida && marca.Where((v, k) => Math.Abs(v - novas[i][k]) > 1e-3).Any())
            {
                (mexida, dMexida) = (i, d);
            }
        }

        return nova ?? (soNova ? null : mexida);
    }

    /// <summary>Resumo da geometria de cada no: muda quando qualquer linha das esquinas dele muda.</summary>
    private static double[][] Marcas(ViarioResult rede)
    {
        double[][] m = rede.Nodes.Select(n => new[] { n.Point.X, n.Point.Y, n.LegCount, 0.0, 0.0, 0.0 }).ToArray();
        foreach (TurnPiece t in rede.Turns)
        {
            double[] x = m[t.Node];
            V2 a = t.Seg?.A ?? t.Point, b = t.Seg?.B ?? t.Point, o = rede.Nodes[t.Node].Point;
            x[3] += V2.Dist(a, o);
            x[4] += V2.Dist(b, o);
            x[5] += t.Seg?.Length ?? 0;
        }

        return m;
    }
}
