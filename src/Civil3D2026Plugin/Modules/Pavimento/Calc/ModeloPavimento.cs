using Clipper2Lib;

namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Tudo o que a leitura do desenho entrega para a logica: so numeros e pontos.</summary>
public sealed class EntradaPavimento
{
    /// <summary>Eixo de referencia amostrado (estaca em metros, x, y).</summary>
    public List<(double Estaca, double X, double Y)> Eixo { get; set; } = new();
    /// <summary>Quadrilateros do topo do pavimento entre secoes consecutivas do corredor (4 pontos cada).</summary>
    public List<IReadOnlyList<Pt>> Quads { get; set; } = new();
    /// <summary>Linhas do bordo do pavimento (GUIA/Flange), uma por baseline e Region.</summary>
    public List<IReadOnlyList<Pt>> Guias { get; set; } = new();
    /// <summary>Polylines de bordo do pavimento (layers da Configuracao, do desenho ou de xref): valem como as Feature lines de bordo.</summary>
    public List<IReadOnlyList<Pt>> Bordos { get; set; } = new();
    /// <summary>Divisas desenhadas pelo usuario no layer PAV-DIVISA: dividem sempre (sem DivisaMin nem a folga do bordo).</summary>
    public List<IReadOnlyList<Pt>> DivisasManuais { get; set; } = new();
    /// <summary>Linhas de divisa de faixa (sinalizacao).</summary>
    public List<IReadOnlyList<Pt>> Divisas { get; set; } = new();
    /// <summary>Linhas do bordo existente (cadastro).</summary>
    public List<IReadOnlyList<Pt>> Existente { get; set; } = new();
    /// <summary>Contorno do conjunto meio-fio + sarjeta existentes (cadastro). A linha do lado da pista e o limite do asfalto existente.</summary>
    public List<IReadOnlyList<Pt>> Sarjeta { get; set; } = new();
    /// <summary>Numeros de faixa definidos pelo usuario (ponto de referencia dentro da faixa).</summary>
    public List<AjusteFaixa> Numeros { get; set; } = new();
    /// <summary>Areas a parte unidas a uma faixa pelo usuario (ponto de referencia dentro da area; faixa 0 = isolada).</summary>
    public List<AjusteArea> Unioes { get; set; } = new();
    /// <summary>Faixas juntadas pelo usuario: a divisa automatica entre elas sai neste trecho (Juntar faixas).</summary>
    public List<JuncaoFaixas> Juncoes { get; set; } = new();
}

/// <param name="SoTira">So a tira do ponto (nao a sequencia inteira): usado por Juntar faixas, que parte uma sequencia.</param>
public sealed record AjusteFaixa(double Estaca, double Afast, int Numero, bool SoTira = false);

/// <summary>
/// Divisa tirada pelo usuario (Juntar faixas): a linha dela em estaca/afastamento, de onde a juncao comeca ate onde acaba. A
/// divisa automatica que correr a menos de 0,8 m desta linha sai nesse intervalo; o resto dela continua.
/// </summary>
public sealed record JuncaoFaixas(List<EstAf> Linha)
{
    public double De => Linha.Count > 0 ? Linha[0].Estaca : 0;
    public double Ate => Linha.Count > 0 ? Linha[^1].Estaca : 0;
}
public sealed record AjusteArea(double Estaca, double Afast, int Faixa);

public sealed class OpcoesModelo
{
    /// <summary>Distancia do eixo ate onde se procura pavimento (m).</summary>
    public double LarguraBusca { get; set; } = 60;
    /// <summary>Fracao minima coberta por pavimento para uma tira entre duas linhas contar como faixa.</summary>
    public double CoberturaFaixa { get; set; } = 0.6;
    /// <summary>
    /// Tira entre duas linhas coberta so em parte, mas com o pavimento numa peca so e largo o bastante (ciclovia junto do
    /// canteiro, SL21 em 21/12/2026): conta como faixa a partir desta cobertura, so com o pavimento dela. Acima de 1 = desligado,
    /// o padrao: o Heyvid quer a ciclovia fora da numeracao, como area a parte (que ainda recebe solucao).
    /// </summary>
    public double CoberturaFaixaParcial { get; set; } = 2;
    public double LarguraMinFaixa { get; set; } = 1.8;
    /// <summary>
    /// Sequencia so de tiras mais largas que isto (m), e mais larga que comprida, nao e faixa, e area a parte: boca da rua
    /// lateral entre dois bordos (Sinfronio, 30/12/2026). A tira larga que continua uma faixa (ponta da via sem linhas, SL21)
    /// ou corre ao longo da via (rua sem sinalizacao) segue faixa.
    /// </summary>
    public double LarguraMaxFaixa { get; set; } = 12;
    /// <summary>
    /// Faixa interrompida (avanco de calcada, parada) que volta no mesmo lugar ate esta distancia (m) e a mesma faixa: mesmo
    /// numero dos dois lados (Sinfronio, 30/12/2026). 0 = desligado.
    /// </summary>
    public double VaoFaixaInterrompida { get; set; } = 30;
    /// <summary>Diferenca maxima (m) do centro da faixa que chega a um cruzamento sem sinalizacao para a que sai dele, na mesma faixa.</summary>
    public double DifCruzamento { get; set; } = 1.5;
    /// <summary>
    /// No vao de uma divisa (sem linha desenhada, so a ligacao pelo eixo), a ligacao a menos disto do bordo nao divide faixa
    /// (m), mesmo com <see cref="LarguraMinFaixa"/> menor. 0 = como ate a 2.190.1 (a ligacao vale como linha desenhada).
    /// </summary>
    public double LigacaoPertoDoBordo { get; set; } = 1.8;
    /// <summary>
    /// Fresta fechada na emenda entre a parte nova da faixa e a da area unida a ela (m): as duas encostam por uma aresta
    /// que nao coincide ao milimetro.
    /// </summary>
    public double EmendaDaAreaUnida { get; set; } = 0.015;
    /// <summary>
    /// Parte nova de uma area a parte: fendas e pescocos mais estreitos que o dobro disto (m) sao fechados ou tirados.
    /// Contorno que quase encosta em si mesmo (decimos de milimetro) gerava Hatch sem Area. 0 = desligado.
    /// </summary>
    public double LimpezaDaFatia { get; set; } = 0.002;
    /// <summary>Anel (furo ou ilha) da parte nova menor que isto e descartado (m2).</summary>
    public double AreaMinAnel { get; set; } = 0.01;
    /// <summary>Area a parte menor que isto e ignorada (m2).</summary>
    public double AreaMinParte { get; set; } = 2.0;
    /// <summary>Largura media minima de uma area a parte ou fatia (m).</summary>
    public double LarguraMinParte { get; set; } = 0.30;
    public double LarguraMinFatia { get; set; } = 0.05;
    /// <summary>Largura da sarjeta existente usada no alargamento onde o cadastro nao tem o contorno dela (m); 0 = nao conta a sarjeta.</summary>
    public double LarguraSarjetaExistente { get; set; } = 0.35;
    /// <summary>Largura media maxima de um pedaco aceito como sarjeta existente (m): acima disso a linha do cadastro e outra coisa.</summary>
    public double LarguraMaxSarjeta { get; set; } = 0.70;
    public double Passo { get; set; } = 1.0;
    /// <summary>Fresta entre pedacos de pavimento fechada na uniao, por lado (m).</summary>
    public double FechamentoFresta { get; set; } = 0.15;
    /// <summary>
    /// Fresta transversal do pavimento fechada sozinha (m, ao longo da estaca): Region de centimetros que fica sem secao
    /// na troca de um tipo de meio-fio por outro.
    /// </summary>
    public double DenteMax { get; set; } = 1.0;
    /// <summary>Largura media minima de um pedaco novo para contar como alargamento (m).</summary>
    public double AlargamentoMin { get; set; } = 0.10;
    /// <summary>
    /// Area minima (m2) para a sarjeta existente coberta pelo pavimento novo contar sozinha, sem parte nova ao lado, numa
    /// area de esquina (0 = nunca). Vale so com o contorno da sarjeta no cadastro.
    /// </summary>
    public double SarjetaSozinhaMin { get; set; } = 0.5;
    /// <summary>
    /// A sarjeta existente so conta sozinha em curva de esquina: raio do pedaco ate este valor (m). Borda reta, ou curva
    /// aberta da propria via, fica fora.
    /// </summary>
    public double RaioMaxEsquina { get; set; } = 30;
    /// <summary>
    /// Tira de pavimento existente mais estreita que isto (m), entre a parte nova e a faixa vizinha, entra na parte nova: e a
    /// sarjeta demolida e a sobra de asfalto ao lado dela, que ficariam sem solucao nenhuma. 0 = nunca.
    /// </summary>
    public double VaoAteFaixaVizinha { get; set; } = 0.50;
    /// <summary>Vao ligado sozinho sem virar pendencia (m).</summary>
    public double ToleranciaVao { get; set; } = 1.0;
    /// <summary>
    /// No vao do bordo, linha de continuidade ou bordo desenhado a menos disto da ligacao do vao (m): a borda da faixa
    /// segue a linha. 0 = so a ligacao.
    /// </summary>
    public double ColarNaLinha { get; set; } = 0.6;
    /// <summary>
    /// A faixa so segue a linha enquanto ela corre junto da ligacao do vao: maior variacao da distancia entre as duas, em
    /// metro por metro de estaca. Acima disso a linha esta virando a esquina.
    /// </summary>
    public double ColarDesvioMax { get; set; } = 0.10;
    /// <summary>Divisa (depois de emendada) mais curta que isto nao divide faixa (m).</summary>
    public double DivisaMin { get; set; } = 15;
    /// <summary>Comprimento minimo (m) do pedaco de bordo resgatado de uma linha que dobra a esquina.</summary>
    public double BordoResgatadoMin { get; set; } = 10;
    /// <summary>Uma sequencia de faixas mais curta que esta fracao da maior e "faixa adicional": numerada depois das principais.</summary>
    public double FracaoFaixaAdicional { get; set; } = 0.25;
    public OpcoesCadeia Divisas { get; set; } = new() { TolAfast = 0.6 };
    public OpcoesCadeia Guias { get; set; } = new() { TolAfast = 1.0, VaoMax = 1e9, VaoLongo = 150, FracaoLongitudinalMin = 0.9 };
    /// <summary>
    /// Maior vao entre o bordo que acaba e a linha de sinalizacao que o continua, ou o contrario (m): a boca de uma rua em que
    /// o bordo do corredor so volta adiante, do lado de fora de uma faixa adicional. Acima de 20 m, so com o caminho livre de outra linha.
    /// </summary>
    public double VaoEntreTipos { get; set; } = 60;
}

/// <summary>Espaco entre duas linhas longitudinais vizinhas, num intervalo de estacas.</summary>
public sealed class Tira
{
    public int Id { get; internal set; }
    /// <summary>Linha da esquerda (null = limite de busca, fora do bordo).</summary>
    public Cadeia? Esq { get; internal set; }
    public Cadeia? Dir { get; internal set; }
    public double De { get; internal set; }
    public double Ate { get; internal set; }
    public bool EhFaixa { get; internal set; }
    /// <summary>Numero da faixa (o da nota de servico). 0 quando nao e faixa.</summary>
    public int Numero { get; internal set; }
    /// <summary>Sequencia a que a tira pertence: a mesma faixa continua de uma tira para a seguinte.</summary>
    public int Sequencia { get; internal set; }
    public Regiao Area { get; internal set; } = null!;
    public double LarguraMedia { get; internal set; }
    public double Cobertura { get; internal set; }
    internal double Busca;

    public double AfastEsq(double s) => Esq?.Afast(s) ?? -Busca;
    public double AfastDir(double s) => Dir?.Afast(s) ?? Busca;
    public bool Cobre(double s) => s >= De && s <= Ate;
}

/// <summary>Area de pavimento fora das faixas: entrada de rua transversal (limpa-rodas), abertura de canteiro.</summary>
public sealed class AreaAParte
{
    public int Id { get; internal set; }
    public string Codigo { get; internal set; } = "";
    public Regiao Area { get; internal set; } = null!;
    public double De { get; internal set; }
    public double Ate { get; internal set; }
    public double AfastMin { get; internal set; }
    public double AfastMax { get; internal set; }
    /// <summary>Ponto de referencia dentro da area (estaca/afastamento), usado para guardar a escolha do usuario.</summary>
    public EstAf Referencia { get; internal set; }
    /// <summary>Faixa vizinha sugerida para unir.</summary>
    public int FaixaVizinha { get; internal set; }
    /// <summary>Faixa a que a area esta unida (0 = isolada, com solucao propria).</summary>
    public int UnidaAFaixa { get; internal set; }
}

public sealed record Pendencia(string Tipo, double De, double Ate, double Afast, string Texto);

/// <summary>
/// Modelo geometrico do pavimento: area de pavimento do corredor, linhas longitudinais, faixas numeradas e areas a
/// parte. Responde "qual e a area da faixa N entre as estacas s1 e s2".
/// </summary>
public sealed class ModeloPavimento
{
    public EixoRef Eixo { get; private set; } = null!;
    public Regiao Pavimento { get; private set; } = null!;
    /// <summary>O pavimento nao veio do Corridor: e a area entre as polylines de bordo (<see cref="QuadsEntreBordos"/>).</summary>
    public bool PavimentoPorBordos { get; private set; }
    public List<Cadeia> Cadeias { get; } = new();
    public List<Tira> Tiras { get; } = new();
    public List<AreaAParte> Areas { get; } = new();
    /// <summary>Areas divididas por divisa manual (PAV-DIVISA): codigo da area inteira, m2 dela e os pedacos.</summary>
    public List<(string Codigo, double M2, List<AreaAParte> Pedacos)> Divisoes { get; } = new();
    public List<Pendencia> Pendencias { get; } = new();
    public OpcoesModelo Opcoes { get; private set; } = new();

