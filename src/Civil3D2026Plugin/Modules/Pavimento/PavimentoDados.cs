using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>De onde o painel le a geometria: Corridor, Alignment de referencia, codes e layers dos xrefs.</summary>
internal sealed class PavConfig
{
    /// <summary>Primeiro Corridor (o unico ate a 2.192.1). Com varios, a lista completa esta em <see cref="Corridors"/>.</summary>
    public string Corridor { get; set; } = "";
    /// <summary>
    /// Corridors do mesmo viario lidos juntos, todos referidos ao mesmo Alignment (ex.: um por quilometro, por data
    /// shortcut). Vazio em desenho anterior a 2.193.0: vale so <see cref="Corridor"/>.
    /// </summary>
    public List<string> Corridors { get; set; } = new();
    /// <summary>Surfaces do topo do pavimento (TinSurface, podem ser por data shortcut) usadas nos solidos das camadas.</summary>
    public List<string>? SurfacesTopo { get; set; }

    /// <summary>Os Corridors a ler, sem repetir.</summary>
    public List<string> ListaCorridors()
    {
        var r = new List<string>();
        foreach (string c in Corridors.Count > 0 ? Corridors : new List<string> { Corridor })
            if (!string.IsNullOrWhiteSpace(c) && !r.Contains(c, StringComparer.CurrentCultureIgnoreCase)) r.Add(c);
        return r;
    }
    public string Alignment { get; set; } = "";
    /// <summary>
    /// Nenhum Corridor marcado e ha layers de bordo: o pavimento e a area entre as polylines de bordo. So vale depois de o
    /// usuario aplicar a Configuracao sem Corridor (<see cref="CorridorDispensado"/>), para o desenho novo ainda sugerir um.
    /// </summary>
    public bool SemCorridor => CorridorDispensado && Corridor.Length == 0 && Corridors.Count == 0 && LayersBordo.Any(l => !string.IsNullOrWhiteSpace(l));
    public bool CorridorDispensado { get; set; }
    /// <summary>Link code do topo do pavimento. O nome muda com o perfil do Civil (Metric x Brasil): lista de equivalentes.</summary>
    public List<string> CodesPavimento { get; set; } = new() { "Pave1", "PAVIMENTO1" };
    /// <summary>Point code da feature line que limita o pavimento.</summary>
    public List<string> CodesGuia { get; set; } = new() { "Flange", "GUIA" };
    /// <summary>Layers (dentro dos xrefs) das divisas de faixa; aceita * e ?.</summary>
    public List<string> LayersDivisa { get; set; } = new() { "*SH_LMS*", "*SH_LCO*", "*SH_MFP*" };
    public List<string> LayersIgnorar { get; set; } = new() { "*SH_LBO*", "*SH_LRE*", "*SH_LCA*" };
    /// <summary>Layers das polylines de bordo do pavimento (do desenho ou de xref); valem junto com as Feature lines do Corridor.</summary>
    public List<string> LayersBordo { get; set; } = new();
    /// <summary>Layers do proprio desenho lidos sempre, sem depender da Configuracao: divisa manual e bordo manual.</summary>
    public const string LayerDivisaManual = "PAV-DIVISA", LayerBordoManual = "PAV-BORDO";
    /// <summary>Layers do bordo existente (xref do cadastro).</summary>
    public List<string> LayersExistente { get; set; } = new() { "TOP_SARJETA" };
    /// <summary>Layers do contorno do conjunto meio-fio + sarjeta existentes (cadastro).</summary>
    public List<string> LayersSarjeta { get; set; } = new() { "TOP_BORDO" };
    /// <summary>Largura da sarjeta existente onde o cadastro nao tem o contorno dela (m); 0 = nao conta.</summary>
    public double LarguraSarjeta { get; set; } = 0.35;
    public double ToleranciaVao { get; set; } = 1.0;
    public double LarguraMinFaixa { get; set; } = 1.8;
    public double DivisaMin { get; set; } = 15;
    public string LayerHachura { get; set; } = "PAV-SOL";
    public int Transparencia { get; set; } = 40;
    /// <summary>Altura do texto das cotas e das etiquetas de junta das placas de concreto (m do desenho; 0,30 = 2 mm em 1:150).</summary>
    public double TextoPlacas { get; set; } = 0.30;
    /// <summary>
    /// Prefixo da numeracao das faixas nos textos do desenho e no diagrama linear ("FAIXA " + 1). Nulo = ainda nao
    /// escolhido (desenho anterior a 2.204.0): vale "FAIXA ". Vazio = so o numero.
    /// </summary>
    public string? PrefixoFaixa { get; set; }