    private double _ox, _oy;
    private Paths64? _abertasExistente, _abertasSarjeta;
    private readonly Dictionary<Paths64, Rect64[]> _caixas = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// So os caminhos de um conjunto grande (cortes do cadastro da via toda) cuja caixa encosta na dos caminhos dados: a
    /// operacao com eles da o mesmo resultado e fica muito mais rapida (Alargamento de area: 1 s para 20 ms no SL15).
    /// </summary>
    private Paths64 Perto(Paths64 grande, Paths64 alvo) => alvo.Count == 0 ? grande : Perto(grande, Clipper.GetBounds(alvo));

    private Paths64 Perto(Paths64 grande, Rect64 b)
    {
        if (grande.Count < 16) return grande;
        if (!_caixas.TryGetValue(grande, out Rect64[]? cx))
        {
            cx = new Rect64[grande.Count];
            for (int i = 0; i < cx.Length; i++) cx[i] = Clipper.GetBounds(grande[i]);
            _caixas[grande] = cx;
        }
        var r = new Paths64();
        for (int i = 0; i < cx.Length; i++) if (cx[i].Intersects(b)) r.Add(grande[i]);
        return r;
    }

    /// <summary>Cresce (InflatePaths) so os caminhos que ficam perto do alvo: o mesmo resultado em volta dele, sem a via toda.</summary>
    private Paths64 CrescerPerto(Paths64 caminhos, Paths64 alvo, double delta, JoinType juncao, EndType ponta)
    {
        if (caminhos.Count == 0 || alvo.Count == 0) return new Paths64();
        Rect64 b = Clipper.GetBounds(alvo);
        long d = (long)Math.Ceiling(Math.Abs(delta) + Regiao.Escala);   // folga de 1 m alem do crescimento
        return Clipper.InflatePaths(Perto(caminhos, new Rect64(b.left - d, b.top - d, b.right + d, b.bottom + d)), delta, juncao, ponta);
    }

    // linhas do cadastro (bordo existente e sarjeta) como caminhos abertos; o corte de 6 mm e feito so em volta de cada alvo
    private Paths64 AbertasExistente() => _abertasExistente ??= Abertas(_existente);
    private Paths64 AbertasSarjeta() => _abertasSarjeta ??= Abertas(_sarjeta);
    private Paths64 CortePerto(Paths64 abertas, Paths64 alvo) => CrescerPerto(abertas, alvo, 3, JoinType.Square, EndType.Square);
    private List<IReadOnlyList<Pt>> _existente = new();
    private List<IReadOnlyList<Pt>> _sarjeta = new();

    public IEnumerable<Tira> Faixas => Tiras.Where(t => t.EhFaixa);
    public List<int> NumerosDeFaixa => Faixas.Select(t => t.Numero).Distinct().OrderBy(n => n).ToList();

    // ------------------------------------------------------------------ montagem

    /// <summary>
    /// Montar que nao cai inteiro por causa de uma divisa manual: se a montagem falha, tira as linhas do PAV-DIVISA que
    /// derrubam a conta (uma a uma; mais de 30, todas), monta com o resto e poe cada linha tirada em Pendencias. Sem divisa
    /// manual, ou se falha mesmo sem elas, a excecao sobe como antes.
    /// </summary>
    public static ModeloPavimento MontarSeguro(EntradaPavimento e, OpcoesModelo? opcoes, out Exception? erro)
    {
        erro = null;
        try { return Montar(e, opcoes); }
        catch (Exception ex) when (e.DivisasManuais.Count > 0) { erro = ex; }
        var todas = e.DivisasManuais;
        var fora = new List<IReadOnlyList<Pt>>();
        try
        {
            if (todas.Count <= 30)
                foreach (var l in todas)
                {
                    e.DivisasManuais = todas.Where(x => x != l && !fora.Contains(x)).ToList();
                    try { Montar(e, opcoes); fora.Add(l); }
                    catch (Exception) { }
                }
            if (fora.Count == 0) fora.AddRange(todas);
            e.DivisasManuais = todas.Where(x => !fora.Contains(x)).ToList();
            var m = Montar(e, opcoes);
            foreach (var l in fora)
            {
                var a = m.Eixo.ProjetarLivre(l[0]); var b = m.Eixo.ProjetarLivre(l[^1]);
                m.Pendencias.Add(new Pendencia(Cadeia.Divisa, Math.Min(a.Estaca, b.Estaca), Math.Max(Math.Max(a.Estaca, b.Estaca), Math.Min(a.Estaca, b.Estaca) + 0.01),
                    0.5 * (a.Afast + b.Afast), "Linha do PAV-DIVISA não usada: com ela a montagem das faixas falha (detalhe no log)."));
            }
            return m;
        }
        finally { e.DivisasManuais = todas; }
    }

    public static ModeloPavimento Montar(EntradaPavimento e, OpcoesModelo? opcoes = null)
    {
        var m = new ModeloPavimento { Opcoes = opcoes ?? new OpcoesModelo() };
        var op = m.Opcoes;
        m.Eixo = new EixoRef(e.Eixo);
        var p0 = m.Eixo.Ponto(m.Eixo.Inicio, 0);
        m._ox = Math.Round(p0.X); m._oy = Math.Round(p0.Y);
        m._existente = e.Existente;
        m._sarjeta = e.Sarjeta;

        m.Pavimento = m.UnirQuads(e.Quads);

        // polylines de bordo: entram so os pedacos ao longo da via (a que dobra a esquina nao sai inteira pela fracao)
        IReadOnlyList<IReadOnlyList<Pt>> linhasGuia = e.Bordos.Count == 0 ? e.Guias
            : e.Guias.Concat(CadeiaBuilder.Longitudinais(m.Eixo, e.Bordos, op.Guias).Select(p => (IReadOnlyList<Pt>)p.Select(m.Eixo.Ponto).ToList())).ToList();
        var soltas = new List<Cadeia>();
        var guias = CadeiaBuilder.Montar(m.Eixo, linhasGuia, Cadeia.Guia, op.Guias, soltas);
        // bordo desenhado por quarteirao (sobe a rua lateral nas duas pontas): a linha inteira sai pela fracao longitudinal,
        // mas o pedaco ao longo da via e o bordo do pavimento. Ele volta como bordo onde nenhum outro bordo corre
        // sem Corridor (nenhum quadro de pavimento): o pavimento e o que fica entre os bordos lidos das polylines
        if (m.Pavimento.Vazia && guias.Count >= 2)
        {
            m.Pavimento = m.UnirQuads(m.QuadsEntreBordos(guias, CadeiaBuilder.Montar(m.Eixo, e.Divisas, Cadeia.Divisa, op.Divisas)));
            m.PavimentoPorBordos = !m.Pavimento.Vazia;
        }
        var resgatados = m.BordosResgatados(soltas, guias);
        if (resgatados.Count > 0)
        {
            soltas = new List<Cadeia>();
            guias = CadeiaBuilder.Montar(m.Eixo, linhasGuia.Concat(resgatados), Cadeia.Guia, op.Guias, soltas);
        }
        var divisas = CadeiaBuilder.Montar(m.Eixo, e.Divisas, Cadeia.Divisa, op.Divisas);
        // onde o bordo nao existe (boca de rua, abertura de canteiro) ele atravessa paralelo a divisa vizinha e, onde ha
        // linha de continuidade ou bordo desenhado por perto, segue essa linha
        m.AjustarVaosDasGuias(guias, divisas, soltas);
        // linha de sinalizacao colada no bordo (continuidade, bordo em outro layer) nao divide faixa: a faixa vai ate o bordo
        divisas = CadeiaBuilder.AfastarDe(divisas, guias, op.LarguraMinFaixa, op.Divisas.CompMin, op.LigacaoPertoDoBordo, preciso: true);
        divisas.RemoveAll(c => c.Fim - c.Inicio < op.DivisaMin);
        if (e.Juncoes.Count > 0)
        {
            // faixas juntadas pelo usuario: a divisa entre elas sai so no trecho da juncao
            var tiradas = e.Juncoes.Where(j => j.Linha.Count >= 2).Select(j => new Cadeia(Cadeia.Divisa, j.Linha)).ToList();
            divisas = CadeiaBuilder.AfastarDe(divisas, tiradas, 0.8, op.Divisas.CompMin, preciso: true);
        }
        if (e.DivisasManuais.Count > 0)
        {
            // divisa manual manda: a automatica no mesmo lugar sai, e a manual entra sem filtro nenhum
            var manuais = CadeiaBuilder.Montar(m.Eixo, e.DivisasManuais, Cadeia.Divisa, new OpcoesCadeia { TolAfast = op.Divisas.TolAfast, CompMin = 0.5, VaoMax = 0 });
            divisas = CadeiaBuilder.AfastarDe(divisas, manuais, 0.6, op.Divisas.CompMin, preciso: true);
            divisas.AddRange(manuais);
        }
        m.Cadeias.AddRange(guias); m.Cadeias.AddRange(divisas);
        // bordo que acaba e continua como linha de sinalizacao (ou o contrario) e uma linha so
        CadeiaBuilder.EmendarTipos(m.Cadeias, 20, 0.6, op.VaoEntreTipos);
        m.Cadeias.Sort((a, b) => a.AfastMedio().CompareTo(b.AfastMedio()));
        for (int i = 0; i < m.Cadeias.Count; i++) m.Cadeias[i].Id = i + 1;

        m.MontarTiras();
        m.Numerar(e.Numeros);
        m.MontarAreas(e.Unioes, e.DivisasManuais);
        m.ListarPendencias();
        return m;
    }

    /// <summary>
    /// Pedacos longitudinais de linhas de bordo descartadas (ver <see cref="OpcoesCadeia.FracaoLongitudinalMin"/>) que
    /// correm no limite do pavimento do Corridor, num lado da via em que nenhum bordo foi montado ali. Caso do SL11 (Sinfronio, 21/12/2026):
    /// cada Feature line de bordo e um quarteirao que dobra as duas esquinas; sem isto nao havia bordo nenhum e as faixas
    /// de fora nao existiam. So vale para o lado da via em que os bordos montados cobrem menos da metade do eixo: onde o
    /// bordo ja e continuo (VR742, Waldyr) nada muda.
    /// </summary>
    private List<IReadOnlyList<Pt>> BordosResgatados(List<Cadeia> soltas, List<Cadeia> guias)
    {
        var r = new List<IReadOnlyList<Pt>>();
        if (soltas.Count == 0 || Pavimento.Vazia) return r;
        // cobertura dos bordos montados em cada lado, de 5 em 5 m do eixo, contada so onde ha pavimento daquele lado
        int totE = 0, totD = 0, esq = 0, dir = 0;
        double[] amostra = { 1, 3, 5, 8, 12 };
        for (double s = Eixo.Inicio; s <= Eixo.Fim; s += 5.0)
        {
            if (amostra.Any(a => Pavimento.Contem(Eixo.Ponto(s, -a))))
            {
                totE++;
                if (guias.Any(g => g.Cobre(s) && g.Afast(s) < 0)) esq++;
            }
            if (amostra.Any(a => Pavimento.Contem(Eixo.Ponto(s, a))))
            {
                totD++;
                if (guias.Any(g => g.Cobre(s) && g.Afast(s) > 0)) dir++;
            }
        }
        bool LadoPobre(double afast) => afast < 0 ? totE > 0 && esq < 0.5 * totE : totD > 0 && dir < 0.5 * totD;
        foreach (Cadeia c in soltas)
        {
            if (c.Fim - c.Inicio < Opcoes.BordoResgatadoMin || !LadoPobre(c.AfastMedio())) continue;
            int n = Math.Max(4, (int)Math.Ceiling((c.Fim - c.Inicio) / 2.0)), noBordo = 0, ocupado = 0;
            for (int k = 0; k <= n; k++)
            {
                double s = c.Inicio + (c.Fim - c.Inicio) * k / n, a = c.Afast(s);
                if (guias.Any(g => g.Cobre(s) && Math.Sign(g.Afast(s)) == Math.Sign(a))) ocupado++;
                if (Pavimento.Contem(Eixo.Ponto(s, a - 0.5)) != Pavimento.Contem(Eixo.Ponto(s, a + 0.5))) noBordo++;
            }
            if (ocupado > 0.3 * (n + 1) || noBordo < 0.7 * (n + 1)) continue;
            r.Add(c.Pontos.Select(p => Eixo.Ponto(p)).ToList());
        }
        return r;
    }

    /// <summary>
    /// Pavimento sem Corridor: em cada metro de via, os bordos (polylines) que passam ali dividem a secao em intervalos; e
    /// pavimento o intervalo que tem linha de divisa de faixa dentro e, se nenhum tiver, o que contem o eixo. Assim o
    /// canteiro central (entre dois bordos, sem sinalizacao) e a quadra vizinha (bordo de outra rua no mesmo layer) ficam
    /// de fora. Bordos a menos de 0,6 m um do outro (as duas faces do meio-fio) contam como um, o mais perto do eixo.
    /// </summary>
    private List<IReadOnlyList<Pt>> QuadsEntreBordos(List<Cadeia> guias, List<Cadeia> divisas)
    {
        var quads = new List<IReadOnlyList<Pt>>();
        if (guias.Count < 2) return quads;
        const double passo = 1.0, junto = 0.6, larguraMin = 2.0;
        double ini = Math.Max(Eixo.Inicio, guias.Min(g => g.Inicio)), fim = Math.Min(Eixo.Fim, guias.Max(g => g.Fim));
        var aqui = new List<(Cadeia C, double A)>();
        for (double s = ini; s < fim - 1e-6; s += passo)
        {
            double s2 = Math.Min(fim, s + passo), sm = 0.5 * (s + s2);
            aqui.Clear();
            foreach (Cadeia g in guias)
            {
                if (!g.Cobre(s) || !g.Cobre(s2)) continue;
                double a = g.Afast(sm);
                if (Math.Abs(a) <= Opcoes.LarguraBusca) aqui.Add((g, a));
            }
            if (aqui.Count < 2) continue;
            aqui.Sort((x, y) => x.A.CompareTo(y.A));
            for (int i = aqui.Count - 1; i > 0; i--)
                if (aqui[i].A - aqui[i - 1].A < junto) aqui.RemoveAt(Math.Abs(aqui[i].A) < Math.Abs(aqui[i - 1].A) ? i - 1 : i);
            if (aqui.Count < 2) continue;
            int comEixo = -1;
            var comDivisa = new List<int>();
            for (int i = 0; i + 1 < aqui.Count; i++)
            {
                double a1 = aqui[i].A, a2 = aqui[i + 1].A;
                if (a2 - a1 < larguraMin) continue;
                if (a1 <= 0 && a2 >= 0) comEixo = i;
                foreach (Cadeia d in divisas)
                {
                    if (!d.Cobre(sm)) continue;
                    double a = d.Afast(sm);
                    if (a > a1 + 0.3 && a < a2 - 0.3) { comDivisa.Add(i); break; }
                }
            }
            if (comDivisa.Count == 0 && comEixo >= 0) comDivisa.Add(comEixo);
            foreach (int i in comDivisa)
            {
                Cadeia e = aqui[i].C, d = aqui[i + 1].C;
                quads.Add(new[] { Eixo.Ponto(s, e.Afast(s)), Eixo.Ponto(s, d.Afast(s)), Eixo.Ponto(s2, d.Afast(s2)), Eixo.Ponto(s2, e.Afast(s2)) });
            }
        }
        return quads;
    }

    private Point64 P64(Pt p) => new((long)Math.Round((p.X - _ox) * Regiao.Escala), (long)Math.Round((p.Y - _oy) * Regiao.Escala));
    private Regiao R(Paths64 c) => new(c, _ox, _oy);
    private Regiao Vazia() => R(new Paths64());

    private Regiao UnirQuads(List<IReadOnlyList<Pt>> quads)
    {
        var subj = new Paths64(quads.Count);
        foreach (var q in quads)
        {
            if (q == null || q.Count < 3) continue;
            var c = new Path64(q.Count);
            foreach (var p in q) c.Add(P64(p));
            double a = Clipper.Area(c);
            if (Math.Abs(a) < 1) continue;
            if (a < 0) c.Reverse();
            subj.Add(c);
        }
        if (subj.Count == 0) return Vazia();
        var uni = Clipper.Union(subj, FillRule.NonZero);
        // fecha as frestas entre secoes vizinhas e entre pista e esquina (medido na Waldyr: 2 a 24 cm) sem mudar o contorno
        double f = Opcoes.FechamentoFresta * Regiao.Escala;
        uni = Clipper.InflatePaths(uni, f, JoinType.Miter, EndType.Polygon);
        uni = Clipper.InflatePaths(uni, -f, JoinType.Miter, EndType.Polygon);
        uni = Clipper.SimplifyPaths(uni, 2);
        return R(FecharDentes(uni));
    }

    /// <summary>
    /// Fecha os "dentes" do pavimento: frestas transversais curtas, mais fundas que compridas. Canteiro estreito, ponta de
    /// ilha e canto do contorno nao sao dente (compridos ao longo da via, ou pequenos demais) e ficam como estao.
    /// </summary>
    private Paths64 FecharDentes(Paths64 uni)
    {
        double max = Opcoes.DenteMax;
        if (max < 0.31 || uni.Count == 0) return uni;
        double r = 0.5 * max * Regiao.Escala;
        var fechado = Clipper.InflatePaths(Clipper.InflatePaths(uni, r, JoinType.Miter, EndType.Polygon), -r, JoinType.Miter, EndType.Polygon);
        var dentes = new Paths64();
        var falta = Clipper.Difference(fechado, uni, FillRule.NonZero);
        // o fechamento tambem deixa fiapos de centimetros ao longo do bordo, que ligariam um dente ao outro: saem antes
        const double fiapo = 30;
        var grossa = Clipper.InflatePaths(Clipper.InflatePaths(falta, -fiapo, JoinType.Miter, EndType.Polygon), fiapo, JoinType.Miter, EndType.Polygon);
        foreach (var parte in R(grossa).Partes())
        {
            if (parte.Area < 0.05) continue;
            double sMin = double.MaxValue, sMax = double.MinValue, oMin = double.MaxValue, oMax = double.MinValue;
            foreach (var anel in parte.Aneis())
                foreach (var p in anel)
                {
                    var ea = Eixo.Projetar(p);
                    sMin = Math.Min(sMin, ea.Estaca); sMax = Math.Max(sMax, ea.Estaca);
                    oMin = Math.Min(oMin, ea.Afast); oMax = Math.Max(oMax, ea.Afast);
                }
            double comp = sMax - sMin, fundo = oMax - oMin;
            if (comp > max + 0.05 || fundo < 2 * comp) continue;
            // o dente inteiro, ate a ponta fina dele
            dentes.AddRange(Clipper.Intersect(Clipper.InflatePaths(parte.Caminhos, 2 * fiapo, JoinType.Miter, EndType.Polygon), falta, FillRule.NonZero));
        }
        if (dentes.Count == 0) return uni;
        var soma = new Paths64(uni); soma.AddRange(dentes);
        soma = Clipper.Union(soma, FillRule.NonZero);
        soma = Clipper.InflatePaths(Clipper.InflatePaths(soma, 2, JoinType.Miter, EndType.Polygon), -2, JoinType.Miter, EndType.Polygon);
        return Clipper.SimplifyPaths(soma, 2);
    }

    /// <summary>
    /// Liga os vaos do bordo. A ligacao atravessa paralela a divisa vizinha (sem divisa, em reta pelo eixo). Onde ha uma
    /// linha desenhada a menos de <see cref="OpcoesModelo.ColarNaLinha"/> dessa ligacao, a borda da faixa segue a linha: a
    /// linha de continuidade pintada na boca da rua, ou o bordo que ficou fora da cadeia por virar a esquina na mesma
    /// polilinha. Sem isso sobrava uma tira de centimetros entre a hachura da faixa e a linha (pedido de 19/12/2026).
    /// </summary>
    private void AjustarVaosDasGuias(List<Cadeia> guias, List<Cadeia> divisas, List<Cadeia> soltas)
    {
        var op = Opcoes;
        var linhas = divisas.Concat(soltas).ToList();
        // a linha existe de verdade na estaca (nao e um vao dela, ligado pelo eixo)
        static bool Desenhada(Cadeia c, double s) => c.Cobre(s) && !c.Vaos.Any(x => s > x.De + 1e-6 && s < x.Ate - 1e-6);
        foreach (var g in guias)
            foreach (var v in g.Vaos)
            {
                if (v.Ate - v.De <= op.ToleranciaVao) continue;
                double o0 = g.Afast(v.De), o1 = g.Afast(v.Ate);
                Cadeia? ref_ = null; double melhor = double.MaxValue, r0 = 0, r1 = 0;
                foreach (var d in divisas)
                {
                    if (d.Inicio > v.De || d.Fim < v.Ate) continue;
                    double d0 = o0 - d.Afast(v.De), d1 = o1 - d.Afast(v.Ate);
                    if (d0 * d1 <= 0) continue;
                    double a0 = Math.Abs(d0), a1 = Math.Abs(d1);
                    if (a0 < op.LarguraMinFaixa || a1 < op.LarguraMinFaixa || a0 > 8 || a1 > 8) continue;
                    if (a0 + a1 < melhor) { melhor = a0 + a1; ref_ = d; r0 = d0; r1 = d1; }
                }
                double Ligacao(double s)
                {
                    double t = (s - v.De) / (v.Ate - v.De);
                    return ref_ != null ? ref_.Afast(s) + r0 + (r1 - r0) * t : o0 + (o1 - o0) * t;
                }
                var perto = op.ColarNaLinha > 0
                    ? linhas.Where(c => c != ref_ && c.Fim > v.De && c.Inicio < v.Ate).ToList()
                    : new List<Cadeia>();
                var est = new SortedSet<double>();
                for (double s = Math.Ceiling(v.De); s < v.Ate; s += 1) est.Add(s);
                if (ref_ != null) foreach (var p in ref_.Pontos) est.Add(p.Estaca);
                foreach (var c in perto) foreach (var p in c.Pontos) est.Add(p.Estaca);
                est.RemoveWhere(s => s <= v.De + 0.05 || s >= v.Ate - 0.05);
                // cada linha vale num intervalo seguido de estacas em que fica dentro da tolerancia; das pontas do intervalo
                // sai o pedaco em que ela se afasta depressa da ligacao (o rabo da curva do meio-fio virando a esquina, que
                // deixava um dente na borda da faixa). No meio do intervalo nao ha corte: a borda nao fica indo e voltando.
                var lista = est.ToList();
                var afast = lista.Select(Ligacao).ToArray();
                var dist = Enumerable.Repeat(double.MaxValue, lista.Count).ToArray();
                bool colou = false;
                foreach (var c in perto)
                {
                    double Dif(double e) => c.Afast(e) - Ligacao(e);
                    bool Vale(int k) => Desenhada(c, lista[k]) && Math.Abs(Dif(lista[k])) <= op.ColarNaLinha;
                    // variacao da distancia a ligacao, por metro, de "de" para "ate" (dentro do intervalo)
                    double Desvio(double de, double ate)
                        => Math.Abs(ate - de) < 0.25 ? 0 : Math.Abs(Dif(ate) - Dif(de)) / Math.Abs(ate - de);
                    for (int k = 0; k < lista.Count; k++)
                    {
                        if (!Vale(k)) continue;
                        int i0 = k, i1 = k;
                        while (i1 + 1 < lista.Count && Vale(i1 + 1)) i1++;
                        k = i1;
                        while (i0 < i1 && Desvio(lista[i0], Math.Min(lista[i0] + 1, lista[i1])) > op.ColarDesvioMax) i0++;
                        while (i1 > i0 && Desvio(lista[i1], Math.Max(lista[i1] - 1, lista[i0])) > op.ColarDesvioMax) i1--;
                        if (lista[i1] - lista[i0] < 1.0) continue;
                        for (int q = i0; q <= i1; q++)
                        {
                            double d = Math.Abs(Dif(lista[q]));
                            if (d >= dist[q]) continue;
                            dist[q] = d; afast[q] = c.Afast(lista[q]); colou = true;
                        }
                    }
                }
                // buraco curto entre duas linhas (fim da continuidade, comeco do bordo): liga direto de uma a outra
                var novos = new List<EstAf>(lista.Count);
                for (int k = 0; k < lista.Count; k++)
                {
                    if (dist[k] == double.MaxValue)
                    {
                        int a = k - 1, b = k;
                        while (b < lista.Count && dist[b] == double.MaxValue) b++;
                        if (a >= 0 && b < lista.Count && lista[b] - lista[a] <= 1.5) { k = b - 1; continue; }
                    }
                    novos.Add(new EstAf(lista[k], afast[k]));
                }
                if (ref_ == null && !colou) continue;
                int i = g.Pontos.FindIndex(p => p.Estaca >= v.Ate - 1e-6);
                if (i < 0) continue;
                g.Pontos.InsertRange(i, novos);
            }
    }

    private List<double> Estacas(double de, double ate, Cadeia? a, Cadeia? b)
    {
        var l = new List<double> { de };
        double passo = Opcoes.Passo;
        for (double s = Math.Ceiling(de / passo) * passo; s < ate; s += passo) if (s > de + 1e-6) l.Add(s);
        foreach (var c in new[] { a, b })
            if (c != null)
                foreach (var p in c.Pontos)
                    if (p.Estaca > de + 1e-6 && p.Estaca < ate - 1e-6) l.Add(p.Estaca);
        l.Add(ate);
        l.Sort();
        var r = new List<double>(l.Count);
        foreach (double s in l) if (r.Count == 0 || s - r[^1] > 1e-4) r.Add(s);
        return r;
    }

    /// <summary>Poligono entre dois afastamentos (funcoes da estaca), de uma estaca a outra.</summary>
    private Paths64 Banda(Func<double, double> esq, Func<double, double> dir, double de, double ate, Cadeia? a = null, Cadeia? b = null)
    {
        if (ate - de < 1e-4) return new Paths64();
        var est = Estacas(de, ate, a, b);
        var c = new Path64(est.Count * 2);
        foreach (double s in est) c.Add(P64(Eixo.Ponto(s, esq(s))));
        for (int i = est.Count - 1; i >= 0; i--) c.Add(P64(Eixo.Ponto(est[i], dir(est[i]))));
        if (Clipper.Area(c) < 0) c.Reverse();
        return new Paths64 { c };
    }