    public const string PrefixoPadrao = "FAIXA ";

    /// <summary>Identificacao da faixa como vai para o desenho: prefixo + numero.</summary>
    public string NomeDaFaixa(int numero) => (PrefixoFaixa ?? PrefixoPadrao) + numero.ToString(CultureInfo.GetCultureInfo("pt-BR"));

    public static bool Casa(string layer, IEnumerable<string> padroes)
    {
        foreach (string p in padroes)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            string rx = "^" + Regex.Escape(p.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$";
            if (Regex.IsMatch(layer, rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
        }
        return false;
    }
}

/// <summary>Tipo de tratamento (A, B, Tipo 1, PED, Implantacao...) com a aparencia da hachura.</summary>
internal sealed class PavSolucao
{
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    /// <summary>Cor ACI (1 a 255). Vale quando <see cref="Rgb"/> e nulo.</summary>
    public int Cor { get; set; } = 1;
    /// <summary>True Color (0xRRGGBB) quando a cor nao e do indice; nulo = usa <see cref="Cor"/>.</summary>
    public int? Rgb { get; set; }
    public string Padrao { get; set; } = "SOLID";
    public double Escala { get; set; } = 1.0;
    public double Angulo { get; set; }
    /// <summary>Lineweight do layer da solucao em centesimos de mm (valores do AutoCAD); -3 = Default.</summary>
    public int Espessura { get; set; } = -3;
    /// <summary>Camadas (material e espessura em cm) para o calculo dos volumes; nulo = ainda nao definidas (desenho anterior a 2.189.0).</summary>
    public List<PavCamada>? Camadas { get; set; }

    public List<PavCamada> ListaCamadas() => Camadas ??= new();

    /// <summary>
    /// Pavimento rigido: comprimento da placa de concreto (m). O trecho e dividido em placas iguais, com juntas e cotas.
    /// 0 = sem juntas; nulo = ainda nao definido (desenho anterior a 2.190.0: 5 m na solucao PED, 0 nas outras).
    /// </summary>
    public double? Placa { get; set; }

    public double PlacaM => Placa ?? PlacaPadrao(Nome);

    public static double PlacaPadrao(string nome) => nome.Trim().Equals("PED", StringComparison.OrdinalIgnoreCase) ? 5.0 : 0;

    /// <summary>Lineweights que o AutoCAD aceita (centesimos de mm); -3 = Default.</summary>
    public static readonly int[] Espessuras = { -3, 0, 5, 9, 13, 15, 18, 20, 25, 30, 35, 40, 50, 53, 60, 70, 80, 90, 100, 106, 120, 140, 158, 200, 211 };

    public static string TextoEspessura(int v) => v < 0 ? "Default" : (v / 100.0).ToString("0.00", CultureInfo.InvariantCulture) + " mm";

    /// <summary>Lineweight como o AutoCAD escreve: "Default" ou "0.30 mm".</summary>
    public string EspessuraTexto => TextoEspessura(Espessura);

    /// <summary>Cor como o AutoCAD escreve: o indice ("3") ou "R,G,B".</summary>
    public string CorTexto => Rgb is int v
        ? $"{(v >> 16) & 255},{(v >> 8) & 255},{v & 255}"
        : Cor.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Um trecho com solucao: faixa (ou area a parte) + estaca inicial e final.</summary>
internal sealed class PavTrecho
{
    public const string Inteira = "inteira";
    public const string Fatia = "fatia";

    public int Id { get; set; }
    public string Solucao { get; set; } = "";
    /// <summary>Numero da faixa; 0 quando o trecho e de uma area a parte.</summary>
    public int Faixa { get; set; }
    /// <summary>Ponto dentro da area a parte (estaca e afastamento), para acha-la de novo depois de reler o desenho.</summary>
    public double AreaEstaca { get; set; }
    public double AreaAfast { get; set; }
    public string AreaCodigo { get; set; } = "";
    /// <summary>
    /// Trecho de faixa: ponto no meio da faixa (estaca e afastamento). Se a numeracao das faixas mudar (faixa renumerada,
    /// regra nova do modulo), o trecho continua na faixa em que foi lancado. Nulo em desenho anterior a 2.190.2.
    /// </summary>
    public double? RefEstaca { get; set; }
    public double? RefAfast { get; set; }
    public double Inicio { get; set; }
    public double Fim { get; set; }
    /// <summary>
    /// Trecho de area com sentido proprio (29/12/2026): angulo (rad) da direcao em que o trecho percorre a area; nulo = pelas
    /// estacas do eixo, como antes. Com sentido, o trecho vai de DistIni a DistFim ao longo dele (a partir de SentidoX/Y,
    /// coordenadas do desenho) e Inicio/Fim passam a ser so as estacas que o pedaco toca (diagrama, planilha).
    /// </summary>
    public double? SentidoAng { get; set; }
    public double SentidoX { get; set; }
    public double SentidoY { get; set; }
    public double DistIni { get; set; }
    public double DistFim { get; set; }

    /// <summary>Sentido proprio do trecho de area, ou nulo (metodo, e nao propriedade, para nao ir para o JSON).</summary>
    public SentidoArea? SentidoDe() => DeArea && SentidoAng is double a ? new SentidoArea(SentidoX, SentidoY, a) : null;

    public void CopiarSentido(PavTrecho de)
    {
        SentidoAng = de.SentidoAng; SentidoX = de.SentidoX; SentidoY = de.SentidoY; DistIni = de.DistIni; DistFim = de.DistFim;
    }

    /// <summary>
    /// Largura cheia (29/12/2026): o trecho fica com a regiao inteira dele e tira a area dos outros trechos no mesmo lugar
    /// (ex.: PED por cima da Implantacao, que fica interrompida ali). Os outros continuam inteiros nos dados: o recorte e
    /// feito ao gerar a regiao, entao desligar devolve a area e mover o trecho leva o recorte junto.
    /// </summary>
    public bool LarguraCheia { get; set; }

    /// <summary>"inteira" ou "fatia" (so do bordo existente ate o bordo do pavimento).</summary>
    public string Modo { get; set; } = Inteira;
    public double Area { get; set; }
    public double Perimetro { get; set; }
    /// <summary>Handles das hachuras deste trecho no desenho.</summary>
    public List<string> Hachuras { get; set; } = new();
    /// <summary>Handles dos solidos 3D das camadas deste trecho (C3DPAVSOLIDOS). Nulo em desenho antigo.</summary>
    public List<string>? Solidos { get; set; }
    public List<string> ListaSolidos() => Solidos ??= new();

    public bool DeArea => Faixa <= 0;
    public string AlvoTexto => DeArea ? "Área " + AreaCodigo : "Faixa " + Faixa.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// Diagrama linear desenhado no DWG: onde esta, as medidas e as entidades dele. E refeito sozinho quando os trechos mudam
/// (<see cref="PavimentoDiagramaDwg.Atualizar"/>); as medidas do quadro ficam gravadas para o station tracking.
/// </summary>
internal sealed class PavDiagrama
{
    /// <summary>Canto de cima da primeira linha, na estaca inicial da via (WCS).</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public double Texto { get; set; } = 1.5;
    public double AlturaLinha { get; set; } = 8.0;
    public double EscalaH { get; set; } = 1.0;
    /// <summary>Marca a estaca do cursor no diagrama e na planta.</summary>
    public bool Tracking { get; set; } = true;
    /// <summary>Handle do retangulo de fora: se o usuario mover o diagrama, ele e redesenhado no lugar novo.</summary>
    public string Ancora { get; set; } = "";
    public List<string> Entidades { get; set; } = new();
    public string Assinatura { get; set; } = "";
    // quadro do ultimo desenho
    public double Inicio { get; set; }
    public double Fim { get; set; }
    public double Largura { get; set; }
    public double LarguraTitulos { get; set; }
    public double ReguaCima { get; set; }
    public double Pe { get; set; }

    // ---- propriedades editaveis (janela "Propriedades do diagrama"); os padroes dao o diagrama de antes
    /// <summary>Titulo em cima do diagrama; nulo = "DIAGRAMA LINEAR DO PAVIMENTO - alignment".</summary>
    public string? Titulo { get; set; }
    public bool ReguaCimaLigada { get; set; } = true;
    public bool ReguaBaixoLigada { get; set; } = true;
    /// <summary>Numero na regua a cada N estacas; 0 = automatico.</summary>
    public int CadaEstaca { get; set; }
    public bool TextoSolucao { get; set; } = true;
    public bool TextoExtensao { get; set; } = true;
    public bool TextoArea { get; set; } = true;
    /// <summary>Estaca escrita nas pontas de cada barra.</summary>
    public bool EstacasNasBarras { get; set; } = true;
    /// <summary>Linhas (bands): ordem, visibilidade, titulo e altura de cada uma; nulo = padrao.</summary>
    public List<Calc.LinhaOpcao>? Linhas { get; set; }

    /// <summary>Copia o que o usuario edita (nao a posicao nem o que foi desenhado).</summary>
    public void CopiarOpcoes(PavDiagrama de)
    {
        Texto = de.Texto; AlturaLinha = de.AlturaLinha; EscalaH = de.EscalaH; Tracking = de.Tracking;
        Titulo = de.Titulo; ReguaCimaLigada = de.ReguaCimaLigada; ReguaBaixoLigada = de.ReguaBaixoLigada; CadaEstaca = de.CadaEstaca;
        TextoSolucao = de.TextoSolucao; TextoExtensao = de.TextoExtensao; TextoArea = de.TextoArea; EstacasNasBarras = de.EstacasNasBarras;
        Linhas = de.Linhas?.ToList();
    }
}

/// <summary>
/// Textos de identificacao das faixas desenhados no DWG (C3DPAVTEXTOFAIXAS). Sao refeitos sozinhos quando a numeracao,
/// o prefixo ou a geometria das faixas mudam (<see cref="PavimentoAnotacoes.Atualizar"/>).
/// </summary>
internal sealed class PavRotulos
{
    public double Altura { get; set; } = 1.0;
    /// <summary>Distancia entre os textos de uma mesma faixa (m de via); cada faixa tem pelo menos um.</summary>
    public double Passo { get; set; } = 100.0;
    public List<string> Entidades { get; set; } = new();
    public string Assinatura { get; set; } = "";
    /// <summary>Textos ao longo de todas as faixas, um a cada <see cref="Passo"/> (opcao Todas). Nulo = desenho da 2.204.0: ligado.</summary>
    public bool? Automatico { get; set; }
    /// <summary>Textos inseridos por clique: ficam onde o usuario os pos (ou para onde os moveu) e seguem o nome da faixa.</summary>
    public List<PavPontoRotulo>? Pontos { get; set; }

    public List<PavPontoRotulo> ListaPontos() => Pontos ??= new();
}

/// <summary>Texto de faixa inserido por clique: estaca e afastamento do ponto de insercao e o handle do MText.</summary>
internal sealed class PavPontoRotulo
{
    public double Estaca { get; set; }
    public double Afast { get; set; }
    public string Handle { get; set; } = "";
}

/// <summary>
/// Legenda das solucoes desenhada no DWG (C3DPAVLEGENDA): uma linha por solucao com trecho lancado. E refeita sozinha
/// quando as solucoes em uso mudam; se o usuario mover o retangulo de fora, ela e refeita no lugar novo.
/// </summary>
internal sealed class PavLegenda
{
    /// <summary>Canto de cima, a esquerda, do retangulo de fora (WCS).</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public double Texto { get; set; } = 1.5;
    /// <summary>Mostra a area total de cada solucao.</summary>
    public bool Areas { get; set; }
    public string Ancora { get; set; } = "";
    public List<string> Entidades { get; set; } = new();
    public string Assinatura { get; set; } = "";
    /// <summary>Onde a legenda esta: "" = Model; senao o handle do bloco do layout (paper space).</summary>
    public string Espaco { get; set; } = "";
}

/// <summary>Tudo o que o modulo grava no DWG.</summary>
internal sealed class PavDados
{
    /// <summary>1 = cor gravada em cada hachura (ate a 2.186.1); 2 = hachuras ByLayer, cor pelo layer da solucao.</summary>
    public int Versao { get; set; } = 2;
    public PavConfig Config { get; set; } = new();
    public List<PavSolucao> Solucoes { get; set; } = new();
    public List<PavTrecho> Trechos { get; set; } = new();
    public List<AjusteFaixa> Numeros { get; set; } = new();
    public List<AjusteArea> Unioes { get; set; } = new();
    /// <summary>Faixas juntadas (Juntar faixas): a divisa entre elas sai no trecho de cada juncao.</summary>
    public List<JuncaoFaixas> Juncoes { get; set; } = new();
    public int ProximoId { get; set; } = 1;
    /// <summary>Diagrama linear desenhado no DWG (C3DPAVDIAGRAMA); nulo = nao ha.</summary>
    public PavDiagrama? Diagrama { get; set; }
    /// <summary>Textos das faixas no DWG (C3DPAVTEXTOFAIXAS); nulo = nao ha.</summary>
    public PavRotulos? Rotulos { get; set; }
    /// <summary>Legenda das solucoes no DWG (C3DPAVLEGENDA); nulo = nao ha.</summary>
    public PavLegenda? Legenda { get; set; }
    /// <summary>Legendas nos layouts (uma por layout), atualizadas junto com a do Model; nulo = nao ha.</summary>
    public List<PavLegenda>? LegendasLayout { get; set; }

    /// <summary>
    /// Solucoes da nota de servico de referencia (Av. Waldyr Soeiro), ja com a descricao do tratamento. As cores padrao sao
    /// True Color (RGB), iguais as do indice antigo (pedido do Heyvid em 22/12/2026); Cor fica so de reserva.
    /// </summary>
    public static List<PavSolucao> SolucoesPadrao() => new List<PavSolucao>
    {
        new PavSolucao { Nome = "A", Cor = 3, Rgb = 0x00FF00, Descricao = "Fresagem descontínua 5 cm + CBUQ 5 cm (correção funcional)" },
        new PavSolucao { Nome = "B", Cor = 4, Rgb = 0x00FFFF, Descricao = "Fresagem contínua 5 cm + CBUQ 5 cm (renovação)" },
        new PavSolucao { Nome = "Tipo 1", Cor = 30, Rgb = 0xFF7F00, Descricao = "Reforço: fresagem 13 cm + regularização da base + CBUQ 13 cm (binder 8 + capa 5)" },
        new PavSolucao { Nome = "Tipo 2", Cor = 40, Rgb = 0xFFBF00, Descricao = "Reforço: fresagem 14 cm + regularização da base + CBUQ 14 cm (binder 9 + capa 5)" },
        new PavSolucao { Nome = "D", Cor = 6, Rgb = 0xFF00FF, Descricao = "Reconstrução parcial: remoção do revestimento e da base + nova estrutura" },
        new PavSolucao { Nome = "PED", Cor = 5, Rgb = 0x0000FF, Descricao = "Pavimento de concreto armado em placas (parada de ônibus)" },
        new PavSolucao { Nome = "Implantação", Cor = 1, Rgb = 0xFF0000, Descricao = "Pavimento novo: alargamento, baia, aumento de raio" },
    }.Select(x => { x.Camadas = PavCamada.Padrao(x.Nome); x.Placa = PavSolucao.PlacaPadrao(x.Nome); return x; }).ToList();

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public string ParaJson() => JsonSerializer.Serialize(this, Json);

    public static PavDados DeJson(string? texto)
    {
        PavDados? d = null;
        if (!string.IsNullOrWhiteSpace(texto))
        {
            try { d = JsonSerializer.Deserialize<PavDados>(texto, Json); }
            catch (JsonException) { d = null; }
        }
        d ??= new PavDados();
        if (d.Trechos.Count == 0) d.Versao = 2;
        if (d.Solucoes.Count == 0) d.Solucoes = SolucoesPadrao();
        else
        {
            // desenhos gravados antes de as solucoes terem descricao: completa as que ainda tem o nome padrao
            List<PavSolucao> padrao = SolucoesPadrao();
            foreach (PavSolucao x in d.Solucoes.Where(x => string.IsNullOrWhiteSpace(x.Descricao)))
                x.Descricao = padrao.FirstOrDefault(p => p.Nome.Equals(x.Nome, StringComparison.CurrentCultureIgnoreCase))?.Descricao ?? "";
        }
        // desenhos gravados antes de as solucoes terem camadas: as da nota de referencia, pelo nome
        foreach (PavSolucao x in d.Solucoes) { x.Camadas ??= PavCamada.Padrao(x.Nome); x.Placa ??= PavSolucao.PlacaPadrao(x.Nome); }
        if (d.Config.TextoPlacas < 0.01) d.Config.TextoPlacas = 0.30;
        return d;
    }

    public PavSolucao? Solucao(string nome)
        => Solucoes.FirstOrDefault(s => s.Nome.Equals(nome, StringComparison.CurrentCultureIgnoreCase));
}

/// <summary>Texto de estaca (20 m) no jeito do projeto: "27+15,40".</summary>
internal static class Estaca
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Numero no formato brasileiro (virgula decimal), qualquer que seja o idioma do Civil.</summary>
    public static string N(double v, string formato) => v.ToString(formato, Br);

    public static string Texto(double s)
    {
        s = Math.Round(s, 2);
        int e = (int)Math.Floor(s / 20.0 + 1e-9);
        double r = s - 20.0 * e;
        return e.ToString(Br) + "+" + r.ToString("00.00", Br);
    }

    /// <summary>Aceita "27+15,40", "27+15.4", "27" (estaca inteira) e "555,40m" / "555.4 m" (metros).</summary>
    public static bool Ler(string? texto, out double s) => NotaImport.LerEstaca(texto, out s);
}