    private void MontarTiras()
    {
        var op = Opcoes;
        double ini = Eixo.Inicio, fim = Eixo.Fim;
        var cortes = new List<double> { ini, fim };
        foreach (var c in Cadeias) { cortes.Add(Math.Max(ini, c.Inicio)); cortes.Add(Math.Min(fim, c.Fim)); }
        cortes.Sort();
        var abertos = new Dictionary<(int, int), Tira>();
        for (int i = 0; i + 1 < cortes.Count; i++)
        {
            double a = cortes[i], b = cortes[i + 1];
            if (b - a < 0.01) continue;
            double meio = 0.5 * (a + b);
            var ativas = Cadeias.Where(c => c.Cobre(meio)).OrderBy(c => c.Afast(meio)).ToList();
            var novos = new Dictionary<(int, int), Tira>();
            for (int k = 0; k <= ativas.Count; k++)
            {
                var esq = k == 0 ? null : ativas[k - 1];
                var dir = k == ativas.Count ? null : ativas[k];
                var chave = (esq?.Id ?? -1, dir?.Id ?? -2);
                if (abertos.TryGetValue(chave, out var t) && Math.Abs(t.Ate - a) < 0.011) t.Ate = b;
                else { t = new Tira { Esq = esq, Dir = dir, De = a, Ate = b, Busca = op.LarguraBusca }; Tiras.Add(t); }
                novos[chave] = t;
            }
            abertos = novos;
        }
        int id = 0;
        foreach (var t in Tiras)
        {
            t.Id = ++id;
            var banda = Banda(t.AfastEsq, t.AfastDir, t.De, t.Ate, t.Esq, t.Dir);
            double areaBanda = Math.Abs(Clipper.Area(banda)) / (Regiao.Escala * Regiao.Escala);
            t.Area = R(Clipper.Intersect(banda, Pavimento.Caminhos, FillRule.NonZero));
            t.LarguraMedia = areaBanda / Math.Max(1e-6, t.Ate - t.De);
            t.Cobertura = areaBanda > 1e-6 ? t.Area.Area / areaBanda : 0;
            t.EhFaixa = t.Esq != null && t.Dir != null && t.LarguraMedia >= op.LarguraMinFaixa
                && (t.Cobertura >= op.CoberturaFaixa || FaixaParcial(t));
        }
    }

    /// <summary>Pavimento so numa parte da tira, com quase tudo (80%) numa peca so, com a largura de uma faixa.</summary>
    private bool FaixaParcial(Tira t)
    {
        double comp = t.Ate - t.De;
        if (t.Cobertura < Opcoes.CoberturaFaixaParcial || comp < Opcoes.DivisaMin || t.Area.Area / comp < Math.Max(Opcoes.LarguraMinFaixa, 2.0)) return false;
        var partes = t.Area.Partes();
        return partes.Count >= 1 && partes.Max(p => p.Area) >= 0.8 * t.Area.Area;
    }

    private static double Centro(Tira t, double s) => 0.5 * (t.AfastEsq(s) + t.AfastDir(s));

    private void Numerar(List<AjusteFaixa> ajustes)
    {
        var faixas = Faixas.ToList();
        if (faixas.Count == 0) return;
        // 0) cruzamento sem sinalizacao: tira de meio-fio a meio-fio, bem mais larga que as faixas que chegam (duas ou mais) e que saem (duas ou mais).
        // Ela e area a parte, e cada faixa segue do seu lado: liga a que chega a que sai mais alinhada com ela. Antes a faixa
        // da direita passava a da esquerda depois do cruzamento (Sinfronio 59+00, 30/12/2026)
        var ligas = new List<(double Nota, Tira A, Tira B)>();
        foreach (var j in faixas.ToList())
        {
            // de meio-fio a meio-fio (sem divisa dos lados): a mudanca de faixa entre duas linhas nao e cruzamento
            if (j.Ate - j.De > 2 * Opcoes.VaoFaixaInterrompida || j.Esq?.Tipo != Cadeia.Guia || j.Dir?.Tipo != Cadeia.Guia) continue;
            var entra = faixas.Where(a => a != j && Math.Abs(a.Ate - j.De) <= 0.02).ToList();
            var sai = faixas.Where(b => b != j && Math.Abs(b.De - j.Ate) <= 0.02).ToList();
            if (entra.Count < 2 || sai.Count < 2 || j.LarguraMedia < 1.5 * entra.Concat(sai).Max(t => t.LarguraMedia)) continue;
            j.EhFaixa = false; j.Sequencia = 0;
            faixas.Remove(j);
            foreach (var a in entra)
                foreach (var b in sai)
                {
                    double dif = Math.Abs(Centro(a, a.Ate) - Centro(b, b.De));
                    if (dif <= Opcoes.DifCruzamento) ligas.Add((dif, a, b));
                }
        }
        // 1) sequencias: a tira seguinte que divide uma linha com esta e a continuacao da mesma faixa
        foreach (var a in faixas)
            foreach (var b in faixas)
            {
                if (a == b || Math.Abs(b.De - a.Ate) > 0.02) continue;
                double dif = Math.Abs(Centro(a, a.Ate) - Centro(b, b.De));
                bool mesmaLinha = a.Esq == b.Esq || a.Dir == b.Dir;
                if (!mesmaLinha && dif > 1.0) continue;
                ligas.Add((dif, a, b));
            }
        var prox = new Dictionary<Tira, Tira>(); var ant = new Dictionary<Tira, Tira>();
        foreach (var l in ligas.OrderBy(l => l.Nota))
        {
            if (prox.ContainsKey(l.A) || ant.ContainsKey(l.B)) continue;
            prox[l.A] = l.B; ant[l.B] = l.A;
        }
        var seqs = new List<List<Tira>>();
        foreach (var t in faixas.Where(t => !ant.ContainsKey(t)).OrderBy(t => t.De))
        {
            var l = new List<Tira>(); var c = t;
            while (true) { l.Add(c); c.Sequencia = seqs.Count + 1; if (!prox.TryGetValue(c, out var n)) break; c = n; }
            seqs.Add(l);
        }
        // 1a) sequencia so de tiras mais largas que uma faixa e mais largas que compridas (boca da rua lateral entre dois
        // bordos) e area a parte; a tira larga que continua uma faixa (ponta da via sem linhas) ou que corre ao longo da via
        // (rua sem sinalizacao) segue faixa
        var largas = seqs.Where(l => l.All(t => t.LarguraMedia > Opcoes.LarguraMaxFaixa)
            && l[^1].Ate - l[0].De < l.Max(t => t.LarguraMedia)).ToList();
        if (largas.Count > 0)
        {
            foreach (var l in largas) foreach (var t in l) { t.EhFaixa = false; t.Sequencia = 0; }
            seqs.RemoveAll(largas.Contains); faixas.RemoveAll(t => !t.EhFaixa);
            for (int i = 0; i < seqs.Count; i++) foreach (var t in seqs[i]) t.Sequencia = i + 1;
            if (seqs.Count == 0) return;
        }
        // 1b) faixa interrompida (avanco de calcada, parada) que volta no mesmo lugar logo adiante e a mesma faixa
        if (Opcoes.VaoFaixaInterrompida > 0 && seqs.Count > 1)
        {
            double CentroEm(List<Tira> l, double s) { var t = l.FirstOrDefault(u => u.Cobre(s)) ?? (s < l[0].De ? l[0] : l[^1]); return Centro(t, Math.Clamp(s, t.De, t.Ate)); }
            var pares = new List<(double Nota, List<Tira> A, List<Tira> B)>();
            foreach (var a in seqs)
                foreach (var b in seqs)
                {
                    if (a == b) continue;
                    double vao = b[0].De - a[^1].Ate;
                    if (vao <= 0.02 || vao > Opcoes.VaoFaixaInterrompida) continue;
                    double ca = CentroEm(a, a[^1].Ate - Math.Min(5, 0.5 * (a[^1].Ate - a[0].De)));
                    double cb = CentroEm(b, b[0].De + Math.Min(5, 0.5 * (b[^1].Ate - b[0].De)));
                    double dif = Math.Abs(ca - cb);
                    if (dif > 0.8) continue;
                    // no vao nenhuma outra faixa corre no mesmo lugar
                    double meio = 0.5 * (a[^1].Ate + b[0].De), cm = 0.5 * (ca + cb);
                    if (faixas.Any(t => t.Cobre(meio) && Math.Abs(Centro(t, meio) - cm) < 1.0)) continue;
                    pares.Add((vao + 10 * dif, a, b));
                }
            var juntas = new Dictionary<List<Tira>, List<Tira>>();
            var usadasA = new HashSet<List<Tira>>(); var usadasB = new HashSet<List<Tira>>();
            foreach (var p in pares.OrderBy(p => p.Nota))
            {
                if (usadasA.Contains(p.A) || usadasB.Contains(p.B)) continue;
                usadasA.Add(p.A); usadasB.Add(p.B); juntas[p.A] = p.B;
            }
            if (juntas.Count > 0)
            {
                var novas = new List<List<Tira>>();
                foreach (var l in seqs.Where(l => !usadasB.Contains(l)))
                {
                    var n = new List<Tira>(l); var c = l; var vistas = new HashSet<List<Tira>> { l };
                    while (juntas.TryGetValue(c, out var d) && vistas.Add(d)) { n.AddRange(d); c = d; }
                    novas.Add(n);
                }
                seqs = novas;
                for (int i = 0; i < seqs.Count; i++) foreach (var t in seqs[i]) t.Sequencia = i + 1;
            }
        }
        // 2) principais numeradas da esquerda para a direita; adicionais (curtas) depois
        double Comp(List<Tira> l) => l.Sum(t => t.Ate - t.De);
        double Medio(List<Tira> l) => l.Sum(t => (t.Ate - t.De) * Centro(t, 0.5 * (t.De + t.Ate))) / Math.Max(1e-9, Comp(l));
        bool Juntas(List<Tira> a, List<Tira> b) => a[0].De < b[^1].Ate - 0.5 && b[0].De < a[^1].Ate - 0.5;
        bool AEsquerda(List<Tira> a, List<Tira> b)
        {
            double de = Math.Max(a[0].De, b[0].De), ate = Math.Min(a[^1].Ate, b[^1].Ate), s = 0.5 * (de + ate);
            var ta = a.FirstOrDefault(t => t.Cobre(s)); var tb = b.FirstOrDefault(t => t.Cobre(s));
            if (ta == null || tb == null) return Medio(a) < Medio(b);
            return Centro(ta, s) < Centro(tb, s);
        }
        double maior = seqs.Max(Comp);
        var principais = seqs.Where(l => Comp(l) >= Opcoes.FracaoFaixaAdicional * maior).OrderBy(Medio).ToList();
        var numero = new Dictionary<List<Tira>, int>();
        foreach (var l in principais)
        {
            int n = 1;
            foreach (var (outra, num) in numero)
                if (Juntas(outra, l) && AEsquerda(outra, l)) n = Math.Max(n, num + 1);
            numero[l] = n;
        }
        int ultimo = numero.Count > 0 ? numero.Values.Max() : 0;
        foreach (var l in seqs.Where(l => !numero.ContainsKey(l)).OrderBy(l => l[0].De).ThenBy(Medio))
            numero[l] = ++ultimo;
        foreach (var (l, n) in numero) foreach (var t in l) t.Numero = n;
        // 3) numeros dados pelo usuario valem para a sequencia inteira
        foreach (var a in ajustes.Where(a => !a.SoTira))
        {
            var t = FaixaEm(a.Estaca, a.Afast);
            if (t == null || a.Numero <= 0) continue;
            foreach (var u in faixas.Where(u => u.Sequencia == t.Sequencia)) u.Numero = a.Numero;
        }
        // 4) os de uma tira so (Juntar faixas) mandam por ultimo
        foreach (var a in ajustes.Where(a => a.SoTira))
            if (a.Numero > 0 && FaixaEm(a.Estaca, a.Afast) is Tira t) t.Numero = a.Numero;
    }

    private void MontarAreas(List<AjusteArea> unioes, IReadOnlyList<IReadOnlyList<Pt>> cortes)
    {
        var op = Opcoes;
        // tudo o que e pavimento e nao e faixa: bocas de rua, aberturas de canteiro, esquinas, sobras
        var faixas = new Paths64();
        foreach (var t in Faixas) faixas.AddRange(t.Area.Caminhos);
        var resto = Clipper.Difference(Pavimento.Caminhos, faixas, FillRule.NonZero);
        // tira as linguas finas (sobras de centimetros ao longo do bordo) que ligariam uma area a outra
        double f = 0.5 * op.LarguraMinParte * Regiao.Escala;
        var limpo = Clipper.InflatePaths(Clipper.InflatePaths(resto, -f, JoinType.Miter, EndType.Polygon), f, JoinType.Miter, EndType.Polygon);
        limpo = Clipper.Intersect(limpo, resto, FillRule.NonZero);
        foreach (var parte in R(limpo).Partes())
        {
            double area = parte.Area;
            if (area < op.AreaMinParte) continue;
            if (2 * area / Math.Max(1e-6, parte.Perimetro()) < op.LarguraMinParte) continue;
            Areas.Add(Medir(parte));
        }
        Areas.Sort((x, y) => x.De != y.De ? x.De.CompareTo(y.De) : x.AfastMin.CompareTo(y.AfastMin));
        for (int i = 0; i < Areas.Count; i++) Areas[i].Codigo = "A" + (i + 1);
        DividirAreas(cortes);
        for (int i = 0; i < Areas.Count; i++) Areas[i].Id = i + 1;
        foreach (var u in unioes)
        {
            var a = AreaEm(Eixo.PontoLivre(u.Estaca, u.Afast));
            if (a != null) a.UnidaAFaixa = Math.Max(0, u.Faixa);
        }
    }

    /// <summary>
    /// Divisa manual (PAV-DIVISA) que atravessa uma area a parte de bordo a bordo divide a area (pedido de 30/12/2026,
    /// rotatoria do SL20), em qualquer direcao. Ponta a ate o Gap tolerance do bordo e estendida ate ele. Os pedacos ficam com
    /// o codigo da area e um sufixo (A10.1, A10.2...), assim as outras areas nao mudam de numero; trechos e unioes, que
    /// guardam um ponto dentro da area, ficam no pedaco onde esta o ponto. Linha que entra na area e nao fecha vai para Pendencias.
    /// </summary>
    private void DividirAreas(IReadOnlyList<IReadOnlyList<Pt>> linhas)
    {
        if (linhas.Count == 0 || Areas.Count == 0) return;
        var op = Opcoes;
        double tol = PontaAteOBordo(op);
        var validas = linhas.Where(l => l.Count >= 2).ToList();
        var novas = new List<AreaAParte>();
        foreach (var a in Areas)
        {
            var cortes = new List<(IReadOnlyList<Pt> Linha, Paths64 Faixa, double Dentro)>();
            foreach (var l in validas)
            {
                if (!Perto(a, l)) continue;
                Paths64 faixa = Faixa(EstenderAteBordo(a.Area, l, tol));
                if (Candidata(a, l, faixa, out double dentro)) cortes.Add((l, faixa, dentro));
            }
            if (cortes.Count == 0) { novas.Add(a); continue; }
            var todas = new Paths64();
            foreach (var c in cortes) todas = Clipper.Union(todas, c.Faixa, FillRule.NonZero);
            List<Regiao> partes = Cortar(a.Area, todas, op.AreaMinParte);
            // linha que nao separa um pedaco do outro (nao chega ao bordo, ou um corte so num anel): Pendencias
            foreach (var c in cortes.Where(c => c.Dentro >= 1.0 && !Separa(c.Linha, partes)))
            {
                double falta = c.Linha.Where(p => a.Area.Contem(p)).Select(p => DistanciaAoContorno(a.Area, p)).DefaultIfEmpty(0).Max();
                var meio = Eixo.Projetar(c.Linha[c.Linha.Count / 2]);
                double de = c.Linha.Min(p => Eixo.Projetar(p).Estaca), ate = c.Linha.Max(p => Eixo.Projetar(p).Estaca);
                Pendencias.Add(new Pendencia(Cadeia.Divisa, de, Math.Max(ate, de + 0.01), meio.Afast,
                    falta > tol ? $"Divisa manual entra na área {a.Codigo} e não chega ao bordo (faltam {falta:0.00} m): não divide a área."
                    : $"Divisa manual atravessa a área {a.Codigo} mas não separa pedaços dela (falta outra linha): não divide a área."));
            }
            if (partes.Count < 2) { novas.Add(a); continue; }
            var pedacos = partes.Select(Medir).OrderBy(x => x.De).ThenBy(x => x.AfastMin).ToList();
            for (int k = 0; k < pedacos.Count; k++) pedacos[k].Codigo = a.Codigo + "." + (k + 1);
            novas.AddRange(pedacos);
            Divisoes.Add((a.Codigo, a.Area.Area, pedacos));
        }
        Areas.Clear();
        Areas.AddRange(novas);
    }

    /// <summary>
    /// Pedacos em que uma linha nova (divisa manual sendo desenhada) dividiria as areas a parte de agora; so as que ela
    /// divide. Para a previa do C3DPAVDIVISA.
    /// </summary>
    public List<(AreaAParte Area, List<Regiao> Pedacos)> Corte(IReadOnlyList<Pt> linha)
    {
        var r = new List<(AreaAParte, List<Regiao>)>();
        if (linha.Count < 2) return r;
        double tol = PontaAteOBordo(Opcoes);
        foreach (var a in Areas)
        {
            if (!Perto(a, linha)) continue;
            Paths64 faixa = Faixa(EstenderAteBordo(a.Area, linha, tol));
            if (!Candidata(a, linha, faixa, out _)) continue;
            List<Regiao> partes = Cortar(a.Area, faixa, Opcoes.AreaMinParte);
            if (partes.Count > 1) r.Add((a, partes));
        }
        return r;
    }

    /// <summary>
    /// A linha (tira fina) entra na area e passa a maior parte do seu caminho no pavimento dentro dela (a que corre pelas
    /// faixas e divisa de faixa, que encosta na area ou entra um pouco: nao corta a area). "dentro": metros dentro da area.
    /// </summary>
    private bool Candidata(AreaAParte a, IReadOnlyList<Pt> linha, Paths64 faixa, out double dentro)
    {
        dentro = 0;
        // linha que corre pelo bordo da area (ex.: a que fecha a faixa na boca de rua) nao a atravessa
        if (Interior(a.Area, linha) < 0.5) return false;
        var (bx1, by1, bx2, by2) = Caixa(a.Area.Caminhos);
        var (lx1, ly1, lx2, ly2) = Caixa(faixa);
        if (lx2 < bx1 || lx1 > bx2 || ly2 < by1 || ly1 > by2) return false;
        double M2(Paths64 c) => Math.Abs(Clipper.Area(c)) / (Regiao.Escala * Regiao.Escala);
        dentro = M2(Clipper.Intersect(a.Area.Caminhos, faixa, FillRule.NonZero)) / LarguraDoCorte;
        if (dentro < 0.5) return false;
        double noPavimento = M2(Clipper.Intersect(Pavimento.Caminhos, faixa, FillRule.NonZero)) / LarguraDoCorte;
        return dentro >= 0.5 * noPavimento;
    }

    /// <summary>Metros da linha com area dos dois lados (5 cm para cada lado), em amostras a cada 0,25 m.</summary>
    private static double Interior(Regiao a, IReadOnlyList<Pt> l)
    {
        const double d = 0.05, passo = 0.25;
        double r = 0;
        for (int i = 1; i < l.Count; i++)
        {
            Pt p = l[i - 1], q = l[i];
            double dx = q.X - p.X, dy = q.Y - p.Y, n = Math.Sqrt(dx * dx + dy * dy);
            if (n < 1e-6) continue;
            double nx = -dy / n * d, ny = dx / n * d;
            for (double s = 0.5 * passo; s < n; s += passo)
            {
                double x = p.X + dx * s / n, y = p.Y + dy * s / n;
                if (a.Contem(new Pt(x + nx, y + ny)) && a.Contem(new Pt(x - nx, y - ny))) r += passo;
            }
        }
        return r;
    }

    /// <summary>A linha tem pedacos diferentes dos dois lados em algum ponto (amostras a cada metro).</summary>
    private static bool Separa(IReadOnlyList<Pt> l, List<Regiao> partes)
    {
        if (partes.Count < 2) return false;
        const double d = 0.05;
        for (int i = 1; i < l.Count; i++)
        {
            Pt p = l[i - 1], q = l[i];
            double dx = q.X - p.X, dy = q.Y - p.Y, n = Math.Sqrt(dx * dx + dy * dy);
            if (n < 1e-6) continue;
            double nx = -dy / n * d, ny = dx / n * d;
            for (double s = 0.5; s < n; s += 1.0)
            {
                double x = p.X + dx * s / n, y = p.Y + dy * s / n;
                int e = partes.FindIndex(r => r.Contem(new Pt(x + nx, y + ny)));
                int f = partes.FindIndex(r => r.Contem(new Pt(x - nx, y - ny)));
                if (e >= 0 && f >= 0 && e != f) return true;
            }
        }
        return false;
    }

    /// <summary>Largura (m) da tira fina que corta a area ao longo da divisa manual (devolvida aos pedacos depois).</summary>
    private const double LarguraDoCorte = 0.002;

    internal Paths64 Faixa(IReadOnlyList<Pt> l)
    {
        var caminho = new Path64(l.Select(P64));
        return Clipper.InflatePaths(new Paths64 { caminho }, 0.5 * LarguraDoCorte * Regiao.Escala, JoinType.Miter, EndType.Butt);
    }

    /// <summary>
    /// Quanto a ponta da divisa manual dentro da area pode ser esticada ate o bordo: o Gap tolerance, no maximo 2 m (o Gap
    /// tolerance serve aos vaos ao longo do eixo e chega a dezenas de metros; numa area, a linha curta demais deve virar
    /// pendencia, nao cortar sozinha).
    /// </summary>
    internal static double PontaAteOBordo(OpcoesModelo op) => Math.Clamp(op.ToleranciaVao, 0.05, 2.0);

    /// <summary>A linha passa pela caixa da area (com folga de 1 m).</summary>
    private static bool Perto(AreaAParte a, IReadOnlyList<Pt> l)
    {
        var (bx1, by1, bx2, by2) = Caixa(a.Area.Caminhos);
        double ox = a.Area.Ox, oy = a.Area.Oy, f = 1.0;
        double x1 = bx1 / Regiao.Escala + ox - f, x2 = bx2 / Regiao.Escala + ox + f, y1 = by1 / Regiao.Escala + oy - f, y2 = by2 / Regiao.Escala + oy + f;
        return !(l.All(p => p.X < x1) || l.All(p => p.X > x2) || l.All(p => p.Y < y1) || l.All(p => p.Y > y2));
    }

    /// <summary>
    /// Ponta da linha que fica dentro da area e esticada ate sair dela, se o bordo estiver ate "tol" metros (Gap tolerance);
    /// ponta fora da area fica como esta (a linha ja passou do bordo).
    /// </summary>
    internal static List<Pt> EstenderAteBordo(Regiao a, IReadOnlyList<Pt> l, double tol)
    {
        var r = l.ToList();
        Pt Puxar(Pt p, Pt viz)
        {
            if (!a.Contem(p)) return p;
            double dx = p.X - viz.X, dy = p.Y - viz.Y, n = Math.Sqrt(dx * dx + dy * dy);
            if (n < 1e-9) return p;
            dx /= n; dy /= n;
            for (double t = 0.05; t <= tol + 1e-9; t += 0.05)
                if (!a.Contem(new Pt(p.X + dx * t, p.Y + dy * t))) return new Pt(p.X + dx * (t + 0.05), p.Y + dy * (t + 0.05));
            return p;
        }
        r[0] = Puxar(l[0], l[1]);
        r[^1] = Puxar(l[^1], l[^2]);
        return r;
    }

    /// <summary>Linha com as duas pontas esticadas (ao longo do primeiro e do ultimo segmento).</summary>
    internal static List<Pt> Estender(IReadOnlyList<Pt> l, double d)
    {
        var r = l.ToList();
        Pt Puxar(Pt a, Pt b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, n = Math.Sqrt(dx * dx + dy * dy);
            return n < 1e-9 ? a : new Pt(a.X + dx / n * d, a.Y + dy / n * d);
        }
        r[0] = Puxar(l[0], l[1]);
        r[^1] = Puxar(l[^1], l[^2]);
        return r;
    }

    /// <summary>
    /// Pedacos de uma area cortada pela tira fina. A tira volta para os pedacos (a soma das areas fica igual a da area);
    /// pedaco menor que o minimo fica com o maior.
    /// </summary>
    internal List<Regiao> Cortar(Regiao p, Paths64 faixa, double minimo)
    {
        var resto = Clipper.Difference(p.Caminhos, faixa, FillRule.NonZero);
        var grandes = R(resto).Partes().Where(x => x.Area >= minimo).OrderBy(x => x.Area).ToList();
        if (grandes.Count < 2) return new List<Regiao> { p };
        var r = new List<Regiao>();
        var dados = new Paths64();
        for (int i = 0; i < grandes.Count - 1; i++)
        {
            var gordo = Clipper.InflatePaths(grandes[i].Caminhos, LarguraDoCorte * Regiao.Escala, JoinType.Miter, EndType.Polygon);
            var g = Clipper.Difference(Clipper.Intersect(p.Caminhos, gordo, FillRule.NonZero), dados, FillRule.NonZero);
            r.Add(R(g));
            dados = Clipper.Union(dados, g, FillRule.NonZero);
        }
        r.Add(R(Clipper.Difference(p.Caminhos, dados, FillRule.NonZero)));
        return r;
    }

    private static double DistanciaAoContorno(Regiao r, Pt p)
    {
        double melhor = double.MaxValue;
        foreach (var anel in r.Aneis())
            for (int i = 0; i < anel.Count; i++)
            {
                Pt a = anel[i], b = anel[(i + 1) % anel.Count];
                double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
                double t = l2 < 1e-12 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1);
                double ex = a.X + t * dx - p.X, ey = a.Y + t * dy - p.Y;
                melhor = Math.Min(melhor, Math.Sqrt(ex * ex + ey * ey));
            }
        return melhor;
    }

    private static (long, long, long, long) Caixa(Paths64 c)
    {
        long x1 = long.MaxValue, y1 = long.MaxValue, x2 = long.MinValue, y2 = long.MinValue;
        foreach (var path in c)
            foreach (var q in path) { x1 = Math.Min(x1, q.X); y1 = Math.Min(y1, q.Y); x2 = Math.Max(x2, q.X); y2 = Math.Max(y2, q.Y); }
        return (x1, y1, x2, y2);
    }

    /// <summary>Area a parte (estacas, afastamentos, referencia e faixa vizinha) de uma regiao.</summary>
    private AreaAParte Medir(Regiao parte)
    {
        var a = new AreaAParte { Area = parte };
        double sMin = double.MaxValue, sMax = double.MinValue, oMin = double.MaxValue, oMax = double.MinValue;
        foreach (var anel in parte.Aneis())
            foreach (var p in anel)
            {
                var ea = Eixo.Projetar(p);
                sMin = Math.Min(sMin, ea.Estaca); sMax = Math.Max(sMax, ea.Estaca);
                oMin = Math.Min(oMin, ea.Afast); oMax = Math.Max(oMax, ea.Afast);
            }
        a.De = sMin; a.Ate = sMax; a.AfastMin = oMin; a.AfastMax = oMax;
        a.Referencia = Eixo.ProjetarLivre(parte.PontoInterno());
        // faixa vizinha: a que tem mais contato com a area
        var gorda = Clipper.InflatePaths(parte.Caminhos, 0.10 * Regiao.Escala, JoinType.Miter, EndType.Polygon);
        double melhor = 0;
        foreach (var t in Faixas.Where(t => t.De <= sMax + 1 && t.Ate >= sMin - 1))
        {
            double c = Math.Abs(Clipper.Area(Clipper.Intersect(gorda, t.Area.Caminhos, FillRule.NonZero)));
            if (c > melhor) { melhor = c; a.FaixaVizinha = t.Numero; }
        }
        return a;
    }

    private void ListarPendencias()
    {
        foreach (var c in Cadeias)
            foreach (var v in c.Vaos)
            {
                double comp = v.Ate - v.De;
                if (comp <= Opcoes.ToleranciaVao) continue;
                string que = c.Tipo == Cadeia.Guia ? "Bordo" : "Divisa";
                Pendencias.Add(new Pendencia(c.Tipo, v.De, v.Ate, c.Afast(0.5 * (v.De + v.Ate)),
                    $"{que} sem linha por {comp:0.0} m: ligado seguindo o eixo."));
            }
        foreach (var t in Tiras)
            if (!t.EhFaixa && t.Esq != null && t.Dir != null && t.Cobertura >= Opcoes.CoberturaFaixa
                && t.LarguraMedia < Opcoes.LarguraMinFaixa && t.LarguraMedia > 0.05 && t.Ate - t.De > 5)
                Pendencias.Add(new Pendencia("estreita", t.De, t.Ate, 0.5 * (t.AfastEsq(t.De) + t.AfastDir(t.De)),
                    $"Tira de pavimento com {t.LarguraMedia:0.00} m entre duas linhas: estreita demais para ser faixa."));
        // so interessa onde ha pavimento
        double pMin = double.MaxValue, pMax = double.MinValue;
        foreach (var anel in Pavimento.Aneis())
            foreach (var p in anel) { double e = Eixo.Projetar(p).Estaca; pMin = Math.Min(pMin, e); pMax = Math.Max(pMax, e); }
        Pendencias.RemoveAll(p => p.Ate < pMin || p.De > pMax);
        Pendencias.Sort((a, b) => a.De.CompareTo(b.De));
    }

    // ------------------------------------------------------------------ consultas

    public Tira? FaixaEm(double estaca, double afast)
        => Faixas.FirstOrDefault(t => t.Cobre(estaca) && afast >= t.AfastEsq(estaca) && afast <= t.AfastDir(estaca));

    /// <summary>
    /// Ponto no meio da faixa (estaca e afastamento) para achar de novo a faixa de um trecho quando a numeracao muda:
    /// no meio do pedaco do trecho que cai na faixa.
    /// </summary>
    public EstAf? ReferenciaDaFaixa(int numero, double s1, double s2)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        Tira? melhor = null; double maior = 0;
        foreach (var t in Faixas.Where(t => t.Numero == numero))
        {
            double sobre = Math.Min(s2, t.Ate) - Math.Max(s1, t.De);
            if (sobre > maior) { maior = sobre; melhor = t; }
        }
        melhor ??= Faixas.FirstOrDefault(t => t.Numero == numero);
        if (melhor == null) return null;
        double s = maior > 0 ? 0.5 * (Math.Max(s1, melhor.De) + Math.Min(s2, melhor.Ate)) : 0.5 * (melhor.De + melhor.Ate);
        return new EstAf(s, 0.5 * (melhor.AfastEsq(s) + melhor.AfastDir(s)));
    }

    /// <summary>
    /// Estacas entre as quais a faixa existe, contando as areas unidas a ela (a abertura de canteiro unida a faixa do
    /// canteiro leva o trecho ate o fim da abertura). Nulo quando a faixa nao existe.
    /// </summary>
    public (double De, double Ate)? ExtensaoDaFaixa(int numero)
    {
        double de = double.MaxValue, ate = double.MinValue;
        foreach (var t in Faixas.Where(t => t.Numero == numero)) { de = Math.Min(de, t.De); ate = Math.Max(ate, t.Ate); }
        if (de > ate) return null;
        foreach (var a in Areas.Where(a => a.UnidaAFaixa == numero)) { de = Math.Min(de, a.De); ate = Math.Max(ate, a.Ate); }
        return (Math.Max(de, Eixo.Inicio), Math.Min(ate, Eixo.Fim));
    }

    public Tira? FaixaEm(Pt p)
    {
        var ea = Eixo.Projetar(p);
        return FaixaEm(ea.Estaca, ea.Afast);
    }

    public AreaAParte? AreaEm(Pt p) => Areas.FirstOrDefault(a => a.Area.Contem(p));

    private Paths64 Janela(double s1, double s2, double oMin, double oMax)
        => Banda(_ => oMin, _ => oMax, s1, s2);

    /// <summary>Area da faixa de numero dado entre duas estacas (com as areas a parte unidas a ela).</summary>
    public Regiao RegiaoFaixa(int numero, double s1, double s2, bool comAreasUnidas = true)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        s1 = Math.Max(s1, Eixo.Inicio); s2 = Math.Min(s2, Eixo.Fim);
        if (s2 - s1 < 1e-3) return Vazia();
        var partes = new List<Regiao>(); double oMin = double.MaxValue, oMax = double.MinValue;
        foreach (var t in Faixas.Where(t => t.Numero == numero && t.De < s2 && t.Ate > s1))
        {
            partes.Add(t.Area);
            double a = Math.Max(s1, t.De), b = Math.Min(s2, t.Ate);
            foreach (double s in Estacas(a, b, t.Esq, t.Dir))
            {
                oMin = Math.Min(oMin, t.AfastEsq(s)); oMax = Math.Max(oMax, t.AfastDir(s));
            }
        }
        if (comAreasUnidas)
            foreach (var ar in Areas.Where(ar => ar.UnidaAFaixa == numero && ar.De < s2 && ar.Ate > s1))
            {
                partes.Add(ar.Area);
                oMin = Math.Min(oMin, ar.AfastMin); oMax = Math.Max(oMax, ar.AfastMax);
            }
        if (partes.Count == 0) return Vazia();
        Paths64 uni = Uniao(partes);
        var jan = Janela(s1, s2, oMin - 0.5, oMax + 0.5);
        return R(Clipper.Intersect(uni, jan, FillRule.NonZero));
    }

    // uniao das partes de uma faixa (o que mais pesa no RegiaoFaixa: no arraste do grip, 60 ms por trecho no VR742),
    // guardada pelas proprias partes: o arraste repete as mesmas a cada passo
    private readonly List<(List<Regiao> Partes, Paths64 Uniao)> _unioes = new();

    private Paths64 Uniao(List<Regiao> partes)
    {
        foreach (var (p, u) in _unioes)
            if (p.Count == partes.Count && p.Zip(partes).All(x => ReferenceEquals(x.First, x.Second))) return u;
        var soma = new Paths64();
        foreach (Regiao r in partes) soma.AddRange(r.Caminhos);
        var uni = Clipper.Union(soma, FillRule.NonZero);
        // as partes se tocam por uma aresta: fecha a fresta de 1 mm entre elas
        uni = Clipper.InflatePaths(uni, 2, JoinType.Miter, EndType.Polygon);
        uni = Clipper.InflatePaths(uni, -2, JoinType.Miter, EndType.Polygon);
        if (_unioes.Count >= 32) _unioes.RemoveAt(0);
        _unioes.Add((partes, uni));
        return uni;
    }

    /// <summary>Area a parte inteira, ou so o pedaco entre duas estacas.</summary>
    public Regiao RegiaoArea(AreaAParte a, double? s1 = null, double? s2 = null)
    {
        if (s1 == null || s2 == null) return a.Area;
        double x = Math.Max(Math.Min(s1.Value, s2.Value), Eixo.Inicio), y = Math.Min(Math.Max(s1.Value, s2.Value), Eixo.Fim);
        if (y - x < 1e-3) return Vazia();
        var jan = Janela(x, y, a.AfastMin - 0.5, a.AfastMax + 0.5);
        return R(Clipper.Intersect(a.Area.Caminhos, jan, FillRule.NonZero));
    }

    /// <summary>
    /// Pedaco da area entre as distancias d1 e d2 ao longo de um sentido proprio (cortes perpendiculares a ele), e nao entre
    /// estacas do eixo.
    /// </summary>
    public Regiao RegiaoArea(AreaAParte a, SentidoArea sen, double d1, double d2)
    {
        if (Math.Abs(d2 - d1) < 1e-3) return Vazia();
        var (_, _, l1, l2) = sen.Limites(a.Area);
        var c = new Path64(4);
        foreach (Pt p in sen.Faixa(d1, d2, l1 - 1, l2 + 1)) c.Add(P64(p));
        if (Clipper.Area(c) < 0) c.Reverse();
        return R(Clipper.Intersect(a.Area.Caminhos, new Paths64 { c }, FillRule.NonZero));
    }

    /// <summary>Fatia nova da area entre distancias ao longo de um sentido proprio.</summary>
    public Regiao FatiaNovaArea(AreaAParte a, SentidoArea sen, double d1, double d2)
    {
        Regiao toda = FatiaNovaArea(a);
        if (toda.Vazia) return toda;
        Regiao reg = RegiaoArea(a, sen, d1, d2);
        return reg.Vazia ? reg : R(Clipper.Intersect(toda.Caminhos, reg.Caminhos, FillRule.NonZero));
    }

    /// <summary>Menor e maior estaca do eixo que a regiao toca (como o diagrama e a planilha mostram o trecho).</summary>
    public (double De, double Ate)? EstacasDa(Regiao r)
    {
        if (r.Vazia) return null;
        double a = double.MaxValue, b = double.MinValue;
        foreach (var anel in r.Aneis()) foreach (Pt p in anel) { double s = Eixo.Projetar(p).Estaca; a = Math.Min(a, s); b = Math.Max(b, s); }
        return (Math.Max(a, Eixo.Inicio), Math.Min(b, Eixo.Fim));
    }

    /// <summary>Corta a regiao em duas na estaca do meio dela (para a surface que o Civil nao transforma em solido de uma vez).</summary>
    public List<Regiao> DividirNoMeio(Regiao regiao, double comprimentoMin)
    {
        var r = new List<Regiao>();
        if (regiao.Vazia) return r;
        var pr = regiao.Aneis().SelectMany(x => x).Select(p => Eixo.Projetar(p)).ToList();
        double s1 = pr.Min(x => x.Estaca), s2 = pr.Max(x => x.Estaca), o1 = pr.Min(x => x.Afast) - 0.5, o2 = pr.Max(x => x.Afast) + 0.5;
        if (s2 - s1 < comprimentoMin) return r;
        // corta em estaca inteira quando da
        double meio = (s1 + s2) / 2;
        if (s2 - s1 > 40) meio = Math.Round(meio / 20) * 20;
        Paths64 janela = Janela(s1 - 1, meio, o1, o2);
        foreach (Paths64 c in new[] { Clipper.Intersect(regiao.Caminhos, janela, FillRule.NonZero), Clipper.Difference(regiao.Caminhos, janela, FillRule.NonZero) })
            if (c.Count > 0) r.AddRange(R(c).Partes().Where(p => p.Area > 0.01));
        return r.Count > 1 ? r : new List<Regiao>();
    }

    /// <summary>
    /// Implantacao "so a fatia nova": o que sobra da regiao do lado de fora do asfalto existente. O bordo existente
    /// corta a regiao em pedacos; saem os pedacos que encostam no lado de dentro da faixa (as sementes).
    /// </summary>
    public Regiao FatiaNova(Regiao regiao, IEnumerable<Pt> sementes)
    {
        var sem = sementes.ToList();
        return Fatia(regiao, parte => sem.Any(parte.Contem));
    }

    /// <summary>
    /// Fatia nova da faixa entre duas estacas (do asfalto existente ate o bordo do pavimento). A fatia e calculada para a
    /// faixa inteira (com as areas unidas) e so depois cortada pelas estacas: cortar o trecho em qualquer ponto nao muda a
    /// soma (cortada antes, a rua existente de uma esquina unida ficava solta da faixa e contava como nova).
    /// </summary>
    public Regiao FatiaNovaFaixa(int numero, double s1, double s2)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        s1 = Math.Max(s1, Eixo.Inicio); s2 = Math.Min(s2, Eixo.Fim);
        if (s2 - s1 < 1e-3) return Vazia();
        if (!_fatiaDaFaixa.TryGetValue(numero, out var toda))
        {
            var sem = new List<Pt>();
            foreach (var t in Faixas.Where(t => t.Numero == numero))
                sem.AddRange(Sementes(t, t.De, t.Ate, soDivisa: true));
            // so as tiras da faixa: dentro de uma area unida o asfalto existente pode ser o de OUTRA faixa (abertura de
            // canteiro: a metade de la e da pista contraria) e, visto a partir desta, contava como novo
            var alvo = RegiaoFaixa(numero, Eixo.Inicio, Eixo.Fim, comAreasUnidas: false);
            toda = FecharVao(alvo, FatiaNova(alvo, sem), Faixas.Where(t => t.Numero != numero).Select(t => t.Area));
            // areas unidas a faixa: a parte nova de cada uma e a que ela tem como area isolada (existente = o que continua
            // ligado ao asfalto existente das faixas vizinhas, de qualquer numero)
            var soma = new Paths64(toda.Caminhos);
            int antes = soma.Count;
            foreach (var ar in Areas.Where(ar => ar.UnidaAFaixa == numero))
                soma.AddRange(FatiaNovaArea(ar).Caminhos);
            if (soma.Count > antes)
            {
                // a parte da faixa e a da area encostam por uma aresta que nao coincide ao milimetro: sem fechar a emenda
                // sobram aneis de area quase zero, e o Hatch nasce com contornos internos degenerados
                var limite = RegiaoFaixa(numero, Eixo.Inicio, Eixo.Fim);
                double f = Opcoes.EmendaDaAreaUnida * Regiao.Escala;
                var uni = Clipper.InflatePaths(Clipper.InflatePaths(Clipper.Union(soma, FillRule.NonZero), f, JoinType.Miter, EndType.Polygon), -f, JoinType.Miter, EndType.Polygon);
                toda = R(SemFiapos(Clipper.Intersect(uni, limite.Caminhos, FillRule.NonZero)));
            }
            _fatiaDaFaixa[numero] = toda;
        }
        if (toda.Vazia) return toda;
        var reg = RegiaoFaixa(numero, s1, s2);
        return reg.Vazia ? reg : R(SemFiapos(Clipper.Intersect(toda.Caminhos, reg.Caminhos, FillRule.NonZero)));
    }

    /// <summary>
    /// Intervalos de estaca onde o Alargamento da faixa entre s1 e s2 tem parte nova de fato (cada pedaco com pelo menos
    /// Implantacao.AreaMin). A barra do diagrama e a extensao mostrada vem daqui: um Alargamento lancado na faixa inteira com
    /// parte nova so em 45 m aparecia com 658 m (Levindo, 30/12/2026).
    /// </summary>
    public IReadOnlyList<(double De, double Ate)> IntervalosDoAlargamento(int numero, double s1, double s2)
    {
        if (s2 < s1) (s1, s2) = (s2, s1);
        var chave = (numero, Math.Round(s1, 3), Math.Round(s2, 3));
        if (_intervalosAlarg.TryGetValue(chave, out var r)) return r;
        Regiao nova = FatiaNovaFaixa(numero, s1, s2);
        r = nova.Vazia ? new List<(double, double)>() : Implantacao.Intervalos(this, nova, s1, s2);
        return _intervalosAlarg[chave] = r;
    }

    private readonly Dictionary<(int, double, double), List<(double De, double Ate)>> _intervalosAlarg = new();

    /// <summary>Tira os aneis (furos ou ilhas) de area desprezivel, menor que Opcoes.AreaMinAnel.</summary>
    private Paths64 SemFiapos(Paths64 caminhos)
    {
        double min = Opcoes.AreaMinAnel * Regiao.Escala * Regiao.Escala;
        if (min <= 0 || caminhos.All(c => Math.Abs(Clipper.Area(c)) >= min)) return caminhos;
        var limpo = new Paths64(caminhos.Count);
        foreach (var c in caminhos) if (Math.Abs(Clipper.Area(c)) >= min) limpo.Add(c);
        return limpo;
    }

    /// <summary>
    /// Junta a parte nova as tiras estreitas de pavimento existente do alvo que sobram entre ela e uma faixa vizinha
    /// (Opcoes.VaoAteFaixaVizinha). So entram as tiras que encostam nas duas.
    /// </summary>
    private Regiao FecharVao(Regiao alvo, Regiao nova, IEnumerable<Regiao> vizinhas)
    {
        if (nova.Vazia || Opcoes.VaoAteFaixaVizinha < 0.01) return nova;
        // so as vizinhas perto do alvo, recortadas numa janela em volta dele (com folga bem maior que o vao): o resultado e o
        // mesmo e a area pequena nao carrega a via inteira (Alargamento de area: 0,4 s para poucos ms no SL15)
        Rect64 jan = Clipper.GetBounds(alvo.Caminhos);
        long folga = (long)((2 * Opcoes.VaoAteFaixaVizinha + 1) * Regiao.Escala);
        jan = new Rect64(jan.left - folga, jan.top - folga, jan.right + folga, jan.bottom + folga);
        var viz = new Paths64();
        foreach (var v in vizinhas)
            foreach (Path64 c in v.Caminhos)
                if (Clipper.GetBounds(c).Intersects(jan)) viz.Add(c);
        if (viz.Count == 0) return nova;
        viz = Clipper.Intersect(viz, new Paths64 { jan.AsPath() }, FillRule.NonZero);
        if (viz.Count == 0) return nova;
        var todos = new Paths64(nova.Caminhos); todos.AddRange(viz);
        double meio = 0.5 * Opcoes.VaoAteFaixaVizinha * Regiao.Escala, toque = 0.02 * Regiao.Escala;
        var fechada = Clipper.InflatePaths(Clipper.InflatePaths(Clipper.Union(todos, FillRule.NonZero), meio, JoinType.Miter, EndType.Polygon), -meio, JoinType.Miter, EndType.Polygon);
        var vaos = Clipper.Intersect(Clipper.Difference(fechada, nova.Caminhos, FillRule.NonZero), alvo.Caminhos, FillRule.NonZero);
        if (vaos.Count == 0) return nova;
        var pertoNova = Clipper.InflatePaths(nova.Caminhos, toque, JoinType.Square, EndType.Polygon);
        var pertoViz = Clipper.InflatePaths(viz, toque, JoinType.Square, EndType.Polygon);
        // encosta ao longo de pelo menos 25 cm
        double min = 0.005 * Regiao.Escala * Regiao.Escala;
        bool Encosta(Regiao p, Paths64 em) => Math.Abs(Clipper.Area(Clipper.Intersect(p.Caminhos, em, FillRule.NonZero))) >= min;
        var soma = new Paths64(nova.Caminhos);
        foreach (var p in R(vaos).Partes())
            if (Encosta(p, pertoNova) && Encosta(p, pertoViz)) soma.AddRange(p.Caminhos);
        if (soma.Count == nova.Caminhos.Count) return nova;
        soma = Clipper.InflatePaths(Clipper.InflatePaths(Clipper.Union(soma, FillRule.NonZero), 4, JoinType.Miter, EndType.Polygon), -4, JoinType.Miter, EndType.Polygon);
        return R(Clipper.Intersect(soma, alvo.Caminhos, FillRule.NonZero));
    }

    private readonly Dictionary<int, Regiao> _fatiaDaFaixa = new();
    private readonly Dictionary<int, Regiao> _fatiaDaArea = new();

    /// <summary>
    /// Fatia nova de uma area a parte (isolada): o que fica do lado de fora do bordo existente. O lado de dentro e o que
    /// continua ligado ao asfalto existente das faixas vizinhas (junto das divisas) depois do corte pelo bordo existente.
    /// Ex.: esquina com raio aumentado = o pedaco entre a curva nova e o meio-fio antigo; a rua existente fica fora.
    /// Como na faixa, a fatia e a da area inteira, cortada depois pelas estacas.
    /// </summary>
    public Regiao FatiaNovaArea(AreaAParte a, double? s1 = null, double? s2 = null)
    {
        if (!_fatiaDaArea.TryGetValue(a.Id, out var toda))
        {
            var existente = ExistenteJuntoDa(a);
            // na esquina a sarjeta existente coberta pelo pavimento novo conta mesmo sem parte nova ao lado (decisao do
            // Heyvid, 19/12/2026): o bordo novo quase coincide com o existente e o asfalto toma o lugar da sarjeta
            toda = Fatia(a.Area, parte =>
                Math.Abs(Clipper.Area(Clipper.Intersect(parte.Caminhos, existente, FillRule.NonZero))) > 0.5 * Math.Abs(Clipper.Area(parte.Caminhos)),
                Opcoes.SarjetaSozinhaMin);
            toda = FecharVao(a.Area, toda, Faixas.Select(t => t.Area));
            double f = Opcoes.LimpezaDaFatia * Regiao.Escala;
            if (f > 0 && !toda.Vazia)
            {
                // fecha as fendas (cresce e encolhe) e tira os pescocos (encolhe e cresce), sem sair da area
                Paths64 p = Clipper.InflatePaths(toda.Caminhos, f, JoinType.Miter, EndType.Polygon);
                p = Clipper.InflatePaths(p, -2 * f, JoinType.Miter, EndType.Polygon);
                p = Clipper.InflatePaths(p, f, JoinType.Miter, EndType.Polygon);
                toda = R(SemFiapos(Clipper.Intersect(p, a.Area.Caminhos, FillRule.NonZero)));
            }
            _fatiaDaArea[a.Id] = toda;
        }
        if (toda.Vazia || s1 == null || s2 == null) return toda;
        var reg = RegiaoArea(a, s1, s2);
        return reg.Vazia ? reg : R(Clipper.Intersect(toda.Caminhos, reg.Caminhos, FillRule.NonZero));
    }

    /// <summary>
    /// Regiao menos as outras (o Alargamento prevalece sobre o trecho de faixa inteira no mesmo lugar: a solucao da faixa
    /// fica so na parte existente). Fiapos com menos de 2 cm saem.
    /// </summary>
    public Regiao Menos(Regiao regiao, IEnumerable<Regiao> outras)
    {
        var tira = new Paths64();
        foreach (Regiao o in outras) if (!o.Vazia) tira.AddRange(o.Caminhos);
        if (regiao.Vazia || tira.Count == 0) return regiao;
        var resto = Clipper.Difference(regiao.Caminhos, tira, FillRule.NonZero);
        if (resto.Count == 0) return Vazia();
        double f = 0.01 * Regiao.Escala;
        var aberta = Clipper.InflatePaths(Clipper.InflatePaths(resto, -f, JoinType.Miter, EndType.Polygon), f, JoinType.Miter, EndType.Polygon);
        return R(Clipper.Intersect(aberta, resto, FillRule.NonZero));
    }

    /// <summary>As duas regioes se sobrepoem em mais de 0,01 m2.</summary>
    public bool Sobrepoe(Regiao a, Regiao b)
    {
        if (a.Vazia || b.Vazia) return false;
        return Math.Abs(Clipper.Area(Clipper.Intersect(a.Caminhos, b.Caminhos, FillRule.NonZero))) > 0.01 * Regiao.Escala * Regiao.Escala;
    }

    private readonly Dictionary<int, Paths64> _existenteDaArea = new();

    // asfalto existente na vizinhanca da area: a area mais as faixas ao lado, cortadas pelo bordo existente; ficam os
    // pedacos que tem o lado de dentro de alguma faixa
    private Paths64 ExistenteJuntoDa(AreaAParte a)
    {
        if (_existenteDaArea.TryGetValue(a.Id, out var pronto)) return pronto;
        var r = new Paths64();
        Paths64 abertas = AbertasExistente();
        if (abertas.Count > 0)
        {
            const double margem = 5;
            double de = Math.Max(Eixo.Inicio, a.De - margem), ate = Math.Min(Eixo.Fim, a.Ate + margem);
            var soma = new Paths64(a.Area.Caminhos);
            var sem = new List<Pt>();
            var jan = Janela(de, ate, -Opcoes.LarguraBusca, Opcoes.LarguraBusca);
            foreach (var t in Faixas.Where(t => t.De < ate && t.Ate > de))
            {
                soma.AddRange(Clipper.Intersect(t.Area.Caminhos, jan, FillRule.NonZero));
                sem.AddRange(Sementes(t, Math.Max(de, t.De), Math.Min(ate, t.Ate), soDivisa: true));
            }
            var uni = Clipper.Union(soma, FillRule.NonZero);
            uni = Clipper.InflatePaths(Clipper.InflatePaths(uni, 2, JoinType.Miter, EndType.Polygon), -2, JoinType.Miter, EndType.Polygon);
            foreach (var parte in R(Clipper.Difference(uni, CortePerto(abertas, uni), FillRule.NonZero)).Partes())
                if (sem.Any(parte.Contem)) r.AddRange(parte.Caminhos);
        }
        _existenteDaArea[a.Id] = r;
        return r;
    }

    /// <summary>
    /// Parte nova de uma regiao. O bordo existente (linha do cadastro junto do meio-fio) corta a regiao; os pedacos "de dentro"
    /// sao o pavimento existente e saem. A sarjeta existente, que fica entre essa linha e o asfalto, e demolida onde o bordo
    /// muda de lugar e entra na parte nova: vale o contorno dela no cadastro (a primeira linha a partir do bordo existente, no
    /// sentido da pista) ou, onde o cadastro nao tem o contorno, a largura das opcoes. Sem pedaco novo ao lado, a sarjeta
    /// existente fica como esta e nao conta.
    /// </summary>
    private Regiao Fatia(Regiao regiao, Func<Regiao, bool> dentro, double sarjetaSozinhaMin = 0)
    {
        if (regiao.Vazia) return regiao;
        Paths64 abertas = AbertasExistente();
        if (abertas.Count == 0) return Vazia();
        var resto = R(Clipper.Difference(regiao.Caminhos, CortePerto(abertas, regiao.Caminhos), FillRule.NonZero));
        var fora = new Paths64();
        var internas = new Paths64();
        double min = Math.Max(Opcoes.LarguraMinFatia, Opcoes.AlargamentoMin);
        foreach (var parte in resto.Partes())
        {
            if (dentro(parte)) internas.AddRange(parte.Caminhos);
            else if (2 * parte.Area / Math.Max(1e-6, parte.Perimetro()) >= min) fora.AddRange(parte.Caminhos);
        }
        if (fora.Count == 0 && sarjetaSozinhaMin <= 0) return Vazia();

        // a sarjeta existente conta junto de uma parte nova; sozinha, so a do contorno do cadastro, com area minima
        var sarjeta = new Paths64();
        var sozinha = new Paths64();
        foreach (var (parte, contorno) in SarjetaExistente(internas))
        {
            sarjeta.AddRange(parte.Caminhos);
            if (contorno && sarjetaSozinhaMin > 0 && parte.Area >= sarjetaSozinhaMin && EmCurvaDeEsquina(parte)) sozinha.AddRange(parte.Caminhos);
        }
        if (sarjeta.Count > 0 && fora.Count > 0)
        {
            var perto = Clipper.InflatePaths(fora, (Opcoes.LarguraMaxSarjeta + 0.05) * Regiao.Escala, JoinType.Round, EndType.Polygon);
            sarjeta = Clipper.Intersect(sarjeta, perto, FillRule.NonZero);
        }
        else sarjeta = new Paths64();
        if (sozinha.Count > 0) { sarjeta.AddRange(sozinha); sarjeta = Clipper.Union(sarjeta, FillRule.NonZero); }
        if (sarjeta.Count == 0) return fora.Count == 0 ? Vazia() : R(fora);

        // junta a sarjeta com o que fica alem dela (fecha o corte de 6 mm entre os pedacos) e tira os fiapos com menos de 10 cm
        var junta = new Paths64(fora); junta.AddRange(sarjeta);
        var cheia = Clipper.Intersect(Clipper.InflatePaths(junta, 0.004 * Regiao.Escala, JoinType.Miter, EndType.Polygon), regiao.Caminhos, FillRule.NonZero);
        const double fiapo = 0.05;
        var aberta = Clipper.InflatePaths(Clipper.InflatePaths(cheia, -fiapo * Regiao.Escala, JoinType.Miter, EndType.Polygon),
            fiapo * Regiao.Escala, JoinType.Miter, EndType.Polygon);
        var fica = new Paths64();
        foreach (var parte in R(Clipper.Intersect(aberta, cheia, FillRule.NonZero)).Partes())
            if (2 * parte.Area / Math.Max(1e-6, parte.Perimetro()) >= Opcoes.LarguraMinFatia) fica.AddRange(parte.Caminhos);
        return R(fica);
    }

    private bool EmCurvaDeEsquina(Regiao tira)
    {
        var aneis = tira.Aneis();
        if (aneis.Count == 0) return false;
        return RaioDaTira(aneis[0], 2 * tira.Area / Math.Max(1e-6, tira.Perimetro())) <= Opcoes.RaioMaxEsquina;
    }

    /// <summary>
    /// Raio aproximado de uma tira estreita (pedaco de sarjeta), pelo contorno dela. A menor espessura da tira, medida na
    /// direcao de cada aresta, e a largura quando ela e reta e a largura mais a flecha quando e curva; o comprimento nessa
    /// direcao e a corda. Tira reta, ou com flecha de menos de 10 cm (variacao da largura da sarjeta no cadastro), da infinito.
    /// </summary>
    public static double RaioDaTira(IReadOnlyList<Pt> anel, double largura)
    {
        int n = anel.Count;
        if (n < 3) return double.PositiveInfinity;
        double espessura = double.MaxValue, corda = 0;
        for (int i = 0; i < n; i++)
        {
            Pt a = anel[i], b = anel[(i + 1) % n];
            double dx = b.X - a.X, dy = b.Y - a.Y, c = Math.Sqrt(dx * dx + dy * dy);
            if (c < 0.01) continue;
            dx /= c; dy /= c;
            double tMin = double.MaxValue, tMax = double.MinValue, lMin = double.MaxValue, lMax = double.MinValue;
            foreach (Pt p in anel)
            {
                double l = (p.X - a.X) * dx + (p.Y - a.Y) * dy, t = (p.Y - a.Y) * dx - (p.X - a.X) * dy;
                tMin = Math.Min(tMin, t); tMax = Math.Max(tMax, t); lMin = Math.Min(lMin, l); lMax = Math.Max(lMax, l);
            }
            if (tMax - tMin < espessura) { espessura = tMax - tMin; corda = lMax - lMin; }
        }
        if (espessura == double.MaxValue) return double.PositiveInfinity;
        double flecha = espessura - largura;
        return flecha < 0.10 ? double.PositiveInfinity : corda * corda / (8 * flecha) + flecha / 2;
    }

    /// <summary>Pedacos do pavimento existente que sao sarjeta: colados no bordo existente, do lado da pista.</summary>
    private List<(Regiao Parte, bool Contorno)> SarjetaExistente(Paths64 internas)
    {
        var r = new List<(Regiao Parte, bool Contorno)>();
        if (internas.Count == 0) return r;
        double e2 = Regiao.Escala * Regiao.Escala;
        // so o cadastro em volta dos pedacos: crescer as linhas da via toda levava 2 s
        Paths64 pertoExistente = CrescerPerto(CortePerto(AbertasExistente(), internas), internas, 0.02 * Regiao.Escala, JoinType.Square, EndType.Polygon);
        // encosta no bordo existente ao longo de pelo menos meio metro
        bool Colado(Regiao parte) => Math.Abs(Clipper.Area(Clipper.Intersect(parte.Caminhos, Perto(pertoExistente, parte.Caminhos), FillRule.NonZero))) >= 0.01 * e2;

        Paths64 sarjeta = AbertasSarjeta();
        if (sarjeta.Count > 0)
            foreach (var parte in R(Clipper.Difference(internas, CortePerto(sarjeta, internas), FillRule.NonZero)).Partes())
            {
                if (2 * parte.Area / Math.Max(1e-6, parte.Perimetro()) > Opcoes.LarguraMaxSarjeta) continue;
                if (!Colado(parte)) continue;
                r.Add((parte, true));
            }
        if (Opcoes.LarguraSarjetaExistente < 0.01) return r;

        // onde o cadastro nao tem o contorno da sarjeta (nenhuma linha dele por perto): faixa de largura fixa a partir do
        // bordo existente
        var banda = Clipper.Intersect(internas,
            CrescerPerto(AbertasExistente(), internas, Opcoes.LarguraSarjetaExistente * Regiao.Escala, JoinType.Round, EndType.Butt), FillRule.NonZero);
        if (sarjeta.Count > 0 && banda.Count > 0)
        {
            banda = Clipper.Difference(banda,
                CrescerPerto(sarjeta, banda, (Opcoes.LarguraMaxSarjeta + 0.5) * Regiao.Escala, JoinType.Square, EndType.Square), FillRule.NonZero);
        }
        foreach (var parte in R(banda).Partes())
            if (Colado(parte)) r.Add((parte, false));
        return r;
    }

    // pontos 30 cm para dentro da tira, junto das linhas do "lado de dentro"
    private List<Pt> Sementes(Tira t, double de, double ate, bool soDivisa)
    {
        var r = new List<Pt>();
        if (ate - de < 1e-3) return r;
        bool esqOk = t.Esq != null && (!soDivisa || t.Esq.Tipo == Cadeia.Divisa);
        bool dirOk = t.Dir != null && (!soDivisa || t.Dir.Tipo == Cadeia.Divisa);
        int n = Math.Max(1, (int)Math.Ceiling((ate - de) / 2.0));
        for (int i = 0; i <= n; i++)
        {
            double s = de + (ate - de) * i / n;
            double e = t.AfastEsq(s), d = t.AfastDir(s);
            double folga = Math.Min(0.3, 0.25 * (d - e));
            if (esqOk) r.Add(Eixo.Ponto(s, e + folga));
            if (dirOk) r.Add(Eixo.Ponto(s, d - folga));
            if (!esqOk && !dirOk) r.Add(Eixo.Ponto(s, 0.5 * (e + d)));
        }
        return r;
    }

    /// <summary>Linhas do cadastro como caminhos abertos, com as pontas a menos de 1 m ligadas (quebras do cadastro).</summary>
    private Paths64 Abertas(List<IReadOnlyList<Pt>> linhas)
    {
        var abertas = new Paths64();
        var pontas = new List<Point64>();
        foreach (var l in linhas)
        {
            if (l == null || l.Count < 2) continue;
            var c = new Path64(l.Count);
            foreach (var p in l) c.Add(P64(p));
            abertas.Add(c);
            pontas.Add(c[0]); pontas.Add(c[^1]);
        }
        long tol = (long)(Opcoes.ToleranciaVao * Regiao.Escala);
        for (int i = 0; i < pontas.Count; i++)
            for (int j = i + 1; j < pontas.Count; j++)
            {
                if (i / 2 == j / 2) continue;
                long dx = pontas[i].X - pontas[j].X, dy = pontas[i].Y - pontas[j].Y;
                if (Math.Abs(dx) > tol || Math.Abs(dy) > tol) continue;
                if ((double)dx * dx + (double)dy * dy > (double)tol * tol || (dx == 0 && dy == 0)) continue;
                abertas.Add(new Path64 { pontas[i], pontas[j] });
            }
        return abertas;
    }

    /// <summary>Posicao do numero de cada faixa dentro de um intervalo de estacas (um rotulo por faixa a cada passo).</summary>
    public List<(Tira Faixa, Pt Posicao, double Estaca)> Rotulos(double sMin, double sMax, double passo)
    {
        var r = new List<(Tira, Pt, double)>();
        foreach (var t in Faixas)
        {
            double a = Math.Max(sMin, t.De), b = Math.Min(sMax, t.Ate);
            if (b - a < 0.5) continue;
            int n = Math.Max(1, (int)Math.Round((b - a) / Math.Max(1, passo)));
            for (int i = 0; i < n; i++)
            {
                double s = a + (b - a) * (i + 0.5) / n;
                r.Add((t, Eixo.Ponto(s, 0.5 * (t.AfastEsq(s) + t.AfastDir(s))), s));
            }
        }
        return r;
    }

    /// <summary>
    /// Linhas transversais nas pontas de um trecho: as arestas da regiao que ficam sobre a estaca inicial e sobre a final
    /// (os cantos sao os da propria hachura). Area inteira, sem corte por estaca, nao tem pontas.
    /// </summary>
    public List<(Pt A, Pt B)> Pontas(Regiao regiao, double s1, double s2, Func<Pt, double>? medir = null)
    {
        var r = new List<(Pt A, Pt B)>();
        if (regiao.Vazia) return r;
        const double tol = 0.004;
        foreach (var anel in regiao.Aneis())
        {
            int n = anel.Count;
            if (n < 3) continue;
            var est = new double[n];
            for (int i = 0; i < n; i++) est[i] = medir != null ? medir(anel[i]) : Eixo.Projetar(anel[i]).Estaca;
            foreach (double s in Math.Abs(s2 - s1) < tol ? new[] { s1 } : new[] { s1, s2 })
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    if (Math.Abs(est[i] - s) > tol || Math.Abs(est[j] - s) > tol) continue;
                    r.Add((anel[i], anel[j]));
                }
        }
        // a ponta pode vir partida em arestas seguidas: emenda
        static bool Igual(Pt a, Pt b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;
        bool juntou = true;
        while (juntou)
        {
            juntou = false;
            for (int i = 0; i < r.Count && !juntou; i++)
                for (int j = 0; j < r.Count && !juntou; j++)
                {
                    if (i == j || !Igual(r[i].B, r[j].A)) continue;
                    r[i] = (r[i].A, r[j].B);
                    r.RemoveAt(j);
                    juntou = true;
                }
        }
        r.RemoveAll(l => Math.Sqrt((l.A.X - l.B.X) * (l.A.X - l.B.X) + (l.A.Y - l.B.Y) * (l.A.Y - l.B.Y)) < 0.01);
        return r;
    }

    /// <summary>Contorno de uma faixa (tira) entre duas estacas, sem recorte pelo pavimento: para destaque rapido na tela.</summary>
    public List<Pt> ContornoTira(Tira t, double s1, double s2)
    {
        double a = Math.Max(Math.Min(s1, s2), t.De), b = Math.Min(Math.Max(s1, s2), t.Ate);
        var r = new List<Pt>();
        if (b - a < 1e-3) return r;
        var est = Estacas(a, b, t.Esq, t.Dir);
        foreach (double s in est) r.Add(Eixo.Ponto(s, t.AfastEsq(s)));
        for (int i = est.Count - 1; i >= 0; i--) r.Add(Eixo.Ponto(est[i], t.AfastDir(est[i])));
        return r;
    }
}
