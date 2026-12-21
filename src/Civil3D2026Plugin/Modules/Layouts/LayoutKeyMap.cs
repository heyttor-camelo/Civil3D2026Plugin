using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcColor = Autodesk.AutoCAD.Colors.Color;
using AcColorMethod = Autodesk.AutoCAD.Colors.ColorMethod;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>Aparencia do mapa-chave (pode ser propria de um layout).</summary>
internal sealed class KeyMapEstilo
{
    /// <summary>0 = numero da prancha, 1 = nome do layout, 2 = os dois, 3 = sem texto nas folhas.</summary>
    public int Rotulo { get; set; }
    public short CorDestaque { get; set; } = 1;

    /// <summary>Cor RGB (true color) da hachura que marca a folha: 0xRRGGBB; -1 = usa CorDestaque (indice ACI).</summary>
    public int CorDestaqueRgb { get; set; } = -1;
    public int Transparencia { get; set; } = 50;
    public string Padrao { get; set; } = "SOLID";
    public double EscalaHachura { get; set; } = 1.0;
    public double AnguloHachura { get; set; }
    public short CorFundo { get; set; } = -1;
    public double FatorTexto { get; set; } = 1.0;
    public bool Titulo { get; set; } = true;

    /// <summary>Hachura que destaca a folha da propria prancha (false = foi apagada no mapa copiado).</summary>
    public bool Destaque { get; set; } = true;

    /// <summary>
    /// Nome do bloco com o mapa copiado de um layout depois de editado a mao (contornos, textos,
    /// titulo e o que mais houver, em coordenadas do Model). Com molde, o plugin desenha o mapa a
    /// partir dele em vez de gerar contornos/textos/titulo: o que foi apagado nao volta.
    /// </summary>
    public string Molde { get; set; } = "";

    /// <summary>Nome do estilo salvo de onde esta aparencia veio (so para mostrar na lista).</summary>
    public string Nome { get; set; } = "";

    /// <summary>Lugar do mapa no papel que vai junto com o estilo (null = nao mexe no lugar ao aplicar).</summary>
    public (Point2d Min, Point2d Max)? Caixa { get; set; }

    /// <summary>Texto de folha movido a mao: nome do layout da folha -> posicao no Model (vale em qualquer caixa).</summary>
    public Dictionary<string, Point2d> PosTexto { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Texto de folha girado a mao: nome do layout da folha -> angulo no Model (radianos, relativo ao giro da base).</summary>
    public Dictionary<string, double> RotTexto { get; } = new(StringComparer.OrdinalIgnoreCase);

    public KeyMapEstilo Copia()
    {
        var c = new KeyMapEstilo
        {
            Rotulo = Rotulo, CorDestaque = CorDestaque, CorDestaqueRgb = CorDestaqueRgb, Transparencia = Transparencia, Padrao = Padrao, EscalaHachura = EscalaHachura,
            AnguloHachura = AnguloHachura, CorFundo = CorFundo, FatorTexto = FatorTexto, Titulo = Titulo,
            Destaque = Destaque, Molde = Molde, Nome = Nome, Caixa = Caixa
        };
        foreach (KeyValuePair<string, Point2d> kv in PosTexto)
            c.PosTexto[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, double> kv in RotTexto)
            c.RotTexto[kv.Key] = kv.Value;
        return c;
    }
}

/// <summary>Configuracao do mapa-chave, guardada no desenho (NOD, Xrecord C3D_MAPACHAVE).</summary>
internal sealed class KeyMapConfig
{
    public List<ObjectId> Base { get; } = new();
    public Point2d? CaixaMin { get; set; }
    public Point2d? CaixaMax { get; set; }

    /// <summary>0 = numero da prancha, 1 = nome do layout, 2 = os dois.</summary>
    public int Rotulo { get; set; }

    public bool Automatico { get; set; } = true;
    public short CorDestaque { get; set; } = 1;

    /// <summary>Cor RGB (true color) da hachura que marca a folha: 0xRRGGBB; -1 = usa CorDestaque (indice ACI).</summary>
    public int CorDestaqueRgb { get; set; } = -1;
    public int Transparencia { get; set; } = 50;

    /// <summary>Padrao da hachura da folha atual: SOLID, ANSI31, ANSI37, DOTS...</summary>
    public string Padrao { get; set; } = "SOLID";
    public double EscalaHachura { get; set; } = 1.0;
    public double AnguloHachura { get; set; }       // graus, somado ao giro da folha

    /// <summary>Cor de fundo da hachura de padrao (-1 = sem fundo).</summary>
    public short CorFundo { get; set; } = -1;

    /// <summary>Multiplica a altura do texto calculada como na LISP (1 = igual).</summary>
    public double FatorTexto { get; set; } = 1.0;

    /// <summary>Numero/total dos textos marcados do carimbo (senao ordem/quantidade de layouts).</summary>
    public bool UsarCarimbo { get; set; } = true;

    /// <summary>Total informado a mao (0 = quantidade de layouts com folha).</summary>
    public int TotalManual { get; set; }

    /// <summary>Algarismos do numero da folha na numeracao propria (ex. 2 = 01, 3 = 001).</summary>
    public int Digitos { get; set; } = 2;

    /// <summary>Numero da primeira folha na numeracao propria.</summary>
    public int Inicio { get; set; } = 1;

    /// <summary>Texto da folha = nome da aba do layout (em vez de numero/total).</summary>
    public bool NomeAba { get; set; }
    public bool Titulo { get; set; } = true;

    /// <summary>Formato antigo (ate 2.95.4): lista "so nestes layouts". Convertida em Fora/Extras ao ler.</summary>
    public List<string> Layouts { get; } = new();

    /// <summary>Layouts de onde o mapa foi tirado de proposito (ficam fora das atualizacoes).</summary>
    public HashSet<string> Fora { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Layouts que recebem o mapa mesmo sem viewport sobre a base (capa, indice).</summary>
    public HashSet<string> Extras { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Aparencia propria por layout; quem nao esta aqui usa a geral (campos desta classe).</summary>
    public Dictionary<string, KeyMapEstilo> Estilos { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Aparencia geral: destaque, molde e nome do estilo (ver KeyMapEstilo).</summary>
    public bool Destaque { get; set; } = true;
    public string Molde { get; set; } = "";
    public string NomeEstilo { get; set; } = "";

    /// <summary>Todo o mapa de cada layout num grupo do AutoCAD (seleciona e move tudo junto).</summary>
    public bool Agrupar { get; set; } = true;

    /// <summary>Estilos salvos com nome (presets), guardados no desenho.</summary>
    public Dictionary<string, KeyMapEstilo> Presets { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Textos de folha movidos a mao na aparencia geral (ver KeyMapEstilo.PosTexto).</summary>
    public Dictionary<string, Point2d> PosTexto { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lineweight (LineWeight em centesimos de mm, ou -1 ByLayer/-2 ByBlock/-3 Default) dos numeros das
    /// folhas, do titulo e da north arrow; null = como o plugin desenha (lido com Override/Copiar de um mapa-chave).</summary>
    public int? EspTexto { get; set; }
    public int? EspTitulo { get; set; }
    public int? EspNorte { get; set; }

    /// <summary>Draw order das layers da base dentro do bloco: a primeira fica na frente. Layers fora da lista ficam atras, na ordem do Model.</summary>
    public List<string> OrdemLayers { get; } = new();

    /// <summary>Textos de folha girados a mao na aparencia geral (ver KeyMapEstilo.RotTexto).</summary>
    public Dictionary<string, double> RotTexto { get; } = new(StringComparer.OrdinalIgnoreCase);

    public KeyMapEstilo Geral()
    {
        var g = new KeyMapEstilo
        {
            Rotulo = Rotulo, CorDestaque = CorDestaque, CorDestaqueRgb = CorDestaqueRgb, Transparencia = Transparencia, Padrao = Padrao, EscalaHachura = EscalaHachura,
            AnguloHachura = AnguloHachura, CorFundo = CorFundo, FatorTexto = FatorTexto, Titulo = Titulo,
            Destaque = Destaque, Molde = Molde, Nome = NomeEstilo
        };
        foreach (KeyValuePair<string, Point2d> kv in PosTexto)
            g.PosTexto[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, double> kv in RotTexto)
            g.RotTexto[kv.Key] = kv.Value;
        return g;
    }

    public void DefinirGeral(KeyMapEstilo e)
    {
        Rotulo = e.Rotulo; CorDestaque = e.CorDestaque; CorDestaqueRgb = e.CorDestaqueRgb; Transparencia = e.Transparencia; Padrao = e.Padrao; EscalaHachura = e.EscalaHachura;
        AnguloHachura = e.AnguloHachura; CorFundo = e.CorFundo; FatorTexto = e.FatorTexto; Titulo = e.Titulo;
        Destaque = e.Destaque; Molde = e.Molde; NomeEstilo = e.Nome;
        PosTexto.Clear();
        foreach (KeyValuePair<string, Point2d> kv in e.PosTexto)
            PosTexto[kv.Key] = kv.Value;
        RotTexto.Clear();
        foreach (KeyValuePair<string, double> kv in e.RotTexto)
            RotTexto[kv.Key] = kv.Value;
    }

    /// <summary>Aparencia que vale para o layout: a propria dele ou a geral.</summary>
    public KeyMapEstilo Para(string layout) => Estilos.TryGetValue(layout, out KeyMapEstilo? e) ? e : Geral();

    /// <summary>Copia so com o que o desenho do mapa usa, ja com a aparencia do layout.</summary>
    public KeyMapConfig Efetivo(string layout)
    {
        var c = new KeyMapConfig { UsarCarimbo = UsarCarimbo, TotalManual = TotalManual, Digitos = Digitos, Inicio = Inicio, NomeAba = NomeAba, Automatico = Automatico, Agrupar = Agrupar, EspBase = EspBase, EspFolhas = EspFolhas, LayersOriginais = LayersOriginais, VistaVp = VistaVp, CorBaseRgb = CorBaseRgb, Rotacao = Rotacao, Tamanho = Tamanho, Norte = Norte, PanX = PanX, PanY = PanY, TitX = TitX, TitY = TitY, NorX = NorX, NorY = NorY, EspTexto = EspTexto, EspTitulo = EspTitulo, EspNorte = EspNorte };
        c.Mascara.AddRange(Mascara);
        c.OrdemLayers.AddRange(OrdemLayers);
        foreach (KeyValuePair<string, int> kv in CoresLayer)
            c.CoresLayer[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, int> kv in TranspLayer)
            c.TranspLayer[kv.Key] = kv.Value;
        foreach (KeyValuePair<string, int> kv in EspLayer)
            c.EspLayer[kv.Key] = kv.Value;
        c.DefinirGeral(Para(layout));
        return c;
    }

    /// <summary>Caixa propria de um layout (quando o mapa foi movido/escalado so nele); os outros usam a caixa geral.</summary>
    public Dictionary<string, (Point2d Min, Point2d Max)> Caixas { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool TemCaixa => CaixaMin.HasValue && CaixaMax.HasValue;

    /// <summary>Corredor na base: a escolha de codes ja foi feita (sem ela, o corredor e explodido como antes).</summary>
    public bool CorEscolhido { get; set; }

    /// <summary>Codes de ponto cujas feature lines entram no mapa.</summary>
    public HashSet<string> CorPontos { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Codes de link hachurados em planta.</summary>
    public HashSet<string> CorLinks { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Codes de shape hachurados em planta.</summary>
    public HashSet<string> CorShapes { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Mascara: contorno no Model (coordenadas do Model). So o que esta dentro aparece no mapa (recorte da base).</summary>
    public List<Point2d> Mascara { get; } = new();

    public bool TemMascara => Mascara.Count >= 3;

    /// <summary>Espessura das linhas da base (centesimos de mm; -1 = a de cada objeto/layer, como antes).</summary>
    public int EspBase { get; set; } = -1;

    /// <summary>Espessura do contorno das folhas (centesimos de mm; -1 = da layer MAPA_CHAVE_FOLHAS).</summary>
    public int EspFolhas { get; set; } = -1;

    /// <summary>Giro do mapa no papel, em graus (anti-horario). 0 = norte do Model para cima.</summary>
    public double Rotacao { get; set; }

    /// <summary>Zoom do mapa dentro do lugar escolhido (1 = a base inteira cabe no lugar). O lugar nao muda; o que passa dele e cortado.</summary>
    public double Tamanho { get; set; } = 1.0;

    /// <summary>Deslocamento do mapa dentro do lugar, em fracao da largura/altura do lugar.</summary>
    public double PanX { get; set; }
    public double PanY { get; set; }

    /// <summary>Posicao do titulo "MAPA CHAVE" no lugar (fracao 0..1 a partir do canto inferior esquerdo; negativo = padrao, no topo).</summary>
    public double TitX { get; set; } = -1;
    public double TitY { get; set; } = -1;

    /// <summary>Posicao do centro da seta do norte no lugar (fracao 0..1; negativo = padrao, canto superior direito).</summary>
    public double NorX { get; set; } = -1;
    public double NorY { get; set; } = -1;

    /// <summary>Seta do norte no canto superior direito do mapa, girada com ele.</summary>
    public bool Norte { get; set; }

    /// <summary>
    /// true = a base mantem layers e cores dos objetos originais (feature lines do corredor na layer e cor
    /// do estilo delas); false = tudo da base numa layer so (MAPA_CHAVE_BASE), com a cor da layer.
    /// </summary>
    public bool LayersOriginais { get; set; } = true;

    /// <summary>Cor RGB de toda a base (0xRRGGBB; -1 = cores dos objetos).</summary>
    public int CorBaseRgb { get; set; } = -1;

    /// <summary>Cor RGB por layer dos objetos da base (vale sobre a cor da base toda).</summary>
    public Dictionary<string, int> CoresLayer { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Vista copiada pela base: "" = Model (layers desligadas/congeladas ficam de fora); handle de uma
    /// viewport = alem disso, layers congeladas nela ficam de fora e valem as cores/linetype/transparencia
    /// trocadas so nela (VP overrides).
    /// </summary>
    public string VistaVp { get; set; } = "";

    /// <summary>Transparencia (%) por layer dos objetos da base (0 a 90).</summary>
    public Dictionary<string, int> TranspLayer { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Espessura de linha por layer dos objetos da base (centesimos de mm, ex. 35 = 0,35 mm).</summary>
    public Dictionary<string, int> EspLayer { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Resumo de um layout para a lista do painel.</summary>
internal sealed record KeyMapSheet(string Layout, int Ordem, int Regioes, bool TemMapa);

/// <summary>
/// Mapa-chave automatico. A base (objetos escolhidos no Model) vira o bloco C3D_MAPACHAVE.
/// Em cada layout com viewport sobre a base, o plugin insere o bloco na caixa escolhida,
/// desenha o contorno da area de cada folha com o numero/nome e hachura a area da propria
/// folha. Tudo o que o plugin cria leva XData C3D_MAPACHAVE e e refeito a cada atualizacao.
/// </summary>
internal static class LayoutKeyMap
{
    public const string App = "C3D_MAPACHAVE";
    public const string Bloco = "C3D_MAPACHAVE";
    public const string LayerBase = "MAPA_CHAVE_BASE";
    public const string LayerFolhas = "MAPA_CHAVE_FOLHAS";
    public const string LayerTexto = "MAPA_CHAVE_TEXTO";
    public const string LayerNorte = "MAPA_CHAVE_NORTE";
    public const string LayerDestaque = "MAPA_CHAVE_DESTAQUE";

    /// <summary>Disparado depois de gerar, remover ou mudar a configuracao (o painel se atualiza).</summary>
    public static event EventHandler? Changed;

    internal static void AvisarMudanca() => Changed?.Invoke(null, EventArgs.Empty);

    // ------------------------------------------------------------------
    // Configuracao
    // ------------------------------------------------------------------

    public static KeyMapConfig Ler(Database db)
    {
        var cfg = new KeyMapConfig();
        using Transaction tr = db.TransactionManager.StartTransaction();
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
        if (nod.Contains(App) && tr.GetObject(nod.GetAt(App), OpenMode.ForRead) is Xrecord xr && xr.Data is ResultBuffer rb)
        {
            string? caixaDe = null;
            Point2d? caixaMin = null;
            KeyMapEstilo? est = null; // depois de um code 6 (layout) ou 300 (estilo salvo), os codes de aparencia sao dele
            string? posDe = null;
            Point2d? estMin = null;
            foreach (TypedValue tv in rb)
            {
                switch (tv.TypeCode)
                {
                    case 4: caixaDe = Convert.ToString(tv.Value); caixaMin = null; break;
                    case 12: { var p = (Point3d)tv.Value; caixaMin = new Point2d(p.X, p.Y); break; }
                    case 13:
                    {
                        var p = (Point3d)tv.Value;
                        if (caixaDe is { Length: > 0 } && caixaMin is Point2d mn)
                            cfg.Caixas[caixaDe] = (mn, new Point2d(p.X, p.Y));
                        break;
                    }
                    case 70: cfg.Rotulo = Convert.ToInt32(tv.Value); break;
                    case 71: cfg.Automatico = Convert.ToInt32(tv.Value) != 0; break;
                    case 62: cfg.CorDestaque = Convert.ToInt16(tv.Value); break;
                    case 95: cfg.CorDestaqueRgb = Convert.ToInt32(tv.Value); break;
                    case 96: if (est is not null) est.CorDestaqueRgb = Convert.ToInt32(tv.Value); break;
                    case 97: cfg.CorBaseRgb = Convert.ToInt32(tv.Value); break;
                    case 307: cfg.VistaVp = Convert.ToString(tv.Value) ?? ""; break;
                    case 303:
                    {
                        string v = Convert.ToString(tv.Value) ?? "";
                        int bar = v.IndexOf('|');
                        if (bar > 0 && int.TryParse(v.Substring(0, bar), out int rgbL) && bar + 1 < v.Length)
                            cfg.CoresLayer[v.Substring(bar + 1)] = rgbL;
                        break;
                    }
                    case 306:
                    {
                        string v = Convert.ToString(tv.Value) ?? "";
                        int bar = v.IndexOf('|');
                        if (bar > 0 && int.TryParse(v.Substring(0, bar), out int tL) && bar + 1 < v.Length)
                            cfg.TranspLayer[v.Substring(bar + 1)] = Math.Clamp(tL, 0, 90);
                        break;
                    }
                    case 308:
                    {
                        string v = Convert.ToString(tv.Value) ?? "";
                        int bar = v.IndexOf('|');
                        if (bar > 0 && int.TryParse(v.Substring(0, bar), out int eL) && bar + 1 < v.Length)
                            cfg.EspLayer[v.Substring(bar + 1)] = eL;
                        break;
                    }
                    case 171: cfg.EspTexto = Convert.ToInt32(tv.Value); break;
                    case 172: cfg.EspTitulo = Convert.ToInt32(tv.Value); break;
                    case 173: cfg.EspNorte = Convert.ToInt32(tv.Value); break;
                    case 1: if (tv.Value is string ol && ol.Length > 0) cfg.OrdemLayers.Add(ol); break;
                    case 309:
                    {
                        // Giro de texto de folha: "angulo|nome" (radianos, invariante), no estilo aberto ou no geral.
                        string v = Convert.ToString(tv.Value) ?? "";
                        int bar = v.IndexOf('|');
                        if (bar > 0 && bar + 1 < v.Length && double.TryParse(v.Substring(0, bar), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double aR))
                            (est?.RotTexto ?? cfg.RotTexto)[v.Substring(bar + 1)] = aR;
                        break;
                    }
                    case 282: cfg.LayersOriginais = Convert.ToInt32(tv.Value) != 0; break;
                    case 72: cfg.Transparencia = Convert.ToInt32(tv.Value); break;
                    case 2: cfg.Padrao = Convert.ToString(tv.Value) ?? "SOLID"; break;
                    case 40: cfg.EscalaHachura = Convert.ToDouble(tv.Value); break;
                    case 50: cfg.AnguloHachura = Convert.ToDouble(tv.Value); break;
                    case 63: cfg.CorFundo = Convert.ToInt16(tv.Value); break;
                    case 41: cfg.FatorTexto = Convert.ToDouble(tv.Value); break;
                    case 73: cfg.UsarCarimbo = Convert.ToInt32(tv.Value) != 0; break;
                    case 74: cfg.TotalManual = Convert.ToInt32(tv.Value); break;
                    case 90: cfg.Digitos = Math.Clamp(Convert.ToInt32(tv.Value), 1, 5); break;
                    case 91: cfg.Inicio = Math.Max(0, Convert.ToInt32(tv.Value)); break;
                    case 92: cfg.NomeAba = Convert.ToInt32(tv.Value) != 0; break;
                    case 75: cfg.Titulo = Convert.ToInt32(tv.Value) != 0; break;
                    case 280: cfg.Agrupar = Convert.ToInt32(tv.Value) != 0; break;
                    case 79: { bool d = Convert.ToInt32(tv.Value) != 0; if (est is not null) est.Destaque = d; else cfg.Destaque = d; break; }
                    case 305: { string m = Convert.ToString(tv.Value) ?? ""; if (est is not null) est.Molde = m; else cfg.Molde = m; break; }
                    case 302: { string n = Convert.ToString(tv.Value) ?? ""; if (est is not null) est.Nome = n; else cfg.NomeEstilo = n; break; }
                    case 10: { var p = (Point3d)tv.Value; cfg.CaixaMin = new Point2d(p.X, p.Y); break; }
                    case 11: { var p = (Point3d)tv.Value; cfg.CaixaMax = new Point2d(p.X, p.Y); break; }
                    case 330: cfg.Base.Add((ObjectId)tv.Value); break;
                    case 17: { var p = (Point3d)tv.Value; cfg.Mascara.Add(new Point2d(p.X, p.Y)); break; }
                    case 93: cfg.EspBase = Convert.ToInt32(tv.Value); break;
                    case 52: cfg.Rotacao = Convert.ToDouble(tv.Value); break;
                    case 44: cfg.Tamanho = Math.Clamp(Convert.ToDouble(tv.Value), 0.1, 20); break;
                    case 45: cfg.PanX = Convert.ToDouble(tv.Value); break;
                    case 46: cfg.PanY = Convert.ToDouble(tv.Value); break;
                    case 47: cfg.TitX = Convert.ToDouble(tv.Value); break;
                    case 48: cfg.TitY = Convert.ToDouble(tv.Value); break;
                    case 49: cfg.NorX = Convert.ToDouble(tv.Value); break;
                    case 140: cfg.NorY = Convert.ToDouble(tv.Value); break;
                    case 281: cfg.Norte = Convert.ToInt32(tv.Value) != 0; break;
                    case 94: cfg.EspFolhas = Convert.ToInt32(tv.Value); break;
                    case 304:
                    {
                        // Corredor: "X:" = escolha feita; "F:/L:/S:<code>" = feature line, link, shape.
                        string v = Convert.ToString(tv.Value) ?? "";
                        if (v.Length < 2 || v[1] != ':')
                            break;
                        cfg.CorEscolhido = true;
                        string code = v.Substring(2);
                        switch (v[0])
                        {
                            case 'F': cfg.CorPontos.Add(code); break;
                            case 'L': cfg.CorLinks.Add(code); break;
                            case 'S': cfg.CorShapes.Add(code); break;
                        }
                        break;
                    }
                    case 3: if (Convert.ToString(tv.Value) is { Length: > 0 } ln) cfg.Layouts.Add(ln); break;
                    case 8: if (Convert.ToString(tv.Value) is { Length: > 0 } fo) cfg.Fora.Add(fo); break;
                    case 9: if (Convert.ToString(tv.Value) is { Length: > 0 } ex) cfg.Extras.Add(ex); break;
                    case 6:
                        est = null;
                        if (Convert.ToString(tv.Value) is { Length: > 0 } en)
                            cfg.Estilos[en] = est = new KeyMapEstilo();
                        break;
                    case 300:
                        est = null;
                        if (Convert.ToString(tv.Value) is { Length: > 0 } pn)
                            cfg.Presets[pn] = est = new KeyMapEstilo();
                        break;
                    case 301: posDe = Convert.ToString(tv.Value); break;
                    case 15: { var p = (Point3d)tv.Value; estMin = new Point2d(p.X, p.Y); break; }
                    case 16:
                    {
                        var p = (Point3d)tv.Value;
                        if (est is not null && estMin is Point2d em)
                            est.Caixa = (em, new Point2d(p.X, p.Y));
                        estMin = null;
                        break;
                    }
                    case 14:
                    {
                        var p = (Point3d)tv.Value;
                        if (posDe is { Length: > 0 })
                            (est?.PosTexto ?? cfg.PosTexto)[posDe] = new Point2d(p.X, p.Y);
                        break;
                    }
                    case 76: if (est is not null) est.Rotulo = Convert.ToInt32(tv.Value); break;
                    case 77: if (est is not null) est.Transparencia = Convert.ToInt32(tv.Value); break;
                    case 78: if (est is not null) est.Titulo = Convert.ToInt32(tv.Value) != 0; break;
                    case 64: if (est is not null) est.CorDestaque = Convert.ToInt16(tv.Value); break;
                    case 65: if (est is not null) est.CorFundo = Convert.ToInt16(tv.Value); break;
                    case 7: if (est is not null) est.Padrao = Convert.ToString(tv.Value) ?? "SOLID"; break;
                    case 42: if (est is not null) est.EscalaHachura = Convert.ToDouble(tv.Value); break;
                    case 43: if (est is not null) est.FatorTexto = Convert.ToDouble(tv.Value); break;
                    case 51: if (est is not null) est.AnguloHachura = Convert.ToDouble(tv.Value); break;
                }
            }
        }
        if (cfg.Layouts.Count > 0)
        {
            // Formato antigo "so nestes layouts": os outros viram "fora" e os da lista entram mesmo sem viewport.
            var dicL = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dicL)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (lay.ModelType)
                    continue;
                if (cfg.Layouts.Contains(lay.LayoutName, StringComparer.OrdinalIgnoreCase))
                    cfg.Extras.Add(lay.LayoutName);
                else
                    cfg.Fora.Add(lay.LayoutName);
            }
            cfg.Layouts.Clear();
        }
        tr.Commit();
        return cfg;
    }

    public static bool Existe(Database db)
    {
        using Transaction tr = db.TransactionManager.StartTransaction();
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
        bool ok = nod.Contains(App);
        tr.Commit();
        return ok;
    }

    public static void Gravar(Document doc, KeyMapConfig cfg)
    {
        using DocumentLock _ = doc.LockDocument();
        Database db = doc.Database;
        using Transaction tr = db.TransactionManager.StartTransaction();
        var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForWrite);
        Xrecord xr;
        if (nod.Contains(App))
        {
            xr = (Xrecord)tr.GetObject(nod.GetAt(App), OpenMode.ForWrite);
        }
        else
        {
            xr = new Xrecord();
            nod.SetAt(App, xr);
            tr.AddNewlyCreatedDBObject(xr, true);
        }

        var dados = new List<TypedValue>
        {
            new(1, "v1"),
            new(70, (short)cfg.Rotulo),
            new(71, (short)(cfg.Automatico ? 1 : 0)),
            new(62, cfg.CorDestaque),
            new(72, (short)cfg.Transparencia),
            new(2, cfg.Padrao),
            new(40, cfg.EscalaHachura),
            new(50, cfg.AnguloHachura),
            new(63, cfg.CorFundo),
            new(41, cfg.FatorTexto),
            new(73, (short)(cfg.UsarCarimbo ? 1 : 0)),
            new(74, (short)cfg.TotalManual),
            new(75, (short)(cfg.Titulo ? 1 : 0)),
            new(280, (short)(cfg.Agrupar ? 1 : 0)),
            new(79, (short)(cfg.Destaque ? 1 : 0)),
            new(305, cfg.Molde),
            new(302, cfg.NomeEstilo)
        };
        if (cfg.CaixaMin is Point2d a && cfg.CaixaMax is Point2d b)
        {
            dados.Add(new TypedValue(10, new Point3d(a.X, a.Y, 0)));
            dados.Add(new TypedValue(11, new Point3d(b.X, b.Y, 0)));
        }
        foreach (ObjectId id in cfg.Base.Where(i => !i.IsNull && !i.IsErased))
            dados.Add(new TypedValue(330, id));
        foreach (Point2d m in cfg.Mascara)
            dados.Add(new TypedValue(17, new Point3d(m.X, m.Y, 0)));
        dados.Add(new TypedValue(93, cfg.EspBase));
        dados.Add(new TypedValue(90, cfg.Digitos));
        dados.Add(new TypedValue(91, cfg.Inicio));
        dados.Add(new TypedValue(92, cfg.NomeAba ? 1 : 0));
        dados.Add(new TypedValue(94, cfg.EspFolhas));
        dados.Add(new TypedValue(52, cfg.Rotacao));
        dados.Add(new TypedValue(44, cfg.Tamanho));
        dados.Add(new TypedValue(45, cfg.PanX));
        dados.Add(new TypedValue(46, cfg.PanY));
        dados.Add(new TypedValue(47, cfg.TitX));
        dados.Add(new TypedValue(48, cfg.TitY));
        dados.Add(new TypedValue(49, cfg.NorX));
        dados.Add(new TypedValue(140, cfg.NorY));
        dados.Add(new TypedValue(281, (short)(cfg.Norte ? 1 : 0)));
        dados.Add(new TypedValue(282, (short)(cfg.LayersOriginais ? 1 : 0)));
        dados.Add(new TypedValue(95, cfg.CorDestaqueRgb));
        dados.Add(new TypedValue(97, cfg.CorBaseRgb));
        dados.Add(new TypedValue(307, cfg.VistaVp));
        if (cfg.EspTexto is int eTx)
            dados.Add(new TypedValue(171, (short)eTx));
        if (cfg.EspTitulo is int eTi)
            dados.Add(new TypedValue(172, (short)eTi));
        if (cfg.EspNorte is int eNo)
            dados.Add(new TypedValue(173, (short)eNo));
        foreach (string ol in cfg.OrdemLayers)
            dados.Add(new TypedValue(1, ol)); // codigo de texto (310 e binario: dava "String to Byte[]" no 2.213.0)
        foreach (KeyValuePair<string, int> kv in cfg.CoresLayer)
            dados.Add(new TypedValue(303, kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + kv.Key));
        foreach (KeyValuePair<string, int> kv in cfg.TranspLayer)
            dados.Add(new TypedValue(306, kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + kv.Key));
        foreach (KeyValuePair<string, int> kv in cfg.EspLayer)
            dados.Add(new TypedValue(308, kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + kv.Key));
        if (cfg.CorEscolhido)
        {
            dados.Add(new TypedValue(304, "X:"));
            foreach (string c in cfg.CorPontos)
                dados.Add(new TypedValue(304, "F:" + c));
            foreach (string c in cfg.CorLinks)
                dados.Add(new TypedValue(304, "L:" + c));
            foreach (string c in cfg.CorShapes)
                dados.Add(new TypedValue(304, "S:" + c));
        }
        foreach (string fo in cfg.Fora)
            dados.Add(new TypedValue(8, fo));
        foreach (string ex in cfg.Extras)
            dados.Add(new TypedValue(9, ex));
        foreach (KeyValuePair<string, (Point2d Min, Point2d Max)> kv in cfg.Caixas)
        {
            dados.Add(new TypedValue(4, kv.Key));
            dados.Add(new TypedValue(12, new Point3d(kv.Value.Min.X, kv.Value.Min.Y, 0)));
            dados.Add(new TypedValue(13, new Point3d(kv.Value.Max.X, kv.Value.Max.Y, 0)));
        }
        void Posicoes(Dictionary<string, Point2d> pos)
        {
            foreach (KeyValuePair<string, Point2d> pt in pos)
            {
                dados.Add(new TypedValue(301, pt.Key));
                dados.Add(new TypedValue(14, new Point3d(pt.Value.X, pt.Value.Y, 0)));
            }
        }
        void Rotacoes(Dictionary<string, double> rot)
        {
            foreach (KeyValuePair<string, double> r in rot)
                dados.Add(new TypedValue(309, r.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + r.Key));
        }
        void Estilo(int abre, string nome, KeyMapEstilo e)
        {
            dados.Add(new TypedValue(abre, nome));
            dados.Add(new TypedValue(76, (short)e.Rotulo));
            dados.Add(new TypedValue(77, (short)e.Transparencia));
            dados.Add(new TypedValue(78, (short)(e.Titulo ? 1 : 0)));
            dados.Add(new TypedValue(64, e.CorDestaque));
            dados.Add(new TypedValue(96, e.CorDestaqueRgb));
            dados.Add(new TypedValue(65, e.CorFundo));
            dados.Add(new TypedValue(7, e.Padrao));
            dados.Add(new TypedValue(42, e.EscalaHachura));
            dados.Add(new TypedValue(43, e.FatorTexto));
            dados.Add(new TypedValue(51, e.AnguloHachura));
            dados.Add(new TypedValue(79, (short)(e.Destaque ? 1 : 0)));
            dados.Add(new TypedValue(305, e.Molde));
            dados.Add(new TypedValue(302, e.Nome));
            if (e.Caixa is (Point2d Min, Point2d Max) cxE)
            {
                dados.Add(new TypedValue(15, new Point3d(cxE.Min.X, cxE.Min.Y, 0)));
                dados.Add(new TypedValue(16, new Point3d(cxE.Max.X, cxE.Max.Y, 0)));
            }
            Posicoes(e.PosTexto);
            Rotacoes(e.RotTexto);
        }
        // Ordem importa na leitura: geral primeiro; depois cada layout (code 6) e cada estilo salvo (code 300).
        Posicoes(cfg.PosTexto);
        Rotacoes(cfg.RotTexto);
        foreach (KeyValuePair<string, KeyMapEstilo> le in cfg.Estilos)
            Estilo(6, le.Key, le.Value);
        foreach (KeyValuePair<string, KeyMapEstilo> pe in cfg.Presets)
            Estilo(300, pe.Key, pe.Value);
        xr.Data = new ResultBuffer(dados.ToArray());
        tr.Commit();

        KeyMapSync.Atualizar(db, cfg.Automatico);
    }

    // ------------------------------------------------------------------
    // Gerar / remover
    // ------------------------------------------------------------------

    /// <summary>Valor no XData que marca uma previa (fica de fora da atualizacao normal).</summary>
    private const string MarcaPrevia = "previa";

    /// <summary>Caixa (papel) e escala/centro para levar a base ao papel.</summary>
    internal sealed record Encaixe(Point2d C0, Point2d C1, double S, Point2d CentroCaixa, Point2d CentroBase)
    {
        public double Bw => Math.Abs(C1.X - C0.X);
        public double Bh => Math.Abs(C1.Y - C0.Y);

        /// <summary>Giro do mapa no papel (radianos).</summary>
        public double Ang { get; init; }

        public Point2d Papel(Point2d p)
        {
            double dx = (p.X - CentroBase.X) * S, dy = (p.Y - CentroBase.Y) * S;
            double c = Math.Cos(Ang), sn = Math.Sin(Ang);
            return new Point2d(CentroCaixa.X + dx * c - dy * sn, CentroCaixa.Y + dx * sn + dy * c);
        }

        /// <summary>Model -> papel (para blocos e o molde): escala, giro e deslocamento.</summary>
        public Matrix3d Matriz
        {
            get
            {
                Point2d o = Papel(Point2d.Origin);
                return Matrix3d.Displacement(new Vector3d(o.X, o.Y, 0)) *
                       Matrix3d.Rotation(Ang, Vector3d.ZAxis, Point3d.Origin) *
                       Matrix3d.Scaling(S, Point3d.Origin);
            }
        }

        /// <summary>Com titulo, a base fica abaixo da faixa do titulo (12% do alto da caixa).</summary>
        public bool Titulo { get; init; }

        /// <summary>Quanto o centro da base fica abaixo do centro da caixa (negativo com titulo).</summary>
        public double Dy => CentroCaixa.Y - (C0.Y + C1.Y) / 2;

        /// <summary>Papel -> Model (inverso de Papel).</summary>
        public Point2d Model(Point2d p)
        {
            double dx = (p.X - CentroCaixa.X) / S, dy = (p.Y - CentroCaixa.Y) / S;
            double c = Math.Cos(-Ang), sn = Math.Sin(-Ang);
            return new Point2d(CentroBase.X + dx * c - dy * sn, CentroBase.Y + dx * sn + dy * c);
        }

        /// <summary>Os 4 cantos do lugar (caixa no papel) levados ao Model: o que o mapa pode mostrar.</summary>
        public Point2d[] JanelaModel()
        {
            double x0 = Math.Min(C0.X, C1.X), x1 = Math.Max(C0.X, C1.X), y0 = Math.Min(C0.Y, C1.Y), y1 = Math.Max(C0.Y, C1.Y);
            return new[] { Model(new Point2d(x0, y0)), Model(new Point2d(x1, y0)), Model(new Point2d(x1, y1)), Model(new Point2d(x0, y1)) };
        }

        public static Encaixe De(Point2d c0, Point2d c1, Extents3d ext, bool titulo, KeyMapConfig cfg) =>
            De(c0, c1, ext, titulo, cfg.Rotacao, cfg.Tamanho, cfg.PanX, cfg.PanY);

        public static Encaixe De(Point2d c0, Point2d c1, Extents3d ext, bool titulo = false, double graus = 0, double zoom = 1, double panX = 0, double panY = 0)
        {
            double ang = graus * Math.PI / 180.0;
            double bw = Math.Abs(c1.X - c0.X), bh = Math.Abs(c1.Y - c0.Y);
            double ew0 = Math.Max(1e-9, ext.MaxPoint.X - ext.MinPoint.X);
            double eh0 = Math.Max(1e-9, ext.MaxPoint.Y - ext.MinPoint.Y);
            // Extensao da base girada (retangulo envolvente do retangulo girado).
            double ca = Math.Abs(Math.Cos(ang)), sa = Math.Abs(Math.Sin(ang));
            double ew = ew0 * ca + eh0 * sa, eh = ew0 * sa + eh0 * ca;
            double util = titulo ? bh * 0.88 : bh;
            double s = Math.Min(bw / ew, util / eh) * 0.96 * Math.Clamp(zoom, 0.1, 20);
            return new Encaixe(c0, c1, s,
                new Point2d((c0.X + c1.X) / 2 + panX * bw, (c0.Y + c1.Y) / 2 - (titulo ? bh * 0.06 : 0) + panY * bh),
                new Point2d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2)) { Titulo = titulo, Ang = ang };
        }
    }

    /// <summary>Ponto do titulo (topo-centro do texto) no papel: o escolhido ou o padrao, no topo do lugar.</summary>
    internal static Point2d PosTitulo(KeyMapConfig cfg, Encaixe enc)
    {
        double x0 = Math.Min(enc.C0.X, enc.C1.X), y0 = Math.Min(enc.C0.Y, enc.C1.Y);
        double alt = Math.Min(enc.Bw, enc.Bh) * 0.05;
        return cfg.TitX >= 0 && cfg.TitY >= 0
            ? new Point2d(x0 + cfg.TitX * enc.Bw, y0 + cfg.TitY * enc.Bh)
            : new Point2d(x0 + enc.Bw / 2, y0 + enc.Bh - alt * 0.3);
    }

    /// <summary>Centro da seta do norte no papel: o escolhido ou o padrao, no canto superior direito do lugar.</summary>
    internal static Point2d PosNorte(KeyMapConfig cfg, Encaixe enc, bool comTitulo)
    {
        double x0 = Math.Min(enc.C0.X, enc.C1.X), y0 = Math.Min(enc.C0.Y, enc.C1.Y);
        double m = Math.Min(enc.Bw, enc.Bh), tam = m * 0.14;
        return cfg.NorX >= 0 && cfg.NorY >= 0
            ? new Point2d(x0 + cfg.NorX * enc.Bw, y0 + cfg.NorY * enc.Bh)
            : new Point2d(x0 + enc.Bw - tam * 0.6, y0 + enc.Bh - (comTitulo ? m * 0.05 * 1.9 : 0) - tam * 0.6);
    }

    /// <summary>Lugar geral do mapa; sem lugar escolhido, uma caixa de 120 x 90 (so para previa e recorte).</summary>
    internal static (Point2d Min, Point2d Max) CaixaGeral(KeyMapConfig cfg) =>
        cfg.CaixaMin is Point2d a && cfg.CaixaMax is Point2d b ? (a, b) : (new Point2d(0, 0), new Point2d(120, 90));

    /// <summary>
    /// Contorno (no Model) do que o mapa mostra: a mascara, cortada pelo lugar quando o mapa tem zoom
    /// ou foi deslocado (ai parte da base passaria do lugar). null = nada a cortar; vazio = nada aparece.
    /// </summary>
    internal static Point2d[]? Recorte(KeyMapConfig cfg, Encaixe enc)
    {
        bool janela = Math.Abs(cfg.Tamanho - 1) > 1e-6 || Math.Abs(cfg.PanX) > 1e-9 || Math.Abs(cfg.PanY) > 1e-9;
        if (!cfg.TemMascara)
            return janela ? enc.JanelaModel() : null;
        Point2d[] m = cfg.Mascara.ToArray();
        if (m.Length > 3 && m[0].GetDistanceTo(m[^1]) < 1e-7)
            m = m.Take(m.Length - 1).ToArray();
        return janela ? KeyMapRecorte.PorConvexo(m, enc.JanelaModel()) : m;
    }

    /// <summary>
    /// Refaz o mapa-chave em todos os layouts que mostram a base (mais os incluidos de proposito,
    /// como a capa), menos os que tiveram o mapa tirado. Cada layout usa a aparencia propria, se
    /// tiver, ou a geral. reconstruirBase = refaz o bloco a partir dos objetos do Model.
    /// </summary>
    public static OpResult Gerar(Document doc, bool reconstruirBase)
    {
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        if (cfg.Base.Count(i => !i.IsNull && !i.IsErased) == 0)
            return new OpResult(0, 0, "Escolha primeiro os objetos da base no Model (Escolher base).");
        if (!cfg.TemCaixa)
            return new OpResult(0, 0, "Escolha primeiro o lugar do mapa no layout (Escolher lugar).");

        using DocumentLock _ = doc.LockDocument();
        int layouts = 0, regioesTotal = 0, fora = 0, movidos = 0;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (ObjectId blocoId, Extents3d? ext, DBDictionary dic) = Preparar(tr, db, cfg, reconstruirBase);
            if (ext is null)
                return new OpResult(0, 0, "A base do mapa-chave ficou vazia (os objetos escolhidos nao puderam ser copiados).");

            List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas = Folhas(tr, db, ext.Value);
            foreach (var folha in folhas)
            {
                var btr = (BlockTableRecord)tr.GetObject(folha.Btr, OpenMode.ForWrite);
                // Caixa deste layout: a propria (movido/escalado nele) ou a geral. Se o usuario moveu ou
                // escalou a base do mapa com MOVE/SCALE, a caixa acompanha e fica guardada para o layout.
                bool titulo = cfg.Para(folha.Nome).Titulo;
                Encaixe enc = cfg.Caixas.TryGetValue(folha.Nome, out (Point2d Min, Point2d Max) cx)
                    ? Encaixe.De(cx.Min, cx.Max, ext.Value, titulo, cfg)
                    : Encaixe.De(cfg.CaixaMin!.Value, cfg.CaixaMax!.Value, ext.Value, titulo, cfg);
                if (DetectarMovimento(tr, btr, blocoId) is (Point2d Min, Point2d Max) nova)
                {
                    cfg.Caixas[folha.Nome] = nova;
                    enc = Encaixe.De(nova.Min, nova.Max, ext.Value, titulo, cfg);
                    movidos++;
                }
                Limpar(tr, btr, incluirPrevias: false);
                if (cfg.Fora.Contains(folha.Nome))
                {
                    fora++;
                    continue;
                }
                // Sem viewport sobre a base so entra se foi incluida de proposito (capa, indice):
                // recebe a base e o contorno de todas as folhas, sem destaque.
                if (folha.Regioes.Count == 0 && !cfg.Extras.Contains(folha.Nome))
                    continue;
                regioesTotal += Desenhar(tr, dic, btr, folha, folhas, cfg, blocoId, enc, previa: false);
                layouts++;
            }
            tr.Commit();
        }
        if (movidos > 0)
            Gravar(doc, cfg);

        AvisarMudanca();
        string extra = (movidos > 0 ? $"; {movidos} com o mapa movido a mao (lugar guardado para a prancha)" : "") +
                       (fora > 0 ? $"; {fora} layout(s) sem mapa por escolha sua" : "") +
                       (cfg.Estilos.Count > 0 ? $"; {cfg.Estilos.Count} com aparencia propria" : "");
        return new OpResult(layouts, 0,
            layouts > 0
                ? $"Mapa-chave em {layouts} layout(s) ({regioesTotal} area(s) de folha){extra}."
                : "Nenhuma viewport mostra a base: confira a base escolhida e as viewports das folhas.");
    }

    /// <summary>
    /// Previa: o mapa-chave completo (base, todas as folhas e a hachura da folha deste layout, se
    /// houver) desenhado na caixa dada, no layout dado, sem mexer na configuracao. Fica marcado
    /// como previa: a atualizacao normal nao apaga nem refaz; "Remover previas" tira.
    /// </summary>
    public static OpResult Previa(Document doc, string layout, Point2d c0, Point2d c1)
    {
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        if (cfg.Base.Count(i => !i.IsNull && !i.IsErased) == 0)
            return new OpResult(0, 0, "Escolha primeiro os objetos da base no Model (Escolher base).");
        if (Math.Abs(c1.X - c0.X) < 1e-6 || Math.Abs(c1.Y - c0.Y) < 1e-6)
            return new OpResult(0, 1, "A caixa da previa precisa ter largura e altura.");

        using DocumentLock _ = doc.LockDocument();
        int regioes;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            (ObjectId blocoId, Extents3d? ext, DBDictionary dic) = Preparar(tr, db, cfg, reconstruirBase: false);
            if (ext is null)
                return new OpResult(0, 0, "A base do mapa-chave ficou vazia (os objetos escolhidos nao puderam ser copiados).");
            List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas = Folhas(tr, db, ext.Value);
            int i = folhas.FindIndex(f => f.Nome.Equals(layout, StringComparison.OrdinalIgnoreCase));
            if (i < 0)
                return new OpResult(0, 1, $"Layout \"{layout}\" nao encontrado.");
            var btr = (BlockTableRecord)tr.GetObject(folhas[i].Btr, OpenMode.ForWrite);
            var enc = Encaixe.De(new Point2d(Math.Min(c0.X, c1.X), Math.Min(c0.Y, c1.Y)), new Point2d(Math.Max(c0.X, c1.X), Math.Max(c0.Y, c1.Y)), ext.Value, cfg.Para(layout).Titulo, cfg);
            regioes = Desenhar(tr, dic, btr, folhas[i], folhas, cfg, blocoId, enc, previa: true);
            tr.Commit();
        }
        AvisarMudanca();
        return new OpResult(1, 0, $"Previa do mapa-chave em {layout} ({Destaque(regioes)}). Para tirar: Mapa-chave > Remover previas. " +
                                  "Gostou do lugar? Use \"Escolher area\" na mesma caixa para valer em todas as pranchas.");

        static string Destaque(int r) => r > 0 ? $"{r} area(s) desta folha em destaque" : "esta prancha nao mostra a base: sem destaque";
    }

    /// <summary>Apaga so as previas (de todos os layouts).</summary>
    public static OpResult RemoverPrevias(Document doc)
    {
        int n = 0;
        using DocumentLock _ = doc.LockDocument();
        Database db = doc.Database;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dic)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (lay.ModelType)
                    continue;
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForWrite);
                n += Limpar(tr, btr, incluirPrevias: true, soPrevias: true);
            }
            tr.Commit();
        }
        AvisarMudanca();
        return new OpResult(n, 0, n == 0 ? "Nenhuma previa do mapa-chave no desenho." : $"{n} objeto(s) de previa removido(s).");
    }

    /// <summary>
    /// Poe (ou refaz) o mapa-chave nos layouts dados, com a aparencia dada so para eles; os outros
    /// layouts ficam como estao. Sem layouts: a aparencia vira a geral, de todas as pranchas, e as
    /// proprias sao apagadas. estilo null = nao mexe na aparencia (so inclui os layouts de volta).
    /// </summary>
    public static OpResult Aplicar(Document doc, IReadOnlyCollection<string> layouts, KeyMapEstilo? estilo)
    {
        KeyMapConfig cfg = Ler(doc.Database);
        if (layouts.Count == 0)
        {
            if (estilo is not null)
            {
                cfg.DefinirGeral(estilo);
                cfg.Estilos.Clear();
                if (estilo.Caixa is (Point2d Min, Point2d Max) cxG)
                {
                    // O estilo leva o lugar: vira o lugar geral e ninguem fica com lugar proprio.
                    cfg.CaixaMin = cxG.Min;
                    cfg.CaixaMax = cxG.Max;
                    cfg.Caixas.Clear();
                }
            }
        }
        else
        {
            foreach (string l in layouts.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                cfg.Fora.Remove(l);
                cfg.Extras.Add(l);
                if (estilo is not null)
                {
                    cfg.Estilos[l] = estilo;
                    if (estilo.Caixa is (Point2d Min, Point2d Max) cxL)
                    {
                        cfg.Caixas[l] = cxL; // o lugar do estilo vale para esta prancha
                        if (!cfg.TemCaixa)
                        {
                            cfg.CaixaMin = cxL.Min;
                            cfg.CaixaMax = cxL.Max;
                        }
                    }
                }
            }
        }
        Gravar(doc, cfg);
        if (!cfg.TemCaixa || cfg.Base.Count == 0)
        {
            AvisarMudanca();
            return new OpResult(0, 0, "Configuracao gravada. Falta escolher a base no Model e o lugar do mapa no layout para gerar.") { Mudou = false };
        }
        OpResult r = Gerar(doc, false);
        return layouts.Count == 0 ? r : r with { Mensagem = $"Aplicado em {layouts.Count} layout(s) marcado(s). " + r.Mensagem };
    }

    /// <summary>
    /// Copia o mapa-chave como esta desenhado no layout, depois de editado a mao. Tudo o que e do
    /// mapa (contornos, textos, titulo e o que mais estiver nas layers MAPA_CHAVE_*) vai para um
    /// bloco-molde em coordenadas do Model: o que foi apagado, movido ou alterado fica assim no
    /// estilo. A hachura do destaque e lida (padrao, escala, angulo, cor, fundo, transparencia) e
    /// refeita em cada prancha; se foi apagada, o estilo fica sem destaque. Cria so o bloco-molde.
    /// </summary>
    public static KeyMapEstilo? LerDoLayout(Document doc, string layout, out string mensagem)
    {
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        KeyMapEstilo est = cfg.Para(layout).Copia();
        est.PosTexto.Clear();
        est.RotTexto.Clear();
        est.Nome = "";
        using DocumentLock _ = doc.LockDocument();
        using Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        Extents3d? ext = bt.Has(Bloco) ? Extensao(tr, bt[Bloco], cfg) : null;
        if (ext is null)
        {
            mensagem = "Ainda nao ha mapa-chave neste desenho.";
            return null;
        }
        ObjectId blocoId = bt[Bloco];
        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas = Folhas(tr, db, ext.Value);
        int i = folhas.FindIndex(f => f.Nome.Equals(layout, StringComparison.OrdinalIgnoreCase));
        if (i < 0)
        {
            mensagem = $"Layout \"{layout}\" nao encontrado (abra o layout que tem o mapa editado).";
            return null;
        }

        BlockReference? baseRef = null;
        Hatch? hachura = null;
        var itens = new List<Entity>();
        var btr = (BlockTableRecord)tr.GetObject(folhas[i].Btr, OpenMode.ForRead);
        foreach (ObjectId id in btr)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not Entity en || en is Viewport)
                continue;
            bool doMapa;
            using (ResultBuffer? rb = en.GetXDataForApplication(App))
            {
                if (rb is not null && EhPrevia(rb))
                    continue;
                doMapa = rb is not null || en.Layer.StartsWith(PrefixoLayer, StringComparison.OrdinalIgnoreCase);
            }
            if (!doMapa)
                continue;
            if (en is BlockReference b && b.BlockTableRecord == blocoId)
                baseRef ??= b;
            else if (en is Hatch h && en.Layer.Equals(LayerDestaque, StringComparison.OrdinalIgnoreCase))
                hachura ??= h;
            else
                itens.Add(en);
        }
        if (baseRef is null)
        {
            mensagem = $"O layout \"{layout}\" nao tem a base do mapa-chave. Aplique o mapa nele primeiro (a base nao pode ser apagada).";
            return null;
        }

        double s = Math.Abs(baseRef.ScaleFactors.X);
        if (s < 1e-12)
        {
            mensagem = "A base do mapa-chave deste layout esta com escala zero.";
            return null;
        }

        // Bloco-molde: os itens do mapa levados do papel para o Model.
        string nomeMolde = "";
        for (int n = 1; n < 100000; n++)
        {
            nomeMolde = "C3D_MAPACHAVE_M" + n;
            if (!bt.Has(nomeMolde))
                break;
        }
        bt.UpgradeOpen();
        var molde = new BlockTableRecord { Name = nomeMolde, Origin = Point3d.Origin };
        bt.Add(molde);
        tr.AddNewlyCreatedDBObject(molde, true);
        Matrix3d paraPapelBase = baseRef.BlockTransform;
        Matrix3d paraModel = paraPapelBase.Inverse(); // desfaz escala, giro e deslocamento da base
        // Model -> papel pela base como esta no layout (escala, giro e deslocamento).
        Point2d Papel(Point2d p)
        {
            Point3d q = new Point3d(p.X, p.Y, 0).TransformBy(paraPapelBase);
            return new Point2d(q.X, q.Y);
        }
        KeyMapConfig cfgLayout = cfg.Efetivo(layout);
        int totalFolhas = cfg.TotalManual > 0 ? cfg.TotalManual : folhas.Count(f => f.Regioes.Count > 0);
        int copiados = 0, textos = 0, textosFixos = 0;
        bool temTitulo = false;
        foreach (Entity en in itens)
        {
            try
            {
                string? tag = TagDe(en);
                if (tag == TagNorte)
                    continue; // a seta do norte e refeita pela opcao Norte (gira com o mapa)
                if (tag == TagTitulo)
                    temTitulo = true;
                if (en is MText mt && tag is not null && tag.StartsWith(TagFolha, StringComparison.Ordinal))
                {
                    textos++;
                    // Texto reescrito a mao fica fixo; o que ainda e o numero/nome da folha continua automatico.
                    string nomeFolha = tag.Substring(TagFolha.Length);
                    int k = folhas.FindIndex(f => f.Nome.Equals(nomeFolha, StringComparison.OrdinalIgnoreCase));
                    if (k < 0 || mt.Contents != RotuloFolha(tr, dic, cfgLayout, folhas[k].Nome, NumeroDe(folhas, folhas[k].Nome), totalFolhas))
                    {
                        tag = null;
                        textosFixos++;
                    }
                }
                else if (en is MText or DBText)
                {
                    textos++;
                    textosFixos++;
                }
                var copia = (Entity)en.Clone();
                copia.TransformBy(paraModel);
                Adicionar(tr, molde, copia, false, tag);
                copiados++;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
            }
        }
        est.Molde = nomeMolde;
        est.Titulo = temTitulo;
        // Lugar do mapa neste layout, como esta agora (movido a mao ou nao): vai junto no estilo.
        est.Caixa = DetectarMovimento(tr, btr, blocoId) ?? LugarDe(cfg, layout);

        est.Destaque = hachura is not null || folhas[i].Regioes.Count == 0;
        if (hachura is not null)
        {
            est.Padrao = string.IsNullOrWhiteSpace(hachura.PatternName) ? "SOLID" : hachura.PatternName.ToUpperInvariant();
            if (hachura.Color.IsByAci)
            {
                est.CorDestaque = hachura.Color.ColorIndex;
                est.CorDestaqueRgb = -1;
            }
            else if (hachura.Color.IsByColor)
            {
                est.CorDestaqueRgb = (hachura.Color.Red << 16) | (hachura.Color.Green << 8) | hachura.Color.Blue;
            }
            if (hachura.Transparency.IsByAlpha)
                est.Transparencia = Math.Clamp((int)Math.Round((1 - hachura.Transparency.Alpha / 255.0) * 100), 0, 90);
            if (est.Padrao != "SOLID" && folhas[i].Regioes.Count > 0)
            {
                Point2d[] ref0 = folhas[i].Regioes[0].Select(Papel).ToArray();
                double fator = Math.Max(ref0[0].GetDistanceTo(ref0[1]) / 25.0, 0.05) * 0.25;
                est.EscalaHachura = Math.Round(hachura.PatternScale / fator, 3);
                est.AnguloHachura = Math.Round((hachura.PatternAngle - AnguloMaior(ref0)) * 180.0 / Math.PI, 1);
                AcColor fundo = hachura.BackgroundColor;
                est.CorFundo = fundo.IsNone || !fundo.IsByAci ? (short)-1 : fundo.ColorIndex;
            }
        }
        tr.Commit();
        mensagem = $"Mapa de \"{layout}\" copiado como esta: {copiados} objeto(s), {textos} texto(s)" +
                   (textosFixos > 0 ? $" ({textosFixos} com texto fixo, sem numeracao automatica)" : "") +
                   (est.Destaque ? $", destaque {est.Padrao}" : ", sem destaque (hachura apagada)") + ", com o lugar do mapa.";
        return est;
    }

    /// <summary>Ajustes lidos do mapa de um layout como esta no desenho ("Override with current settings").</summary>
    internal sealed class AjustesDoLayout
    {
        /// <summary>Numeros de folha fora da posicao automatica: nome do layout da folha -> posicao no Model.</summary>
        public Dictionary<string, Point2d> Movidos { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Numeros de folha que estao na posicao automatica (perdem a posicao guardada).</summary>
        public HashSet<string> NoPadrao { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Numeros de folha girados a mao: nome -> angulo no Model (radianos, relativo ao giro da base).</summary>
        public Dictionary<string, double> Girados { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Numeros de folha no angulo automatico (perdem o giro guardado).</summary>
        public HashSet<string> GiroPadrao { get; } = new(StringComparer.OrdinalIgnoreCase);

        public double? FatorTexto { get; set; }

        /// <summary>Lineweight (LineWeight) dos numeros (o mais comum), do titulo e da north arrow como estao na prancha.</summary>
        public int? EspTexto { get; set; }
        public int? EspTitulo { get; set; }
        public int? EspNorte { get; set; }
        public Point2d? Titulo { get; set; }
        public Point2d? Norte { get; set; }
        public double Rotacao { get; set; }
    }

    /// <summary>
    /// Le o mapa-chave do layout como esta agora, depois de editado a mao: posicao e altura dos
    /// numeros das folhas, lugar do titulo e da north arrow (fracao do lugar do mapa) e giro da base.
    /// Nao muda nada no desenho; a janela aplica isso em todas as pranchas.
    /// </summary>
    internal static AjustesDoLayout? LerAjustesDoLayout(Document doc, string layout, out string mensagem)
    {
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        KeyMapConfig ef = cfg.Efetivo(layout);
        if (string.Equals(layout, "Model", StringComparison.OrdinalIgnoreCase))
        {
            mensagem = "Abra o layout com o mapa-chave editado.";
            return null;
        }
        using DocumentLock _ = doc.LockDocument();
        using Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        Extents3d? ext = bt.Has(Bloco) ? Extensao(tr, bt[Bloco], cfg) : null;
        if (ext is null)
        {
            mensagem = "Ainda nao ha mapa-chave neste desenho.";
            return null;
        }
        ObjectId blocoId = bt[Bloco];
        List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas = Folhas(tr, db, ext.Value);
        int i = folhas.FindIndex(f => f.Nome.Equals(layout, StringComparison.OrdinalIgnoreCase));
        if (i < 0)
        {
            mensagem = $"Layout \"{layout}\" nao encontrado.";
            return null;
        }
        var btr = (BlockTableRecord)tr.GetObject(folhas[i].Btr, OpenMode.ForRead);
        BlockReference? baseRef = null, norte = null;
        MText? titulo = null;
        var rotulos = new List<(string Folha, MText Texto)>();
        foreach (ObjectId id in btr)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not Entity en || en is Viewport)
                continue;
            using (ResultBuffer? rb = en.GetXDataForApplication(App))
            {
                if (rb is null || EhPrevia(rb))
                    continue;
            }
            string? tag = TagDe(en);
            if (en is BlockReference b && b.BlockTableRecord == blocoId)
                baseRef ??= b;
            else if (tag == TagNorte && en is BlockReference bn)
                norte ??= bn;
            else if (tag == TagTitulo && en is MText mt)
                titulo ??= mt;
            else if (tag is not null && tag.StartsWith(TagFolha, StringComparison.Ordinal) && en is MText mf)
                rotulos.Add((tag.Substring(TagFolha.Length), mf));
        }
        if (baseRef is null)
        {
            mensagem = $"O layout \"{layout}\" nao tem o mapa-chave (abra o layout com o mapa editado).";
            return null;
        }
        double s = Math.Abs(baseRef.ScaleFactors.X);
        if (s < 1e-12)
        {
            mensagem = "A base do mapa-chave deste layout esta com escala zero.";
            return null;
        }

        var a = new AjustesDoLayout { Rotacao = baseRef.Rotation * 180.0 / Math.PI };
        Matrix3d paraModel = baseRef.BlockTransform.Inverse();
        (Point2d Min, Point2d Max) cx = DetectarMovimento(tr, btr, blocoId) ?? LugarDe(cfg, layout) ?? CaixaGeral(cfg);
        // Encaixe igual ao da base como esta no papel (Model -> papel pela insercao dela).
        var enc = new Encaixe(cx.Min, cx.Max, s, new Point2d(baseRef.Position.X, baseRef.Position.Y), Point2d.Origin) { Ang = baseRef.Rotation, Titulo = ef.Titulo };
        Point2d[]? rec = Recorte(ef, enc);

        var fatores = new List<double>();
        foreach ((string nome, MText mt) in rotulos)
        {
            int k = folhas.FindIndex(f => f.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase));
            if (k < 0 || folhas[k].Regioes.Count == 0)
                continue;
            Point3d q = mt.Location.TransformBy(paraModel);
            var noModel = new Point2d(q.X, q.Y);
            Point2d[]? reg = RegiaoDoRotulo(folhas[k].Regioes, rec);
            if (reg is null)
            {
                a.Movidos[nome] = noModel;
                continue;
            }
            var geo = GeometriaRotulo(reg, ef.Rotulo == 2);
            Point2d pos = geo.Item1;
            double alt = geo.Item3;
            if (alt > 1e-12 && mt.TextHeight > 1e-12)
                fatores.Add(mt.TextHeight / (alt * s));
            // Giro: o do texto no papel menos o da base = angulo no Model; compara com o automatico.
            double giro = mt.Rotation - baseRef.Rotation;
            if (Math.Abs(Math.IEEERemainder(giro - geo.Item2, 2 * Math.PI)) > 0.5 * Math.PI / 180.0)
                a.Girados[nome] = Math.IEEERemainder(giro, 2 * Math.PI);
            else
                a.GiroPadrao.Add(nome);
            if (noModel.GetDistanceTo(pos) > alt * 0.3)
                a.Movidos[nome] = noModel;
            else
                a.NoPadrao.Add(nome);
        }
        if (fatores.Count > 0)
        {
            fatores.Sort();
            double med = fatores[fatores.Count / 2];
            a.FatorTexto = Math.Round(Math.Clamp(med, 0.1, 20), 2);
        }
        double bw = Math.Abs(cx.Max.X - cx.Min.X), bh = Math.Abs(cx.Max.Y - cx.Min.Y);
        double x0 = Math.Min(cx.Min.X, cx.Max.X), y0 = Math.Min(cx.Min.Y, cx.Max.Y);
        Point2d Fracao(Point3d p) => new(Math.Clamp((p.X - x0) / Math.Max(1e-9, bw), 0, 1), Math.Clamp((p.Y - y0) / Math.Max(1e-9, bh), 0, 1));
        if (titulo is not null)
            a.Titulo = Fracao(titulo.Location);
        if (norte is not null)
            a.Norte = Fracao(norte.Position);
        if (rotulos.Count > 0)
            a.EspTexto = (int)rotulos.GroupBy(r => r.Texto.LineWeight).OrderByDescending(g => g.Count()).First().Key;
        if (titulo is not null)
            a.EspTitulo = (int)titulo.LineWeight;
        if (norte is not null)
            a.EspNorte = (int)norte.LineWeight;
        tr.Commit();

        mensagem = $"Lido de \"{layout}\": {rotulos.Count} numero(s) de folha ({a.Movidos.Count} fora da posicao automatica, {a.Girados.Count} girado(s))" +
                   (a.FatorTexto is double ft ? $", altura x{ft:0.##}" : "") +
                   (a.EspTexto is int le ? $", lineweight {NomeEspessura(le)}" : "") +
                   (titulo is not null ? $", titulo ({NomeEspessura(a.EspTitulo ?? -1)})" : "") +
                   (norte is not null ? $", north arrow ({NomeEspessura(a.EspNorte ?? -1)})" : "") +
                   $", rotacao {Math.IEEERemainder(a.Rotacao, 360):0.##} graus." +
                   (ef.Molde.Length > 0 ? " Este layout usa mapa copiado (molde): os numeros dele nao mudam." : "");
        return a;
    }

    /// <summary>
    /// Layout do mapa-chave a que pertence o objeto clicado (qualquer parte do mapa: base, numero,
    /// titulo, north arrow, contorno). null = nao e parte de um mapa-chave numa prancha.
    /// </summary>
    internal static string? LayoutDoMapa(Document doc, ObjectId id, out string mensagem)
    {
        Database db = doc.Database;
        using DocumentLock trava = doc.LockDocument();
        using Transaction tr = db.TransactionManager.StartTransaction();
        if (tr.GetObject(id, OpenMode.ForRead) is not Entity en)
        {
            mensagem = "Objeto invalido.";
            return null;
        }
        bool doMapa;
        using (ResultBuffer? rb = en.GetXDataForApplication(App))
            doMapa = rb is not null && !EhPrevia(rb);
        if (!doMapa && en is BlockReference br)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            doMapa = bt.Has(Bloco) && br.BlockTableRecord == bt[Bloco];
        }
        if (!doMapa)
        {
            mensagem = "Isso nao e parte de um mapa-chave. Clique o mapa-chave de uma prancha.";
            return null;
        }
        var dono = (BlockTableRecord)tr.GetObject(en.OwnerId, OpenMode.ForRead);
        if (!dono.IsLayout || dono.LayoutId.IsNull)
        {
            mensagem = "O mapa-chave clicado nao esta numa prancha.";
            return null;
        }
        string nome = ((Layout)tr.GetObject(dono.LayoutId, OpenMode.ForRead)).LayoutName;
        tr.Commit();
        if (string.Equals(nome, "Model", StringComparison.OrdinalIgnoreCase))
        {
            mensagem = "O mapa-chave clicado esta no Model; clique o de uma prancha.";
            return null;
        }
        mensagem = "";
        return nome;
    }

    /// <summary>Guarda (ou troca) um estilo salvo com nome, no desenho.</summary>
    public static void SalvarPreset(Document doc, string nome, KeyMapEstilo estilo)
    {
        KeyMapConfig cfg = Ler(doc.Database);
        KeyMapEstilo salvo = estilo.Copia();
        salvo.Nome = nome;
        cfg.Presets[nome] = salvo;
        Gravar(doc, cfg);
    }

    public static bool ExcluirPreset(Document doc, string nome)
    {
        KeyMapConfig cfg = Ler(doc.Database);
        if (!cfg.Presets.Remove(nome))
            return false;
        Gravar(doc, cfg);
        return true;
    }

    /// <summary>Apaga o mapa dos layouts dados e deixa-os fora das proximas atualizacoes.</summary>
    public static OpResult RemoverDe(Document doc, IEnumerable<string> layouts)
    {
        var tirar = new HashSet<string>(layouts, StringComparer.OrdinalIgnoreCase);
        if (tirar.Count == 0)
            return new OpResult(0, 0, "Marque os layouts de onde tirar o mapa-chave.") { Mudou = false };
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        int n = 0;
        using (doc.LockDocument())
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dic)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (lay.ModelType || !tirar.Contains(lay.LayoutName))
                    continue;
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForWrite);
                int k = Limpar(tr, btr, incluirPrevias: true);
                Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: removido de {lay.LayoutName} ({k} objeto(s)).");
                n += k;
            }
            tr.Commit();
        }
        foreach (string l in tirar)
        {
            cfg.Fora.Add(l);
            cfg.Extras.Remove(l);
        }
        Gravar(doc, cfg);
        AvisarMudanca();
        return new OpResult(n, 0, $"Mapa-chave tirado de {tirar.Count} layout(s) ({n} objeto(s)); eles ficam sem mapa ate voce aplicar neles de novo.");
    }

    /// <summary>Lugar do mapa que vale hoje para o layout: o proprio dele ou o geral.</summary>
    public static (Point2d Min, Point2d Max)? LugarDe(KeyMapConfig cfg, string layout)
    {
        if (cfg.Caixas.TryGetValue(layout, out (Point2d Min, Point2d Max) cx))
            return cx;
        if (cfg.CaixaMin is Point2d mn && cfg.CaixaMax is Point2d mx)
            return (mn, mx);
        return null;
    }

    /// <summary>Marca, no XData da base, de onde ela foi desenhada (posicao, escala e caixa).</summary>
    private const string TagLugar = "lugar";

    /// <summary>
    /// A base do mapa (bloco, nao previa) saiu de onde o plugin a desenhou? Entao o usuario deu
    /// MOVE/SCALE nela (ou no grupo): devolve a caixa equivalente, senao null. A comparacao e com
    /// a posicao/escala gravadas na propria base quando foi desenhada, e nao com a caixa nova da
    /// configuracao: assim, trocar o lugar pelo painel nao e confundido com mover a mao. Base sem
    /// essa marca (mapa de versao anterior) conta como nao movida.
    /// </summary>
    private static (Point2d Min, Point2d Max)? DetectarMovimento(Transaction tr, BlockTableRecord btr, ObjectId blocoId)
    {
        foreach (ObjectId id in btr)
        {
            if (id.ObjectClass.DxfName != "INSERT" || tr.GetObject(id, OpenMode.ForRead) is not BlockReference br || br.BlockTableRecord != blocoId)
                continue;
            using ResultBuffer? rb = br.GetXDataForApplication(App);
            if (rb is null || EhPrevia(rb))
                continue;
            TypedValue[] v = rb.AsArray();
            int j = Array.FindIndex(v, x => x.Value is string t && t == TagLugar);
            if (j < 0 || j + 7 >= v.Length)
                return null;
            double[] n = new double[7];
            for (int q = 0; q < 7; q++)
            {
                if (v[j + 1 + q].Value is not double d)
                    return null;
                n[q] = d;
            }
            double sVelho = n[2], sNovo = Math.Abs(br.ScaleFactors.X);
            var posVelha = new Point2d(n[0], n[1]);
            var pos = new Point2d(br.Position.X, br.Position.Y);
            if (sVelho <= 0 || sNovo <= 0)
                return null;
            double tol = Math.Max(1e-4, 1e-6 * (Math.Abs(n[5] - n[3]) + Math.Abs(n[6] - n[4])));
            if (pos.GetDistanceTo(posVelha) <= tol && Math.Abs(sNovo - sVelho) <= 1e-6 * sVelho)
                return null;
            // A caixa acompanha a base: mesmo deslocamento e mesma escala.
            double k = sNovo / sVelho;
            var a = new Point2d(pos.X + (n[3] - posVelha.X) * k, pos.Y + (n[4] - posVelha.Y) * k);
            var b = new Point2d(pos.X + (n[5] - posVelha.X) * k, pos.Y + (n[6] - posVelha.Y) * k);
            return (new Point2d(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), new Point2d(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
        }
        return null;
    }

    /// <summary>
    /// Insere o mapa-chave so no layout dado, na caixa clicada: a caixa fica guardada para essa
    /// prancha, ela entra na lista de pranchas escolhidas (as que ja tinham mapa continuam) e o
    /// mapa e refeito. Vale tambem para prancha sem viewport (capa, indice): recebe o mapa inteiro
    /// sem destaque. Se ainda nao havia caixa geral, esta passa a ser a geral.
    /// </summary>
    public static OpResult InserirEm(Document doc, string layout, Point2d c0, Point2d c1)
    {
        if (Math.Abs(c1.X - c0.X) < 1e-6 || Math.Abs(c1.Y - c0.Y) < 1e-6)
            return new OpResult(0, 1, "A caixa do mapa-chave precisa ter largura e altura.");
        KeyMapConfig cfg = Ler(doc.Database);
        if (cfg.Base.Count(i => !i.IsNull && !i.IsErased) == 0)
            return new OpResult(0, 0, "Escolha primeiro os objetos da base no Model (Escolher base).");
        var caixa = (new Point2d(Math.Min(c0.X, c1.X), Math.Min(c0.Y, c1.Y)), new Point2d(Math.Max(c0.X, c1.X), Math.Max(c0.Y, c1.Y)));
        cfg.Caixas[layout] = caixa;
        if (!cfg.TemCaixa)
        {
            cfg.CaixaMin = caixa.Item1;
            cfg.CaixaMax = caixa.Item2;
        }
        cfg.Fora.Remove(layout);
        cfg.Extras.Add(layout);
        Gravar(doc, cfg);
        OpResult r = Gerar(doc, false);
        return r with { Mensagem = $"Mapa-chave de {layout} no lugar clicado (guardado so para essa prancha). " + r.Mensagem };
    }

    /// <summary>Layouts dados voltam a usar a caixa geral e o mapa e refeito.</summary>
    public static OpResult PosicaoPadrao(Document doc, IEnumerable<string> layouts)
    {
        KeyMapConfig cfg = Ler(doc.Database);
        int n = 0;
        foreach (string l in layouts)
            if (cfg.Caixas.Remove(l))
                n++;
        if (n == 0)
            return new OpResult(0, 0, "Esses layouts ja usam a posicao geral do mapa-chave.") { Mudou = false };
        Gravar(doc, cfg);
        OpResult r = Gerar(doc, false);
        return r with { Mensagem = $"{n} layout(s) de volta a posicao geral do mapa-chave. " + r.Mensagem };
    }

    /// <summary>Layers, regapp, bloco da base e extensao dela.</summary>
    private static (ObjectId Bloco, Extents3d? Ext, DBDictionary Dic) Preparar(Transaction tr, Database db, KeyMapConfig cfg, bool reconstruirBase)
    {
        GarantirApp(tr, db);
        foreach (string l in new[] { LayerBase, LayerFolhas, LayerTexto, LayerDestaque, LayerNorte })
            GarantirLayer(tr, db, l, l == LayerDestaque ? cfg.CorDestaque : l == LayerTexto || l == LayerNorte ? (short)7 : (short)8);
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        ObjectId blocoId = bt.Has(Bloco) ? bt[Bloco] : ObjectId.Null;
        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        // O bloco da base ja vai cortado (mascara/lugar): refaz sozinho quando o corte muda.
        bool refazer = blocoId.IsNull || reconstruirBase;
        if (!refazer)
        {
            (Extents3d Ext, string Sig)? info = InfoBloco(tr, blocoId);
            Extents3d? extAtual = Extensao(tr, blocoId, cfg);
            refazer = info is null || extAtual is null || info.Value.Sig != Assinatura(cfg, extAtual.Value);
        }
        if (refazer)
            blocoId = MontarBloco(tr, db, cfg);
        return (blocoId, Extensao(tr, blocoId, cfg), dic);
    }

    /// <summary>Desenha o mapa-chave de uma folha no layout dela, na caixa dada. Retorna as areas da folha.</summary>
    /// <summary>Algum ponto do objeto (extensao, vertices de polilinha, lacos de hachura), levado por
    /// <paramref name="m"/>, cai fora da caixa?</summary>
    private static bool ForaDe(Entity e, Matrix3d m, double x0, double y0, double x1, double y1)
    {
        foreach (Point3d p0 in PontosDe(e))
        {
            Point3d p = p0.TransformBy(m);
            if (double.IsNaN(p.X) || double.IsNaN(p.Y) || p.X < x0 || p.Y < y0 || p.X > x1 || p.Y > y1)
                return true;
        }
        return false;
    }

    private static IEnumerable<Point3d> PontosDe(Entity e)
    {
        Extents3d x = e.GeometricExtents;
        yield return x.MinPoint;
        yield return x.MaxPoint;
        if (e is Polyline pl)
        {
            for (int i = 0; i < pl.NumberOfVertices; i++)
                yield return pl.GetPoint3dAt(i);
        }
        else if (e is Hatch h)
        {
            for (int i = 0; i < h.NumberOfLoops; i++)
            {
                HatchLoop lp = h.GetLoopAt(i);
                if (lp.IsPolyline)
                {
                    foreach (BulgeVertex v in lp.Polyline)
                        yield return new Point3d(v.Vertex.X, v.Vertex.Y, h.Elevation);
                }
                else
                {
                    foreach (Curve2d c in lp.Curves)
                    {
                        yield return new Point3d(c.StartPoint.X, c.StartPoint.Y, h.Elevation);
                        yield return new Point3d(c.EndPoint.X, c.EndPoint.Y, h.Elevation);
                    }
                }
            }
        }
    }

    /// <summary>Apaga do bloco da base o que, no papel (pela transformacao da referencia), cai fora da caixa.
    /// Registra no log o tipo e a layer do que tirou, para achar a origem.</summary>
    private static int TirarLongeDaBase(Transaction tr, BlockReference br, double x0, double y0, double x1, double y1)
    {
        var def = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
        Matrix3d m = br.BlockTransform;
        var tipos = new Dictionary<string, int>();
        int n = 0;
        foreach (ObjectId id in def)
        {
            if (id.IsErased)
                continue;
            try
            {
                if (tr.GetObject(id, OpenMode.ForRead, false, true) is not Entity e)
                    continue;
                bool fora;
                try
                {
                    fora = ForaDe(e, m, x0, y0, x1, y1);
                }
                catch (System.Exception)
                {
                    fora = true;
                }
                if (!fora)
                    continue;
                string k = e.GetType().Name + " (" + e.Layer + ")";
                tipos[k] = tipos.TryGetValue(k, out int q) ? q + 1 : 1;
                ((Entity)tr.GetObject(id, OpenMode.ForWrite, false, true)).Erase();
                n++;
            }
            catch (System.Exception)
            {
            }
        }
        if (n > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", "Mapa-chave: tirados do bloco da base por ficarem longe: " +
                string.Join(", ", tipos.OrderByDescending(t => t.Value).Take(8).Select(t => $"{t.Value}x {t.Key}")));
        return n;
    }

    private static int Desenhar(Transaction tr, DBDictionary dic, BlockTableRecord btr,
        (string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes) folha,
        List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas,
        KeyMapConfig cfg, ObjectId blocoId, Encaixe enc, bool previa)
    {
        cfg = cfg.Efetivo(folha.Nome); // aparencia propria do layout, se tiver
        var criados = new ObjectIdCollection();
        void Add(Entity e, string? tag = null)
        {
            if (cfg.EspFolhas >= 0 && e is Curve && string.Equals(e.Layer, LayerFolhas, StringComparison.OrdinalIgnoreCase))
                e.LineWeight = (LineWeight)cfg.EspFolhas;
            Adicionar(tr, btr, e, previa, tag);
            criados.Add(e.ObjectId);
        }
        double s = enc.S, bw = enc.Bw, bh = enc.Bh;
        Point2d c0 = enc.C0, c1 = enc.C1, centroCaixa = enc.CentroCaixa;
        Point2d Papel(Point2d p) => enc.Papel(p);

        // Base. Leva no XData de onde foi desenhada (posicao, escala, caixa), para o plugin saber
        // depois se foi movida/escalada a mao (os valores 1040 nao mudam com MOVE/SCALE).
        Point2d origemPapel = Papel(Point2d.Origin);
        var baseRef = new BlockReference(new Point3d(origemPapel.X, origemPapel.Y, 0), blocoId)
        {
            ScaleFactors = new Scale3d(s),
            Rotation = enc.Ang,
            Layer = LayerBase
        };
        if (cfg.EspBase >= 0)
            baseRef.LineWeight = (LineWeight)cfg.EspBase;
        Add(baseRef);
        baseRef.XData = new ResultBuffer(
            new TypedValue((int)DxfCode.ExtendedDataRegAppName, App),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, previa ? MarcaPrevia : "mapa"),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, TagLugar),
            new TypedValue((int)DxfCode.ExtendedDataReal, baseRef.Position.X),
            new TypedValue((int)DxfCode.ExtendedDataReal, baseRef.Position.Y),
            new TypedValue((int)DxfCode.ExtendedDataReal, s),
            new TypedValue((int)DxfCode.ExtendedDataReal, Math.Min(c0.X, c1.X)),
            new TypedValue((int)DxfCode.ExtendedDataReal, Math.Min(c0.Y, c1.Y)),
            new TypedValue((int)DxfCode.ExtendedDataReal, Math.Max(c0.X, c1.X)),
            new TypedValue((int)DxfCode.ExtendedDataReal, Math.Max(c0.Y, c1.Y)));

        // Contorno e rotulo de todas as folhas (rotulo como na LISP: MTEXT acima da aresta
        // superior da viewport, centralizado e girado com a folha).
        int totalFolhas = cfg.TotalManual > 0 ? cfg.TotalManual : folhas.Count(f => f.Regioes.Count > 0);

        // Estilo copiado de um mapa editado a mao: contornos, textos e titulo vem do molde, como
        // foram deixados (o que foi apagado nao volta). So o numero das folhas e atualizado.
        BlockTableRecord? molde = null;
        if (cfg.Molde.Length > 0)
        {
            var btM = (BlockTable)tr.GetObject(btr.Database.BlockTableId, OpenMode.ForRead);
            if (btM.Has(cfg.Molde))
                molde = (BlockTableRecord)tr.GetObject(btM[cfg.Molde], OpenMode.ForRead);
        }
        if (molde is not null)
        {
            Matrix3d paraPapel = enc.Matriz;
            foreach (ObjectId idM in molde)
            {
                if (tr.GetObject(idM, OpenMode.ForRead) is not Entity origem)
                    continue;
                try
                {
                    string? tagM = TagDe(origem);
                    var copia = (Entity)origem.Clone();
                    copia.TransformBy(paraPapel);
                    if (copia is MText mtM && tagM is not null && tagM.StartsWith(TagFolha, StringComparison.Ordinal))
                    {
                        string nomeM = tagM.Substring(TagFolha.Length);
                        int kM = folhas.FindIndex(f => f.Nome.Equals(nomeM, StringComparison.OrdinalIgnoreCase));
                        if (kM >= 0)
                            mtM.Contents = RotuloFolha(tr, dic, cfg, folhas[kM].Nome, NumeroDe(folhas, folhas[kM].Nome), totalFolhas);
                    }
                    Add(copia, tagM);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                }
            }
        }

        // O que passa da mascara/lugar e cortado tambem nas folhas (contorno, numero e destaque).
        Point2d[]? rec = Recorte(cfg, enc);
        foreach (var outra in folhas.Where(f => molde is null && f.Regioes.Count > 0))
        {
            foreach (Point2d[] reg in outra.Regioes)
            {
                if (rec is null)
                {
                    var pl = new Polyline { Layer = LayerFolhas, Closed = true };
                    for (int i = 0; i < reg.Length; i++)
                        pl.AddVertexAt(i, Papel(reg[i]), 0, 0, 0);
                    Add(pl);
                    continue;
                }
                if (rec.Length < 3)
                    continue;
                foreach (Point2d[] parte in KeyMapRecorte.Linha(reg.Append(reg[0]).ToArray(), rec))
                {
                    var pl = new Polyline { Layer = LayerFolhas };
                    for (int i = 0; i < parte.Length; i++)
                        pl.AddVertexAt(i, Papel(parte[i]), 0, 0, 0);
                    Add(pl);
                }
            }

            if (cfg.Rotulo == 3)
                continue; // sem texto nas folhas
            Point2d[]? maiorModel = RegiaoDoRotulo(outra.Regioes, rec);
            if (maiorModel is null)
            {
                Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: folha {outra.Nome} sem numero no mapa de {folha.Nome}: nenhuma viewport dela fica dentro da mascara");
                continue; // folha fora do que o mapa mostra
            }
            Point2d[] maior = maiorModel.Select(Papel).ToArray();
            (Point2d pos, double ang, double alt, double larg) = GeometriaRotulo(maior, cfg.Rotulo == 2);
            alt *= Math.Max(0.1, cfg.FatorTexto);
            if (cfg.PosTexto.TryGetValue(outra.Nome, out Point2d movido))
                pos = Papel(movido); // texto movido a mao e copiado para o estilo
            if (cfg.RotTexto.TryGetValue(outra.Nome, out double girado))
                ang = girado + enc.Ang; // texto girado a mao (guardado no Model, relativo ao giro da base)
            string texto = RotuloFolha(tr, dic, cfg, outra.Nome, NumeroDe(folhas, outra.Nome), totalFolhas);
            Add(new MText
            {
                Contents = texto,
                TextHeight = alt,
                Layer = LayerTexto,
                Attachment = AttachmentPoint.BottomCenter,
                Location = new Point3d(pos.X, pos.Y, 0),
                Rotation = ang,
                Width = Math.Max(larg, alt * 4),
                LineWeight = Espessura(cfg.EspTexto)
            }, TagFolha + outra.Nome);
        }

        // Hachura da propria folha (so se ela mostra a base): uma por regiao (viewport). Antes todas as regioes eram
        // lacos de uma hachura so, e onde duas se sobrepunham a regra par/impar abria um vazio (pedido de 21/12/2026).
        if (folha.Regioes.Count > 0 && cfg.Destaque)
        {
            bool solida = string.Equals(cfg.Padrao, "SOLID", StringComparison.OrdinalIgnoreCase);
            Point2d[] ref0 = folha.Regioes[0].Select(Papel).ToArray();
            int postas = 0;
            foreach (Point2d[] reg0 in folha.Regioes)
            {
                Point2d[] reg = reg0;
                if (rec is not null)
                {
                    if (rec.Length < 3)
                        continue;
                    if (KeyMapRecorte.Convexo(reg0))
                        reg = KeyMapRecorte.PorConvexo(rec, reg0);
                    else if (!KeyMapRecorte.Dentro(Centroide(reg0), rec))
                        continue;
                    if (reg.Length < 3)
                        continue;
                }
                var h = new Hatch { Layer = LayerDestaque };
                Add(h);
                h.SetHatchPattern(HatchPatternType.PreDefined, solida ? "SOLID" : cfg.Padrao.ToUpperInvariant());
                h.Associative = false;
                h.Color = cfg.CorDestaqueRgb >= 0
                    ? AcColor.FromRgb((byte)(cfg.CorDestaqueRgb >> 16), (byte)(cfg.CorDestaqueRgb >> 8), (byte)cfg.CorDestaqueRgb)
                    : AcColor.FromColorIndex(AcColorMethod.ByAci, cfg.CorDestaque);
                if (!solida)
                {
                    // escala e angulo da primeira regiao em todas: o padrao fica continuo entre as viewports
                    h.PatternScale = Math.Max(0.001, cfg.EscalaHachura * Math.Max(ref0[0].GetDistanceTo(ref0[1]) / 25.0, 0.05) * 0.25);
                    h.PatternAngle = AnguloMaior(ref0) + cfg.AnguloHachura * Math.PI / 180.0;
                    if (cfg.CorFundo >= 0)
                        h.BackgroundColor = AcColor.FromColorIndex(AcColorMethod.ByAci, cfg.CorFundo);
                }
                h.Transparency = new Autodesk.AutoCAD.Colors.Transparency((byte)Math.Round(255 * (1 - Math.Clamp(cfg.Transparencia, 0, 90) / 100.0)));
                var pts = new Point2dCollection(reg.Select(Papel).Append(Papel(reg[0])).ToArray());
                var bulges = new DoubleCollection(Enumerable.Repeat(0.0, pts.Count).ToArray());
                try
                {
                    h.AppendLoop(HatchLoopTypes.Default, pts, bulges);
                    h.EvaluateHatch(true);
                    postas++;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    h.Erase();
                }
            }
            if (folha.Regioes.Count > 1)
                Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: destaque da folha {folha.Nome} com {postas} hachura(s), uma por viewport");
        }

        if (molde is null && cfg.Titulo)
        {
            double tituloAlt = Math.Min(bw, bh) * 0.05;
            var titulo = new MText
            {
                Contents = previa ? "MAPA CHAVE (PREVIA)" : "MAPA CHAVE",
                TextHeight = tituloAlt,
                Layer = LayerTexto,
                Attachment = AttachmentPoint.TopCenter,
                Location = new Point3d(PosTitulo(cfg, enc).X, PosTitulo(cfg, enc).Y, 0),
                Width = Math.Min(bw * 0.62, tituloAlt * 14),
                LineWeight = Espessura(cfg.EspTitulo)
            };
            Add(titulo, TagTitulo);
            double y = titulo.Location.Y - tituloAlt * 1.45;
            Add(new Line(new Point3d(titulo.Location.X - titulo.Width / 2, y, 0), new Point3d(titulo.Location.X + titulo.Width / 2, y, 0)) { Layer = LayerTexto, LineWeight = Espessura(cfg.EspTitulo) });
        }
        if (cfg.Norte)
        {
            // Seta do norte (bloco C3D_NORTE, altura 1) no canto superior direito da caixa, girada com o mapa.
            double tam = Math.Min(bw, bh) * 0.14;
            Point2d pn = PosNorte(cfg, enc, molde is null && cfg.Titulo);
            var pos = new Point3d(pn.X, pn.Y, 0);
            var norte = new BlockReference(pos, LayoutNorte.GarantirBloco(tr, btr.Database))
            {
                ScaleFactors = new Scale3d(tam),
                Rotation = enc.Ang,
                Layer = LayerNorte, // layer propria da seta do norte (pedido de 04/12/2026)
                LineWeight = Espessura(cfg.EspNorte)
            };
            Add(norte, TagNorte);
        }
        // Garantia no papel: nada do mapa fica longe do lugar dele (senao o zoom extents da prancha foge).
        {
            double px0 = Math.Min(c0.X, c1.X), py0 = Math.Min(c0.Y, c1.Y), px1 = Math.Max(c0.X, c1.X), py1 = Math.Max(c0.Y, c1.Y);
            double folga = Math.Max(bw, bh);
            int tirados = 0;
            foreach (ObjectId id in criados.Cast<ObjectId>().ToList())
            {
                try
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    Extents3d x = e.GeometricExtents;
                    bool fora = x.MaxPoint.X < px0 - folga || x.MaxPoint.Y < py0 - folga || x.MinPoint.X > px1 + folga || x.MinPoint.Y > py1 + folga
                                || x.MinPoint.X < px0 - 20 * folga || x.MinPoint.Y < py0 - 20 * folga || x.MaxPoint.X > px1 + 20 * folga || x.MaxPoint.Y > py1 + 20 * folga;
                    if (!fora)
                        continue;
                    if (id == baseRef.ObjectId)
                    {
                        // A base em si fica; tira do bloco dela o que, ja no papel, cai longe (2.158.0).
                        int fora2 = TirarLongeDaBase(tr, baseRef, px0 - folga, py0 - folga, px1 + folga, py1 + folga);
                        Extents3d x2 = baseRef.GeometricExtents;
                        Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: a base em {folha.Nome} tinha conteudo longe do lugar do mapa ({x.MinPoint.X:0.#},{x.MinPoint.Y:0.#} a {x.MaxPoint.X:0.#},{x.MaxPoint.Y:0.#}); {fora2} objeto(s) tirados do bloco; agora {x2.MinPoint.X:0.#},{x2.MinPoint.Y:0.#} a {x2.MaxPoint.X:0.#},{x2.MaxPoint.Y:0.#}");
                        continue;
                    }
                    e.Erase();
                    criados.Remove(id);
                    tirados++;
                }
                catch (System.Exception)
                {
                }
            }
            if (tirados > 0)
                Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: {tirados} objeto(s) do mapa em {folha.Nome} tirados por ficarem longe do lugar no papel");
        }
        if (cfg.Agrupar && !previa)
            Agrupar(tr, btr, criados);
        return folha.Regioes.Count;
    }

    // ------------------------------------------------------------------
    // Dados para a janela de previa (C3DMAPACHAVE > Janela)
    // ------------------------------------------------------------------

    /// <summary>Geometria da base (sem corte) e das folhas, em coordenadas do Model, para desenhar a previa na janela.</summary>
    internal sealed class DadosPrevia
    {
        /// <summary>Linhas com a cor (0xRRGGBB; -1 = cor padrao da previa).</summary>
        /// <summary>Tp = transparencia propria do objeto (ou da layer dele) em %, 0 = opaco, como sai na prancha.</summary>
        public List<(Point2d[] Pts, int Rgb, string Layer, string Origem, int Tp)> Linhas { get; } = new();
        public List<(Point2d[] Pts, int Rgb, string Layer, string Origem, int Tp)> Areas { get; } = new();

        /// <summary>Lugar de cada layer na ordem de desenho do Model (o maior fica na frente): ordem padrao da lista.</summary>
        public Dictionary<string, long> PosLayer { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Nome, List<Point2d[]> Regioes)> Folhas { get; } = new();
        public Extents3d Ext { get; set; }
        public Point2d CaixaMin { get; set; }
        public Point2d CaixaMax { get; set; }
        public bool Titulo { get; set; }
        public string LayoutAtual { get; set; } = "";
        public double? GiroViewport { get; set; }
        public int CorredoresSemEscolha { get; set; }
        public KeyMapConfig Cfg { get; set; } = new();
    }

    /// <summary>Cor de tela (0xRRGGBB) de uma cor do AutoCAD; ByLayer usa a layer dada. -1 = sem cor definida.</summary>
    private static int Rgb(Transaction tr, AcColor? cor, ObjectId layerId)
    {
        try
        {
            if (cor is null || cor.IsByBlock)
                return -1;
            if (cor.IsByLayer)
            {
                if (layerId.IsNull)
                    return -1;
                cor = ((LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead)).Color;
            }
            var v = cor.ColorValue;
            return (v.R << 16) | (v.G << 8) | v.B;
        }
        catch (System.Exception)
        {
            return -1;
        }
    }

    /// <summary>
    /// Le a base direto do Model (sem corte e sem mexer no desenho) e as folhas. null + erro quando falta base.
    /// </summary>
    internal static DadosPrevia? LerPrevia(Document doc, out string erro)
    {
        erro = "";
        Database db = doc.Database;
        KeyMapConfig cfg = Ler(db);
        if (cfg.Base.Count(i => !i.IsNull && !i.IsErased) == 0)
        {
            erro = "Escolha primeiro a base no Model (Mapa-chave > Base no Model).";
            return null;
        }
        var d = new DadosPrevia { Cfg = cfg };
        string atual = LayoutManager.Current.CurrentLayout;
        d.LayoutAtual = atual;
        using DocumentLock _ = doc.LockDocument();
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            using Coleta col = Coletar(tr, db, cfg);
            if (col.Ext is not Extents3d ext)
            {
                erro = cfg.Base.Any(i => KeyMapCorredor.EhCorredor(tr, i)) && !cfg.CorEscolhido
                    ? "A base so tem corredor e ainda nao ha feature lines/hachuras escolhidas (Mapa-chave > Corredor no mapa)."
                    : "A base do mapa-chave ficou vazia.";
                return null;
            }
            d.Ext = ext;
            d.CorredoresSemEscolha = cfg.CorEscolhido ? 0 : cfg.Base.Count(i => KeyMapCorredor.EhCorredor(tr, i));
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            void Pos(string layer, long ord)
            {
                if (!d.PosLayer.TryGetValue(layer, out long p) || ord > p)
                    d.PosLayer[layer] = ord;
            }
            for (int di = 0; di < col.Corredores.Count; di++)
            {
                KeyMapCorredor.CorDados dc = col.Corredores[di];
                long ordC = di < col.OrdemCorredores.Count ? col.OrdemCorredores[di] : long.MinValue;
                foreach (KeyMapCorredor.CorFaixa f in dc.Faixas)
                {
                    string nomeLayer = cfg.LayersOriginais ? KeyMapCorredor.LayerDaFaixa(f) : LayerBase;
                    Pos(nomeLayer, ordC);
                    int rgb = lt.Has(nomeLayer) ? Rgb(tr, AcColor.FromColorIndex(AcColorMethod.ByLayer, 256), lt[nomeLayer]) : -1;
                    foreach (Point2d[] laco in KeyMapCorredor.Lacos(f, null))
                        if (laco.Length >= 3)
                            d.Areas.Add((Reduzir(laco, 1500), rgb, nomeLayer, "Corredor " + dc.Nome, TranspPct(tr, null, lt.Has(nomeLayer) ? lt[nomeLayer] : ObjectId.Null)));
                }
                foreach (KeyMapCorredor.CorLinha l in dc.Linhas)
                {
                    if (l.Pts.Length < 2)
                        continue;
                    string nomeLayer = KeyMapCorredor.NomeLayerLinha(lt, l, dc, cfg.LayersOriginais);
                    Pos(nomeLayer, ordC);
                    int rgb = cfg.LayersOriginais ? Rgb(tr, l.Cor, ObjectId.Null) : -1;
                    if (rgb < 0)
                        rgb = lt.Has(nomeLayer) ? Rgb(tr, AcColor.FromColorIndex(AcColorMethod.ByLayer, 256), lt[nomeLayer]) : -1;
                    d.Linhas.Add((Reduzir(l.Pts, 2000), rgb, nomeLayer, "Corredor " + dc.Nome, TranspPct(tr, null, lt.Has(nomeLayer) ? lt[nomeLayer] : ObjectId.Null)));
                }
            }
            for (int ci = 0; ci < col.Copias.Count; ci++)
            {
                Entity e = col.Copias[ci];
                string origemC = ci < col.Origens.Count ? col.Origens[ci] : "Outros";
                try
                {
                    string nomeLayer = LayerBase;
                    int rgb;
                    int tpProprio = TranspPct(tr, e, cfg.LayersOriginais ? e.LayerId : (lt.Has(LayerBase) ? lt[LayerBase] : ObjectId.Null));
                    if (cfg.LayersOriginais)
                    {
                        try { nomeLayer = e.Layer; } catch (System.Exception) { nomeLayer = "0"; }
                        rgb = Rgb(tr, e.Color, e.LayerId);
                    }
                    else
                    {
                        rgb = lt.Has(LayerBase) ? Rgb(tr, AcColor.FromColorIndex(AcColorMethod.ByLayer, 256), lt[LayerBase]) : -1;
                    }
                    Pos(nomeLayer, ci < col.OrdemCopias.Count ? col.OrdemCopias[ci] : long.MaxValue);
                    switch (e)
                    {
                        case Hatch h:
                            for (int i = 0; i < h.NumberOfLoops; i++)
                            {
                                HatchLoop loop = h.GetLoopAt(i);
                                if (!loop.IsPolyline)
                                    continue;
                                Point2d[] pts = loop.Polyline.Cast<BulgeVertex>().Select(v => v.Vertex).ToArray();
                                if (pts.Length >= 3)
                                    d.Areas.Add((Reduzir(pts, 1500), rgb, nomeLayer, origemC, tpProprio));
                            }
                            break;
                        case Curve c:
                            Point2d[] linha = Amostrar(c);
                            if (linha.Length >= 2)
                                d.Linhas.Add((Reduzir(linha, 2000), rgb, nomeLayer, origemC, tpProprio));
                            break;
                    }
                }
                catch (System.Exception)
                {
                }
            }
            foreach (var f in Folhas(tr, db, ext))
                if (f.Regioes.Count > 0)
                    d.Folhas.Add((f.Nome, f.Regioes));

            d.Titulo = cfg.Para(atual).Titulo;
            (Point2d Min, Point2d Max) cx = LugarDe(cfg, atual) ?? CaixaGeral(cfg);
            d.CaixaMin = cx.Min;
            d.CaixaMax = cx.Max;

            // Giro da maior viewport de planta do layout atual (para o botao "Igual a viewport").
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            if (!atual.Equals("Model", StringComparison.OrdinalIgnoreCase) && dic.Contains(atual)
                && tr.GetObject(dic.GetAt(atual), OpenMode.ForRead) is Autodesk.AutoCAD.DatabaseServices.Layout lay)
            {
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead);
                var maior = LayoutNorte.Viewports(tr, btr).OrderByDescending(v => v.Vp.Width * v.Vp.Height).FirstOrDefault();
                if (maior.Vp is not null)
                    d.GiroViewport = LayoutNorte.Rotacao(maior.Vp) * 180 / Math.PI;
            }
            tr.Commit();
        }
        return d;
    }

    private static Point2d[] Amostrar(Curve c)
    {
        if (c is Polyline pl)
        {
            var r = new List<Point2d>();
            int n = pl.NumberOfVertices;
            int segs = pl.Closed ? n : n - 1;
            for (int i = 0; i < segs; i++)
            {
                r.Add(pl.GetPoint2dAt(i));
                if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9)
                    for (int k = 1; k < 8; k++)
                    {
                        Point3d q = pl.GetPointAtParameter(i + k / 8.0);
                        r.Add(new Point2d(q.X, q.Y));
                    }
            }
            r.Add(pl.Closed ? pl.GetPoint2dAt(0) : pl.GetPoint2dAt(n - 1));
            return r.ToArray();
        }
        if (c is Line ln)
            return new[] { new Point2d(ln.StartPoint.X, ln.StartPoint.Y), new Point2d(ln.EndPoint.X, ln.EndPoint.Y) };
        double comp = c.GetDistanceAtParameter(c.EndParam);
        int m = Math.Clamp((int)(comp / Math.Max(1e-6, comp / 64)), 2, 64);
        var pts = new List<Point2d>();
        for (int i = 0; i <= m; i++)
        {
            Point3d q = c.GetPointAtDist(comp * i / m);
            pts.Add(new Point2d(q.X, q.Y));
        }
        return pts.ToArray();
    }

    private static Point2d[] Reduzir(Point2d[] p, int max)
    {
        if (p.Length <= max)
            return p;
        int passo = (int)Math.Ceiling(p.Length / (double)max);
        var r = new List<Point2d>();
        for (int i = 0; i < p.Length; i += passo)
            r.Add(p[i]);
        r.Add(p[^1]);
        return r.ToArray();
    }

    /// <summary>Apaga o mapa-chave de todos os layouts (a configuracao fica guardada).</summary>
    public static OpResult Remover(Document doc)
    {
        int n = 0;
        using DocumentLock _ = doc.LockDocument();
        Database db = doc.Database;
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry e in dic)
            {
                var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
                if (lay.ModelType)
                    continue;
                var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForWrite);
                n += Limpar(tr, btr, incluirPrevias: true);
            }
            tr.Commit();
        }

        KeyMapConfig cfg = Ler(db);
        if (cfg.Automatico)
        {
            cfg.Automatico = false;
            Gravar(doc, cfg);
        }
        AvisarMudanca();
        return new OpResult(n, 0, $"Mapa-chave removido ({n} objeto(s)). Atualizacao automatica desligada.");
    }

    /// <summary>Layouts, area(s) de folha sobre a base e se ja tem mapa (lista do painel).</summary>
    public static List<KeyMapSheet> Resumo(Database db)
    {
        var lista = new List<KeyMapSheet>();
        KeyMapConfig cfgR = Ler(db);
        using Transaction tr = db.TransactionManager.StartTransaction();
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        Extents3d? ext = bt.Has(Bloco) ? Extensao(tr, bt[Bloco], cfgR) : null;
        foreach (var f in Folhas(tr, db, ext))
        {
            var btr = (BlockTableRecord)tr.GetObject(f.Btr, OpenMode.ForRead);
            bool tem = false;
            foreach (ObjectId id in btr)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity en)
                    continue;
                using ResultBuffer? rb = en.GetXDataForApplication(App);
                if (rb is not null || en.Layer.StartsWith(PrefixoLayer, StringComparison.OrdinalIgnoreCase))
                {
                    tem = true;
                    break;
                }
            }
            lista.Add(new KeyMapSheet(f.Nome, f.Ordem, f.Regioes.Count, tem));
        }
        tr.Commit();
        return lista;
    }

    // ------------------------------------------------------------------
    // Base (bloco)
    // ------------------------------------------------------------------

    /// <summary>
    /// Mascara: recorte (XCLIP) da referencia da base pelo contorno guardado. O contorno esta em
    /// coordenadas do Model, que sao as coordenadas de dentro do bloco da base.
    /// </summary>
    private static void Recortar(Transaction tr, BlockReference br, List<Point2d> mascara)
    {
        try
        {
            var pts = new Point2dCollection();
            foreach (Point2d p in mascara)
                pts.Add(p);
            if (pts.Count > 3 && pts[0].GetDistanceTo(pts[pts.Count - 1]) < 1e-6)
                pts.RemoveAt(pts.Count - 1);
            var filtro = new Autodesk.AutoCAD.DatabaseServices.Filters.SpatialFilter
            {
                Definition = new Autodesk.AutoCAD.DatabaseServices.Filters.SpatialFilterDefinition(pts, Vector3d.ZAxis, 0.0, 0.0, 0.0, true)
            };
            if (br.ExtensionDictionary.IsNull)
                br.CreateExtensionDictionary();
            var ext = (DBDictionary)tr.GetObject(br.ExtensionDictionary, OpenMode.ForWrite);
            DBDictionary filtros;
            if (ext.Contains("ACAD_FILTER"))
            {
                filtros = (DBDictionary)tr.GetObject(ext.GetAt("ACAD_FILTER"), OpenMode.ForWrite);
            }
            else
            {
                filtros = new DBDictionary();
                ext.SetAt("ACAD_FILTER", filtros);
                tr.AddNewlyCreatedDBObject(filtros, true);
            }
            if (filtros.Contains("SPATIAL"))
                tr.GetObject(filtros.GetAt("SPATIAL"), OpenMode.ForWrite).Erase();
            filtros.SetAt("SPATIAL", filtro);
            tr.AddNewlyCreatedDBObject(filtro, true);
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Erro("Layouts", "Mapa-chave: falha ao aplicar a mascara (recorte da base)", ex);
        }
    }

    /// <summary>A borda do recorte (mascara) nao aparece nem plota: XCLIPFRAME = 0 no desenho.</summary>
    private static void EsconderBordaMascara(Document doc, KeyMapConfig cfg)
    {
        if (!cfg.TemMascara || doc != AcApp.DocumentManager.MdiActiveDocument)
            return;
        try
        {
            if (Convert.ToInt16(AcApp.GetSystemVariable("XCLIPFRAME")) != 0)
                AcApp.SetSystemVariable("XCLIPFRAME", 0);
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", "Mapa-chave: XCLIPFRAME nao ajustado (" + ex.Message + ")");
        }
    }

    /// <summary>Lineweight para o log/janela: ByLayer, ByBlock, Default ou "0.35 mm".</summary>
    internal static string NomeEspessura(int v) => v switch
    {
        -1 => "ByLayer",
        -2 => "ByBlock",
        -3 => "Default",
        _ => (v / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " mm"
    };

    /// <summary>Lineweight guardado (Override/Copiar de um mapa-chave) ou ByLayer, como o plugin sempre desenhou.</summary>
    private static LineWeight Espessura(int? v) =>
        v is int lw && Enum.IsDefined(typeof(LineWeight), lw) ? (LineWeight)lw : LineWeight.ByLayer;

    /// <summary>
    /// Transparencia (%) com que o objeto sai na prancha: a dele (By alpha) ou, se ByLayer (ou sem objeto),
    /// a da layer. ByBlock e o resto = 0 (opaco). Serve para a previa mostrar o mesmo que a prancha.
    /// </summary>
    private static int TranspPct(Transaction tr, Entity? e, ObjectId layerId)
    {
        try
        {
            Autodesk.AutoCAD.Colors.Transparency? t = e?.Transparency;
            if (t is { IsByAlpha: true } ta)
                return Math.Clamp((int)Math.Round((1 - ta.Alpha / 255.0) * 100), 0, 90);
            if ((t is null || t.Value.IsByLayer) && !layerId.IsNull && layerId.IsValid
                && tr.GetObject(layerId, OpenMode.ForRead) is LayerTableRecord ly && ly.Transparency.IsByAlpha)
                return Math.Clamp((int)Math.Round((1 - ly.Transparency.Alpha / 255.0) * 100), 0, 90);
        }
        catch (System.Exception)
        {
        }
        return 0;
    }

    /// <summary>Nome do objeto da base para agrupar a lista de layers da janela (bloco/xref pelo nome).</summary>
    private static string NomeOrigem(Transaction tr, Entity ent)
    {
        try
        {
            if (ent is BlockReference br)
            {
                ObjectId bid = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                var b = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                return (b.IsFromExternalReference ? "Xref " : "Bloco ") + b.Name;
            }
            string tipo = ent.GetType().Name;
            if (ent.GetType().GetProperty("Name")?.GetValue(ent) is string nome && nome.Length > 0)
                return tipo + " " + nome;
            return tipo + " (" + ent.Layer + ")";
        }
        catch (System.Exception)
        {
            return "Outros";
        }
    }

    /// <summary>
    /// Aparencia da vista que a base copia: layers desligadas/congeladas (e congeladas na viewport) ficam
    /// de fora; cor, linetype, espessura e transparencia trocadas so na viewport passam para o objeto.
    /// </summary>
    internal sealed class Vista
    {
        private readonly Transaction _tr;
        private readonly Viewport? _vp;
        private readonly Dictionary<ObjectId, (bool Visivel, LayerViewportProperties? Ov)> _cache = new();
        public string Nome { get; } = "Model";

        public Vista(Transaction tr, Database db, string handle)
        {
            _tr = tr;
            if (string.IsNullOrEmpty(handle))
                return;
            try
            {
                if (db.TryGetObjectId(new Handle(Convert.ToInt64(handle, 16)), out ObjectId id) && !id.IsErased
                    && tr.GetObject(id, OpenMode.ForRead) is Viewport vp)
                {
                    _vp = vp;
                    string lay = "";
                    try
                    {
                        if (tr.GetObject(vp.OwnerId, OpenMode.ForRead) is BlockTableRecord b && b.IsLayout
                            && tr.GetObject(b.LayoutId, OpenMode.ForRead) is Autodesk.AutoCAD.DatabaseServices.Layout l)
                            lay = l.LayoutName;
                    }
                    catch (System.Exception)
                    {
                    }
                    Nome = "viewport " + handle + (lay.Length > 0 ? " em " + lay : "");
                }
                else
                {
                    Nome = "Model (viewport " + handle + " nao existe mais)";
                }
            }
            catch (System.Exception)
            {
            }
        }

        /// <summary>false = nao aparece na vista. true = entra (ja com os overrides da viewport).</summary>
        public bool Aplicar(Entity e)
        {
            ObjectId lid;
            try { lid = e.LayerId; } catch (System.Exception) { return true; }
            if (lid.IsNull)
                return true;
            if (!_cache.TryGetValue(lid, out (bool Visivel, LayerViewportProperties? Ov) info))
            {
                info = (true, null);
                try
                {
                    var ltr = (LayerTableRecord)_tr.GetObject(lid, OpenMode.ForRead);
                    info.Visivel = !ltr.IsOff && !ltr.IsFrozen;
                    if (info.Visivel && _vp is not null)
                    {
                        if (_vp.IsLayerFrozenInViewport(lid))
                            info.Visivel = false;
                        else if (ltr.HasOverrides)
                        {
                            // HasOverrides e propriedade (algum VP tem override); o deste VP vem em try/catch
                            try { info.Ov = ltr.GetViewportOverrides(_vp.ObjectId); }
                            catch (System.Exception) { }
                        }
                    }
                }
                catch (System.Exception)
                {
                }
                _cache[lid] = info;
            }
            if (!info.Visivel)
                return false;
            if (info.Ov is LayerViewportProperties ov)
            {
                try
                {
                    if (ov.IsColorOverridden && e.Color.IsByLayer)
                        e.Color = ov.Color;
                    if (ov.IsLinetypeOverridden && e.Linetype.Equals("ByLayer", StringComparison.OrdinalIgnoreCase))
                        e.LinetypeId = ov.LinetypeObjectId;
                    if (ov.IsLineWeightOverridden && e.LineWeight == LineWeight.ByLayer)
                        e.LineWeight = ov.LineWeight;
                    if (ov.IsTransparencyOverridden && e.Transparency.IsByLayer)
                        e.Transparency = ov.Transparency;
                }
                catch (System.Exception)
                {
                }
            }
            return true;
        }
    }

    /// <summary>O que entra na base, lido do Model e ainda sem corte (para o bloco e para a previa da janela).</summary>
    internal sealed class Coleta : IDisposable
    {
        public List<KeyMapCorredor.CorDados> Corredores { get; } = new();
        public List<Entity> Copias { get; } = new();

        /// <summary>De qual objeto da base veio cada copia (mesma ordem de Copias): nome do bloco/xref ou tipo e layer.</summary>
        public List<string> Origens { get; } = new();
        /// <summary>Posicao na ordem de desenho (draw order) do desenho, paralela a Copias e a Corredores.</summary>
        public List<long> OrdemCopias { get; } = new();
        public List<long> OrdemCorredores { get; } = new();
        public Extents3d? Ext { get; set; }

        public void Dispose()
        {
            foreach (Entity e in Copias)
                if (e.ObjectId.IsNull)
                    e.Dispose();
            Copias.Clear();
        }
    }

    /// <summary>
    /// Le os objetos da base: corredores pelos codes escolhidos (nunca explodidos) e copias simplificadas
    /// do resto. As copias ainda nao estao no desenho. Ext = extensao sem corte (ou a da mascara).
    /// </summary>
    internal static Coleta Coletar(Transaction tr, Database db, KeyMapConfig cfg)
    {
        var col = new Coleta();
        var vista = new Vista(tr, db, cfg.VistaVp);
        int ocultos = 0;
        Extents3d? ext = null;
        void Soma(Point3d p)
        {
            if (ext is Extents3d a)
            {
                a.AddPoint(p);
                ext = a;
            }
            else
            {
                ext = new Extents3d(p, p);
            }
        }
        // Ordem de desenho (o que fica por cima) igual a do desenho: posicao de cada objeto da base na
        // draw order do espaco dele (Model). Dentro de xref/bloco vale a ordem das pecas.
        var ordens = new Dictionary<ObjectId, Dictionary<ObjectId, int>>();
        long Posicao(Entity e)
        {
            try
            {
                if (!ordens.TryGetValue(e.BlockId, out Dictionary<ObjectId, int>? mapa))
                {
                    mapa = new Dictionary<ObjectId, int>();
                    var dono = (BlockTableRecord)tr.GetObject(e.BlockId, OpenMode.ForRead);
                    var dot = (DrawOrderTable)tr.GetObject(dono.DrawOrderTableId, OpenMode.ForRead);
                    int k = 0;
                    foreach (ObjectId oid in dot.GetFullDrawOrder(0))
                        mapa[oid] = k++;
                    ordens[e.BlockId] = mapa;
                }
                return mapa.TryGetValue(e.ObjectId, out int pos) ? pos : int.MaxValue / 2;
            }
            catch (System.Exception)
            {
                return int.MaxValue / 2;
            }
        }
        foreach (ObjectId id in cfg.Base)
        {
            if (id.IsNull || id.IsErased || !id.IsValid)
                continue;
            Entity? ent;
            try
            {
                ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                continue;
            }
            if (ent is null)
                continue;
            if (ent is CivilDb.Corridor cor)
            {
                // Corredor nunca e explodido: o Explode do Civil devolve milhares de linhas com layer e
                // linetype de outro banco de dados (o AUDIT acusa eWrongDatabase). Sem escolha de codes,
                // fica de fora do mapa ate o usuario escolher (Corredor no mapa).
                KeyMapCorredor.CorDados? dc = KeyMapCorredor.Coletar(tr, db, cor, cfg);
                if (dc is null)
                    Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: corredor {cor.Name} fora da base (escolha as feature lines/hachuras em Corredor no mapa)");
                else
                {
                    col.Corredores.Add(dc);
                    col.OrdemCorredores.Add(Posicao(ent) * 1_000_000L);
                }
                continue;
            }
            string origem = NomeOrigem(tr, ent);
            long posBase = Posicao(ent) * 1_000_000L;
            int sub = 0;
            foreach (Entity copia in Simplificar(ent, 0, clonar: true, db, ent.LayerId, ent.Color))
            {
                // Igual a vista escolhida: o que nao aparece nela fica de fora; overrides da viewport valem.
                if (!vista.Aplicar(copia))
                {
                    copia.Dispose();
                    ocultos++;
                    continue;
                }
                col.Copias.Add(copia);
                col.Origens.Add(origem);
                col.OrdemCopias.Add(posBase + Math.Min(sub++, 999_999));
            }
        }

        if (cfg.TemMascara)
        {
            foreach (Point2d m in cfg.Mascara)
                Soma(new Point3d(m.X, m.Y, 0));
        }
        else
        {
            foreach (KeyMapCorredor.CorDados dc in col.Corredores)
                foreach (Point2d q in dc.Pontos())
                    Soma(new Point3d(q.X, q.Y, 0));
            foreach (Entity e in col.Copias)
            {
                try
                {
                    Extents3d x = e.GeometricExtents;
                    Soma(new Point3d(x.MinPoint.X, x.MinPoint.Y, 0));
                    Soma(new Point3d(x.MaxPoint.X, x.MaxPoint.Y, 0));
                }
                catch (System.Exception)
                {
                }
            }
        }
        col.Ext = ext;
        if (ocultos > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: {ocultos} objeto(s) da base fora do mapa por estarem em layer desligada/congelada na vista ({vista.Nome})");
        return col;
    }

    private const string MarcaInfo = "C3DMC";

    /// <summary>Extensao sem corte e assinatura do corte, guardadas no comentario do bloco da base.</summary>
    private static (Extents3d Ext, string Sig)? InfoBloco(Transaction tr, ObjectId blocoId)
    {
        try
        {
            var btr = (BlockTableRecord)tr.GetObject(blocoId, OpenMode.ForRead);
            string[] p = (btr.Comments ?? "").Split('|');
            if (p.Length < 6 || p[0] != MarcaInfo)
                return null;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            double[] v = p.Skip(1).Take(4).Select(t => double.Parse(t, ci)).ToArray();
            return (new Extents3d(new Point3d(v[0], v[1], 0), new Point3d(v[2], v[3], 0)), p[5]);
        }
        catch (System.Exception)
        {
            return null;
        }
    }

    /// <summary>Corte da base (pelo lugar geral) resumido num texto: mudou, o bloco e refeito.</summary>
    private static string Assinatura(KeyMapConfig cfg, Extents3d ext)
    {
        (Point2d Min, Point2d Max) cx = CaixaGeral(cfg);
        Point2d[]? rec = Recorte(cfg, Encaixe.De(cx.Min, cx.Max, ext, cfg.Titulo, cfg));
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        string pts = rec is null ? "-" : string.Join(";", rec.Select(q => q.X.ToString("0.###", ci) + "," + q.Y.ToString("0.###", ci)));
        using var sha = System.Security.Cryptography.SHA1.Create();
        byte[] h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(pts + "/" + cfg.VistaVp + "/" + cfg.EspBase + "/" + (cfg.LayersOriginais ? "L" : "U") + "/" + cfg.CorBaseRgb + "/" + string.Join(";", cfg.CoresLayer.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + k.Value)) + "/" + string.Join(";", cfg.TranspLayer.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + k.Value)) + "/" + string.Join(";", cfg.EspLayer.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase).Select(k => k.Key + "=" + k.Value)) + "/" + string.Join(";", cfg.OrdemLayers)));
        return Convert.ToHexString(h, 0, 8);
    }

    private static ObjectId MontarBloco(Transaction tr, Database db, KeyMapConfig cfg)
    {
        var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
        BlockTableRecord btr;
        if (bt.Has(Bloco))
        {
            btr = (BlockTableRecord)tr.GetObject(bt[Bloco], OpenMode.ForWrite);
            foreach (ObjectId id in btr)
            {
                if (id.IsErased)
                    continue; // ja apagado (ex. depois de AUDIT/PURGE): abrir dava ePermanentlyErased
                try
                {
                    tr.GetObject(id, OpenMode.ForWrite, false, true).Erase();
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                }
            }
        }
        else
        {
            bt.UpgradeOpen();
            btr = new BlockTableRecord { Name = Bloco, Origin = Point3d.Origin };
            bt.Add(btr);
            tr.AddNewlyCreatedDBObject(btr, true);
        }

        using Coleta col = Coletar(tr, db, cfg);
        Point2d[]? rec = null;
        if (col.Ext is Extents3d ext)
        {
            (Point2d Min, Point2d Max) cx = CaixaGeral(cfg);
            rec = Recorte(cfg, Encaixe.De(cx.Min, cx.Max, ext, cfg.Titulo, cfg));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            btr.Comments = string.Join("|", MarcaInfo,
                ext.MinPoint.X.ToString("R", ci), ext.MinPoint.Y.ToString("R", ci),
                ext.MaxPoint.X.ToString("R", ci), ext.MaxPoint.Y.ToString("R", ci), Assinatura(cfg, ext));
        }
        else
        {
            btr.Comments = "";
        }
        bool nada = rec is { Length: < 3 };

        // Corredores e objetos da base entram na ordem de desenho do desenho (o de baixo primeiro). Com
        // Draw order escolhido na janela (cfg.OrdemLayers, a primeira na frente), as layers da lista entram
        // depois das outras, da ultima para a primeira; dentro da mesma layer vale a ordem do Model.
        int saneados = 0, cortados = 0, pedacos = 0, falhas = 0;
        string? primeiraFalha = null;
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int ri = 0; ri < cfg.OrdemLayers.Count; ri++)
            rank.TryAdd(cfg.OrdemLayers[ri], ri);
        var ltRank = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        int Rank(IEnumerable<string> layers)
        {
            int r = int.MaxValue;
            foreach (string l in layers)
                if (rank.TryGetValue(l, out int v) && v < r)
                    r = v;
            return r;
        }
        int RankCorredor(KeyMapCorredor.CorDados dc) => !cfg.LayersOriginais ? Rank(new[] { LayerBase })
            : Rank(dc.Faixas.Select(KeyMapCorredor.LayerDaFaixa).Concat(dc.Linhas.Select(l => KeyMapCorredor.NomeLayerLinha(ltRank, l, dc, true))));
        int RankCopia(Entity e)
        {
            string l = LayerBase;
            if (cfg.LayersOriginais)
                try { l = e.Layer; } catch (System.Exception) { l = "0"; }
            return Rank(new[] { l });
        }
        var fila = Enumerable.Range(0, col.Corredores.Count)
            .Select(i => (Ord: i < col.OrdemCorredores.Count ? col.OrdemCorredores[i] : long.MinValue, Cor: i, Cop: -1, R: rank.Count > 0 ? RankCorredor(col.Corredores[i]) : int.MaxValue))
            .Concat(Enumerable.Range(0, col.Copias.Count)
                .Select(i => (Ord: i < col.OrdemCopias.Count ? col.OrdemCopias[i] : long.MaxValue, Cor: -1, Cop: i, R: rank.Count > 0 ? RankCopia(col.Copias[i]) : int.MaxValue)))
            .OrderByDescending(t => t.R)
            .ThenBy(t => t.Ord)
            .ToList();
        if (rank.Count > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: draw order das layers ({cfg.OrdemLayers.Count}, a primeira na frente): {string.Join(", ", cfg.OrdemLayers.Take(12))}{(cfg.OrdemLayers.Count > 12 ? ", ..." : "")}; {fila.Count(t => t.R != int.MaxValue)} de {fila.Count} objeto(s) na ordem escolhida");
        // Layer de origem de cada objeto do bloco (a da previa e da lista da janela, ex. "XREF|layer"). O objeto
        // copiado muda para uma layer deste desenho (Sanear/AcertarLayer), entao cor, transparency e lineweight
        // por layer escolhidos na janela tem que procurar pelo nome de origem, senao nao pegam (2.213.0).
        var layerOrig = new Dictionary<ObjectId, string>();
        void Origem(Entity novo, Entity de)
        {
            try
            {
                if (!novo.ObjectId.IsNull)
                    layerOrig[novo.ObjectId] = de.Layer;
            }
            catch (System.Exception)
            {
            }
        }

        ObjectId layerUnica = ObjectId.Null;
        if (!cfg.LayersOriginais)
        {
            var ltU = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (ltU.Has(LayerBase))
                layerUnica = ltU[LayerBase];
        }
        void Por(Entity e)
        {
            if (e is Hatch origem)
            {
                // Hachura copiada/explodida (xref, bloco) nunca entra como veio: e refeita so com os lacos.
                Hatch? nova = HachuraLimpa(tr, db, btr, origem, layerUnica.IsNull);
                if (nova is null)
                    return;
                Origem(nova, origem);
                if (cfg.EspBase >= 0)
                    nova.LineWeight = LineWeight.ByBlock;
                saneados++;
                Unica(nova);
                return;
            }
            if (cfg.EspBase >= 0)
                e.LineWeight = LineWeight.ByBlock;
            string? layerAntes = null;
            try { layerAntes = e.Layer; } catch (System.Exception) { }
            btr.AppendEntity(e);
            tr.AddNewlyCreatedDBObject(e, true);
            if (layerAntes is { Length: > 0 })
                layerOrig[e.ObjectId] = layerAntes;
            if (Sanear(tr, db, e))
                saneados++;
            Unica(e);
        }
        void Unica(Entity e)
        {
            if (layerUnica.IsNull)
                return;
            try
            {
                e.LayerId = layerUnica; // opcao "uma layer so": tudo na MAPA_CHAVE_BASE, cor da layer
                e.ColorIndex = 256;
            }
            catch (System.Exception)
            {
            }
        }
        foreach (var f in fila)
        {
            if (nada)
                continue;
            if (f.Cor >= 0)
            {
                KeyMapCorredor.Emitir(tr, db, btr, col.Corredores[f.Cor], cfg, rec);
                continue;
            }
            Entity copia = col.Copias[f.Cop];
            if (rec is null)
            {
                Por(copia);
                continue;
            }
            // Com corte: curvas viram polilinhas so com a parte de dentro; hachura entra se esta dentro.
            try
            {
                if (copia is Hatch hc)
                {
                    // Hachura inteira dentro do contorno entra como esta; a que passa do contorno e cortada
                    // laco a laco (antes entrava inteira se o centro estava dentro e ia "la longe").
                    Extents3d x = hc.GeometricExtents;
                    double rx0 = rec.Min(q => q.X), ry0 = rec.Min(q => q.Y), rx1 = rec.Max(q => q.X), ry1 = rec.Max(q => q.Y);
                    var meio = new Point2d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2);
                    bool inteira = x.MinPoint.X >= rx0 && x.MinPoint.Y >= ry0 && x.MaxPoint.X <= rx1 && x.MaxPoint.Y <= ry1;
                    if (inteira && KeyMapRecorte.Dentro(meio, rec))
                    {
                        Por(copia);
                        continue;
                    }
                    if (x.MaxPoint.X < rx0 || x.MaxPoint.Y < ry0 || x.MinPoint.X > rx1 || x.MinPoint.Y > ry1)
                        continue; // toda fora
                    var lacos = new List<Point2d[]>();
                    for (int li = 0; li < hc.NumberOfLoops; li++)
                    {
                        HatchLoop loop = hc.GetLoopAt(li);
                        if (!loop.IsPolyline)
                            continue;
                        Point2d[] lp = loop.Polyline.Cast<BulgeVertex>().Select(v => v.Vertex).ToArray();
                        if (lp.Length < 3)
                            continue;
                        // Recorte convexo: corta a hachura pelo contorno; mascara nao convexa: corta o contorno pelo laco quando o laco e convexo.
                        Point2d[] parte = KeyMapRecorte.Convexo(rec) ? KeyMapRecorte.PorConvexo(lp, rec)
                                        : KeyMapRecorte.Convexo(lp) ? KeyMapRecorte.PorConvexo(rec, lp) : Array.Empty<Point2d>();
                        if (parte.Length >= 3)
                            lacos.Add(parte);
                    }
                    if (lacos.Count == 0)
                        continue;
                    var hn = new Hatch();
                    hn.SetDatabaseDefaults(db);
                    if (cfg.EspBase >= 0)
                        hn.LineWeight = LineWeight.ByBlock;
                    btr.AppendEntity(hn);
                    tr.AddNewlyCreatedDBObject(hn, true);
                    Origem(hn, hc);
                    Unica(hn);
                    if (layerUnica.IsNull)
                    {
                        try { hn.Color = hc.Color; } catch (System.Exception) { }
                        AcertarLayer(tr, db, hc, hn);
                    }
                    try { hn.Transparency = hc.Transparency; } catch (System.Exception) { }
                    try { hn.SetHatchPattern(hc.PatternType, hc.PatternName); hn.PatternScale = hc.PatternScale; hn.PatternAngle = hc.PatternAngle; }
                    catch (System.Exception) { hn.SetHatchPattern(HatchPatternType.PreDefined, "SOLID"); }
                    hn.Associative = false;
                    int postos = 0;
                    foreach (Point2d[] lc in lacos)
                    {
                        var col2 = new Point2dCollection();
                        foreach (Point2d q in lc)
                            col2.Add(q);
                        col2.Add(lc[0]);
                        var bul = new DoubleCollection();
                        for (int bi = 0; bi < col2.Count; bi++)
                            bul.Add(0);
                        try
                        {
                            hn.AppendLoop(HatchLoopTypes.Polyline, col2, bul);
                            postos++;
                        }
                        catch (Autodesk.AutoCAD.Runtime.Exception)
                        {
                        }
                    }
                    if (postos > 0)
                    {
                        try { hn.EvaluateHatch(true); } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                        cortados++;
                    }
                    else
                    {
                        hn.Erase();
                    }
                    continue;
                }
                if (copia is not Curve cv)
                    continue;
                foreach (Point2d[] parte in KeyMapRecorte.Linha(Amostrar(cv), rec))
                {
                    var pl = new Polyline();
                    for (int i = 0; i < parte.Length; i++)
                        pl.AddVertexAt(i, parte[i], 0, 0, 0);
                    // Primeiro entra no bloco, depois recebe layer/cor/tipo de linha do original: copiar as
                    // propriedades com a polilinha ainda fora do desenho falhava e a linha sumia do mapa (2.138.0).
                    Por(pl);
                    Origem(pl, copia);
                    if (layerUnica.IsNull)
                    {
                        try { pl.Color = copia.Color; } catch (System.Exception) { }
                        AcertarLayer(tr, db, copia, pl);
                    }
                    try { pl.LinetypeId = copia.LinetypeId; } catch (System.Exception) { }
                    try { pl.LinetypeScale = copia.LinetypeScale; } catch (System.Exception) { }
                    try { if (cfg.EspBase < 0) pl.LineWeight = copia.LineWeight; } catch (System.Exception) { }
                    if (Sanear(tr, db, pl))
                        saneados++;
                    pedacos++;
                }
                cortados++;
            }
            catch (System.Exception ex)
            {
                falhas++;
                primeiraFalha ??= ex.Message;
            }
        }
        // Garantia final: nada no bloco pode ficar fora do contorno do mapa (mascara/lugar ou, sem corte,
        // a extensao da base). Objeto longe (ex. perto da origem) ou com extensao invalida (hachura que
        // nao fechou fica com extensao em 0,0) faria o zoom extents da prancha ir parar longe.
        int longe = 0;
        {
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            if (rec is { Length: >= 3 })
            {
                foreach (Point2d q in rec)
                {
                    x0 = Math.Min(x0, q.X); y0 = Math.Min(y0, q.Y); x1 = Math.Max(x1, q.X); y1 = Math.Max(y1, q.Y);
                }
            }
            else if (rec is null && col.Ext is Extents3d tudo)
            {
                x0 = tudo.MinPoint.X; y0 = tudo.MinPoint.Y; x1 = tudo.MaxPoint.X; y1 = tudo.MaxPoint.Y;
            }
            if (x1 >= x0)
            {
                double folga = Math.Max(x1 - x0, y1 - y0) * 0.02 + 1e-6;
                foreach (ObjectId id in btr)
                {
                    if (id.IsErased)
                        continue;
                    try
                    {
                        if (tr.GetObject(id, OpenMode.ForWrite, false, true) is not Entity e)
                            continue;
                        bool fora;
                        try
                        {
                            // Extensao e tambem os vertices (polilinha, lacos da hachura): um vertice perdido
                            // em 0,0 nem sempre aparece na extensao e levava o zoom da prancha para longe.
                            fora = ForaDe(e, Matrix3d.Identity, x0 - folga, y0 - folga, x1 + folga, y1 + folga);
                        }
                        catch (System.Exception)
                        {
                            fora = true; // sem extensao valida: nao desenha nada e atrapalha o zoom
                        }
                        if (fora)
                        {
                            e.Erase();
                            longe++;
                        }
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception)
                    {
                    }
                }
            }
        }
        // Cores escolhidas na janela: por layer (vale primeiro) ou a base toda, em RGB.
        if (cfg.CorBaseRgb >= 0 || cfg.CoresLayer.Count > 0 || cfg.TranspLayer.Count > 0 || cfg.EspLayer.Count > 0)
        {
            int pintados = 0, transpostos = 0;
            foreach (ObjectId id in btr)
            {
                if (id.IsErased)
                    continue;
                try
                {
                    if (tr.GetObject(id, OpenMode.ForWrite, false, true) is not Entity e)
                        continue;
                    // Mesmo nome de layer da previa: o de origem (xref) ou, numa layer so, MAPA_CHAVE_BASE.
                    string ln = layerUnica.IsNull && layerOrig.TryGetValue(id, out string? lo) ? lo : e.Layer;
                    // 0 % escolhido na janela = opaco (tira a transparencia propria do objeto); sem escolha = a original.
                    if (cfg.TranspLayer.TryGetValue(ln, out int tp) && tp >= 0)
                    {
                        e.Transparency = new Autodesk.AutoCAD.Colors.Transparency((byte)Math.Round(255 * (100 - Math.Clamp(tp, 0, 90)) / 100.0));
                        transpostos++;
                    }
                    if (cfg.EspLayer.TryGetValue(ln, out int lw) && Enum.IsDefined(typeof(LineWeight), lw))
                        e.LineWeight = (LineWeight)lw; // espessura da layer vale sobre a da base toda
                    int rgb = cfg.CoresLayer.TryGetValue(ln, out int rl) ? rl : cfg.CorBaseRgb;
                    if (rgb < 0)
                        continue;
                    e.Color = AcColor.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                    pintados++;
                }
                catch (System.Exception)
                {
                }
            }
            Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: {pintados} objeto(s) da base com cor escolhida (base toda {cfg.CorBaseRgb:X6}, {cfg.CoresLayer.Count} layer(s)); transparency em {transpostos} objeto(s) ({string.Join(", ", cfg.TranspLayer.Select(k => k.Key + " " + k.Value + "%"))})");
        }
        if (longe > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: {longe} objeto(s) tirados da base por ficarem fora do contorno do mapa (longe ou com extensao invalida)");
        if (saneados > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: {saneados} objeto(s) da base vinham com layer/linetype de outro desenho (explode de objeto do Civil); corrigidos");
        Civil3D2026Plugin.Infrastructure.PluginLog.Info("Layouts", $"Mapa-chave: base refeita ({col.Copias.Count} objeto(s), {col.Corredores.Count} corredor(es)" +
            (rec is null ? ", sem corte)" : $", corte com {rec.Length} vertice(s), {cortados} curva(s) cortada(s), {pedacos} trecho(s) dentro)"));
        if (falhas > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: {falhas} objeto(s) da base nao puderam ser cortados ({primeiraFalha})");
        return btr.ObjectId;
    }

    /// <summary>
    /// Garante que layer, linetype e material do objeto sao deste desenho. Objetos explodidos de
    /// entidades do Civil podem vir apontando para outro banco de dados (AUDIT: eWrongDatabase).
    /// Mantem o nome da layer quando ela existe aqui; senao usa a layer da base. True se mexeu.
    /// </summary>
    internal static bool Sanear(Transaction tr, Database db, Entity e)
    {
        bool mexeu = AcertarLayer(tr, db, e, e);
        // Linetype: so vale o que esta na tabela deste desenho e nao e de xref ("XREF|nome"). O teste
        // pelo Database do id nao basta: peca explodida de xref diz que o id e deste desenho, e o
        // arquivo salvo abria pedindo RECOVER (09/12/2026).
        bool ltOk = false;
        try
        {
            string ln = e.Linetype;
            var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            ltOk = ln.Length > 0 && ln.IndexOf('|') < 0 && !e.LinetypeId.IsNull && e.LinetypeId.Database == db && ltt.Has(ln) && ltt[ln] == e.LinetypeId;
        }
        catch (System.Exception)
        {
        }
        if (!ltOk)
        {
            e.LinetypeId = SymbolUtilityServices.GetLinetypeByLayerId(db);
            mexeu = true;
        }
        try
        {
            if (!e.MaterialId.IsNull && e.MaterialId.Database != db)
            {
                e.Material = "ByLayer";
                mexeu = true;
            }
        }
        catch (System.Exception)
        {
        }
        return mexeu;
    }

    /// <summary>
    /// Poe <paramref name="destino"/> (ja no desenho) numa layer valida deste desenho, a partir da layer
    /// de <paramref name="origem"/> (pode ser o proprio destino). Layer de xref ("XREF|nome") ou de
    /// outro banco de dados nao serve: usa a layer daqui com o mesmo nome (sem o prefixo do xref) ou,
    /// sem ela, a layer da base, mantendo a cor que o objeto tinha pela layer de origem. True se trocou.
    /// </summary>
    private static bool AcertarLayer(Transaction tr, Database db, Entity origem, Entity destino)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        string nome = "";
        bool ok = false;
        try
        {
            nome = origem.Layer;
            ok = nome.Length > 0 && nome.IndexOf('|') < 0 && !origem.LayerId.IsNull && origem.LayerId.Database == db
                 && lt.Has(nome) && lt[nome] == origem.LayerId;
        }
        catch (System.Exception)
        {
        }
        if (ok)
        {
            if (destino.LayerId != origem.LayerId)
                destino.LayerId = origem.LayerId;
            return false;
        }

        string limpo = nome.IndexOf('|') >= 0 ? nome[(nome.LastIndexOf('|') + 1)..] : nome;
        ObjectId alvo = ObjectId.Null;
        if (limpo.Length > 0 && lt.Has(limpo) && !lt[limpo].IsErased)
            alvo = lt[limpo];
        if (alvo.IsNull)
        {
            // Sem layer equivalente aqui: a cor "pela layer" vira cor do objeto, para o mapa nao mudar de cara.
            try
            {
                if (destino.Color.IsByLayer && !origem.LayerId.IsNull && tr.GetObject(origem.LayerId, OpenMode.ForRead) is LayerTableRecord lo)
                    destino.Color = lo.Color;
            }
            catch (System.Exception)
            {
            }
            alvo = lt.Has(LayerBase) && !lt[LayerBase].IsErased ? lt[LayerBase] : db.LayerZero;
        }
        destino.LayerId = alvo;
        return true;
    }

    /// <summary>
    /// Hachura nova no bloco com os lacos, o padrao e a cor de <paramref name="h"/>, que e descartada.
    /// A hachura copiada ou explodida de um xref guarda ligacoes com o desenho de origem (contorno
    /// associativo, layer): gravada assim, o DWG abria com "errors found" e o RECOVER apagava as
    /// hachuras do mapa-chave (Sinfronio, 09/12/2026). Null se nenhum laco entrou.
    /// </summary>
    private static Hatch? HachuraLimpa(Transaction tr, Database db, BlockTableRecord btr, Hatch h, bool layerDaOrigem)
    {
        var n = new Hatch();
        n.SetDatabaseDefaults(db);
        btr.AppendEntity(n);
        tr.AddNewlyCreatedDBObject(n, true);
        try { n.Normal = h.Normal; n.Elevation = h.Elevation; } catch (System.Exception) { }
        try { n.Transparency = h.Transparency; } catch (System.Exception) { }
        if (layerDaOrigem)
        {
            try { n.Color = h.Color; } catch (System.Exception) { }
            AcertarLayer(tr, db, h, n);
        }
        try
        {
            if (h.IsGradient)
            {
                n.HatchObjectType = HatchObjectType.GradientObject;
                n.SetGradient(h.GradientType, h.GradientName);
                n.GradientAngle = h.GradientAngle;
                n.GradientOneColorMode = h.GradientOneColorMode;
                n.SetGradientColors(h.GetGradientColors());
            }
            else
            {
                n.SetHatchPattern(h.PatternType, h.PatternName);
                if (!string.Equals(h.PatternName, "SOLID", StringComparison.OrdinalIgnoreCase))
                {
                    n.PatternScale = h.PatternScale;
                    n.PatternAngle = h.PatternAngle;
                    n.SetHatchPattern(h.PatternType, h.PatternName);
                }
            }
        }
        catch (System.Exception)
        {
            try
            {
                n.HatchObjectType = HatchObjectType.HatchObject;
                n.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            }
            catch (System.Exception)
            {
            }
        }
        n.Associative = false;
        int postos = 0;
        for (int i = 0; i < h.NumberOfLoops; i++)
        {
            try
            {
                n.AppendLoop(h.GetLoopAt(i));
                postos++;
            }
            catch (System.Exception)
            {
            }
        }
        if (postos == 0)
        {
            n.Erase();
            return null;
        }
        try { n.EvaluateHatch(true); } catch (System.Exception) { }
        return n;
    }

    /// <summary>
    /// Copia de curvas/hachuras do AutoCAD; objetos do Civil e blocos sao explodidos
    /// (ate 3 niveis) e so as curvas sao mantidas.
    /// </summary>
    private static IEnumerable<Entity> Simplificar(Entity ent, int nivel, bool clonar, Database db, ObjectId layerPai, AcColor corPai)
    {
        bool nativo = ent.GetType().Namespace == "Autodesk.AutoCAD.DatabaseServices";
        if (nativo && ent is Curve and not Xline and not Ray)
        {
            yield return clonar ? (Entity)ent.Clone() : ent;
            yield break;
        }
        if (nativo && ent is Hatch)
        {
            yield return clonar ? (Entity)ent.Clone() : ent;
            yield break;
        }
        if (nivel >= 3)
        {
            if (!clonar)
                ent.Dispose();
            yield break;
        }

        var partes = new DBObjectCollection();
        try
        {
            ent.Explode(partes);
        }
        catch (Autodesk.AutoCAD.Runtime.Exception)
        {
        }
        if (!clonar)
            ent.Dispose();

        foreach (DBObject o in partes)
        {
            if (o is Entity e)
            {
                // Pecas na layer 0 / cor ByBlock herdam do objeto de onde vieram (como num bloco): os
                // estilos do Civil desenham os componentes na layer 0 = "layer do objeto". Sem isso a
                // base inteira ia parar na layer 0.
                Herdar(e, db, layerPai, corPai);
                ObjectId lay = layerPai;
                AcColor cor = corPai;
                try { if (!e.LayerId.IsNull && e.LayerId.Database == db) lay = e.LayerId; } catch (System.Exception) { }
                try { if (!e.Color.IsByBlock && !e.Color.IsByLayer) cor = e.Color; } catch (System.Exception) { }
                foreach (Entity r in Simplificar(e, nivel + 1, clonar: false, db, lay, cor))
                    yield return r;
            }
            else
            {
                o.Dispose();
            }
        }
    }

    /// <summary>Layer 0 (ou de outro desenho) e cor ByBlock passam a ser as do objeto de origem.</summary>
    private static void Herdar(Entity e, Database db, ObjectId layerPai, AcColor corPai)
    {
        try
        {
            bool zero;
            if (e.LayerId.IsNull || e.LayerId.Database != db)
            {
                string nome = "";
                try { nome = e.Layer; } catch (System.Exception) { }
                zero = true;
                if (nome.Length > 0 && nome != "0")
                {
                    using Transaction t = db.TransactionManager.StartOpenCloseTransaction();
                    var lt = (LayerTable)t.GetObject(db.LayerTableId, OpenMode.ForRead);
                    if (lt.Has(nome))
                    {
                        e.LayerId = lt[nome];
                        zero = false;
                    }
                }
            }
            else
            {
                zero = e.LayerId == db.LayerZero;
            }
            if (zero && !layerPai.IsNull && layerPai.Database == db)
                e.LayerId = layerPai;
        }
        catch (System.Exception)
        {
        }
        try
        {
            if (e.Color.IsByBlock && corPai is not null)
                e.Color = corPai;
        }
        catch (System.Exception)
        {
        }
    }

    private static Extents3d? Extensao(Transaction tr, ObjectId blocoId, KeyMapConfig? cfg = null)
    {
        // Com mascara, o mapa enquadra o contorno da mascara (o resto e recortado).
        if (cfg is { TemMascara: true })
        {
            var em = new Extents3d();
            foreach (Point2d m in cfg.Mascara)
                em.AddPoint(new Point3d(m.X, m.Y, 0));
            return em;
        }
        // Extensao sem corte, guardada quando o bloco foi montado (o conteudo do bloco ja esta cortado).
        if (InfoBloco(tr, blocoId) is (Extents3d Ext, string Sig) info)
            return info.Ext;
        var btr = (BlockTableRecord)tr.GetObject(blocoId, OpenMode.ForRead);
        Extents3d? ext = null;
        foreach (ObjectId id in btr)
        {
            try
            {
                if (id.IsErased || tr.GetObject(id, OpenMode.ForRead) is not Entity e)
                    continue;
                Extents3d x = e.GeometricExtents;
                if (ext is Extents3d a)
                {
                    a.AddExtents(x);
                    ext = a;
                }
                else
                {
                    ext = x;
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
            }
        }
        return ext;
    }

    // ------------------------------------------------------------------
    // Regioes das folhas
    // ------------------------------------------------------------------

    /// <summary>
    /// Para cada layout (ordem das abas), as areas do Model mostradas pelas viewports de planta
    /// que cruzam a base. Viewports de perfil/detalhe fora da base ficam de fora.
    /// </summary>
    private static List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> Folhas(Transaction tr, Database db, Extents3d? baseExt)
    {
        var lista = new List<(string, int, ObjectId, List<Point2d[]>)>();
        var dic = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
        foreach (DBDictionaryEntry e in dic)
        {
            var lay = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(e.Value, OpenMode.ForRead);
            if (lay.ModelType)
                continue;

            var regioes = new List<Point2d[]>();
            var btr = (BlockTableRecord)tr.GetObject(lay.BlockTableRecordId, OpenMode.ForRead);
            ObjectIdCollection vpsLayout = lay.GetViewports();
            ObjectId papel = vpsLayout.Count > 0 ? vpsLayout[0] : ObjectId.Null;
            bool primeiro = vpsLayout.Count == 0;

            foreach (ObjectId id in btr)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not Viewport vp)
                    continue;
                if (id == papel || primeiro)
                {
                    primeiro = false;
                    continue;
                }
                Point2d[]? reg = Regiao(tr, vp);
                if (reg is null)
                    continue;
                if (baseExt is Extents3d be && !Cruza(reg, be))
                    continue;
                regioes.Add(reg);
            }
            lista.Add((lay.LayoutName, lay.TabOrder, lay.BlockTableRecordId, regioes));
        }
        return lista.OrderBy(f => f.Item2).ToList();
    }

    /// <summary>Contorno da viewport levado do papel para o Model (so vista em planta).</summary>
    private static Point2d[]? Regiao(Transaction tr, Viewport vp)
    {
        if (!vp.ViewDirection.IsParallelTo(Vector3d.ZAxis) || vp.CustomScale <= 0 || vp.Width <= 0 || vp.Height <= 0)
            return null;

        var papel = new List<Point3d>();
        if (vp.NonRectClipOn && !vp.NonRectClipEntityId.IsNull && tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead) is Curve clip)
        {
            try
            {
                const int n = 48;
                for (int k = 0; k < n; k++)
                    papel.Add(clip.GetPointAtParameter(clip.StartParam + (clip.EndParam - clip.StartParam) * k / n));
            }
            catch (Autodesk.AutoCAD.Runtime.Exception)
            {
                papel.Clear();
            }
        }
        if (papel.Count < 3)
        {
            Point3d c = vp.CenterPoint;
            double w = vp.Width / 2, h = vp.Height / 2;
            papel.AddRange(new[]
            {
                new Point3d(c.X - w, c.Y - h, 0), new Point3d(c.X + w, c.Y - h, 0),
                new Point3d(c.X + w, c.Y + h, 0), new Point3d(c.X - w, c.Y + h, 0)
            });
        }

        Matrix3d ps2wcs = Dcs2Wcs(vp) * Dcs2Psdcs(vp).Inverse();
        return papel.Select(p => p.TransformBy(ps2wcs)).Select(p => new Point2d(p.X, p.Y)).ToArray();
    }

    private static Matrix3d Dcs2Wcs(Viewport vp) =>
        Matrix3d.Rotation(-vp.TwistAngle, vp.ViewDirection, vp.ViewTarget) *
        Matrix3d.Displacement(vp.ViewTarget - Point3d.Origin) *
        Matrix3d.PlaneToWorld(vp.ViewDirection);

    private static Matrix3d Dcs2Psdcs(Viewport vp) =>
        Matrix3d.Scaling(vp.CustomScale, vp.CenterPoint) *
        Matrix3d.Displacement(vp.CenterPoint - Point3d.Origin) *
        Matrix3d.Displacement(new Vector3d(-vp.ViewCenter.X, -vp.ViewCenter.Y, 0.0));

    private static bool Cruza(Point2d[] reg, Extents3d e)
    {
        double minX = reg.Min(p => p.X), maxX = reg.Max(p => p.X), minY = reg.Min(p => p.Y), maxY = reg.Max(p => p.Y);
        return minX <= e.MaxPoint.X && maxX >= e.MinPoint.X && minY <= e.MaxPoint.Y && maxY >= e.MinPoint.Y;
    }

    // ------------------------------------------------------------------
    // Utilitarios
    // ------------------------------------------------------------------

    /// <summary>
    /// Viewport que recebe o numero: a maior que aparece no mapa. A prancha pode ter outra viewport
    /// "em planta" maior que fica longe (ex. a do perfil, que olha o profile view no Model) e o
    /// numero ia para ela, fora do mapa, e sumia (Nelio Cerqueira, 11/12/2026). null = nenhuma aparece.
    /// </summary>
    private static Point2d[]? RegiaoDoRotulo(List<Point2d[]> regioes, Point2d[]? rec)
    {
        foreach (Point2d[] cand in regioes.OrderByDescending(Area))
            if (rec is null || (rec.Length >= 3 && KeyMapRecorte.Dentro(Centroide(cand), rec)))
                return cand;
        if (rec is { Length: >= 3 } && KeyMapRecorte.Convexo(rec))
        {
            // Folha so em parte dentro da mascara: o numero vai na parte de dentro.
            foreach (Point2d[] cand in regioes.OrderByDescending(Area))
            {
                Point2d[] parte = KeyMapRecorte.PorConvexo(cand, rec);
                if (parte.Length >= 3 && Area(parte) >= Area(cand) * 0.02)
                    return parte;
            }
        }
        return null;
    }

    /// <summary>Numero de uma folha como sai no mapa (para a previa da janela).</summary>
    internal sealed record RotuloPrevia(string Nome, string Texto, Point2d Pos, double Ang, double Alt, double Larg);

    /// <summary>
    /// Numeros das folhas no papel, no mesmo lugar em que Desenhar os poe (posicao padrao ou movida a mao,
    /// guardada em PosTexto no Model). A geometria do rotulo nao muda com escala/giro, entao e calculada no Model.
    /// </summary>
    internal static List<RotuloPrevia> RotulosPrevia(DadosPrevia d, KeyMapConfig cfg, Encaixe enc)
    {
        var lista = new List<RotuloPrevia>();
        if (cfg.Rotulo == 3 || cfg.Molde.Length > 0)
            return lista;
        Point2d[]? rec = Recorte(cfg, enc);
        int total = cfg.TotalManual > 0 ? cfg.TotalManual : d.Folhas.Count;
        for (int k = 0; k < d.Folhas.Count; k++)
        {
            (string nome, List<Point2d[]> regioes) = d.Folhas[k];
            Point2d[]? reg = RegiaoDoRotulo(regioes, rec);
            if (reg is null)
                continue;
            (Point2d pos, double ang, double alt, double larg) = GeometriaRotulo(reg, cfg.Rotulo == 2);
            alt *= Math.Max(0.1, cfg.FatorTexto);
            if (cfg.PosTexto.TryGetValue(nome, out Point2d movido))
                pos = movido;
            if (cfg.RotTexto.TryGetValue(nome, out double girado))
                ang = girado;
            string texto = RotuloFolha(null!, null!, cfg, nome, k + 1, total).Replace("\\P", "\n");
            lista.Add(new RotuloPrevia(nome, texto, enc.Papel(pos), ang + enc.Ang, alt * enc.S, Math.Max(larg, alt * 4) * enc.S));
        }
        return lista;
    }

    /// <summary>
    /// Posicao, rotacao, altura e largura do rotulo, como na LISP (MK:ViewportLabelGeom):
    /// os pontos vem na ordem BL, BR, TR, TL do papel; a aresta TL-TR e o topo da folha.
    /// </summary>
    private static (Point2d Pos, double Ang, double Alt, double Larg) GeometriaRotulo(Point2d[] p, bool ambos)
    {
        if (p.Length < 4)
        {
            Point2d c = Centroide(p);
            double d = Math.Sqrt(Area(p));
            return (c, 0, Math.Max(d * 0.08, 1e-3), d);
        }
        Point2d p0 = p[0], p1 = p[1], p2 = p[2], p3 = p[3];
        double l1 = p0.GetDistanceTo(p1), l2 = p0.GetDistanceTo(p3);
        double major = Math.Max(l1, l2), minor = Math.Min(l1, l2);
        if (major < 1e-12) major = 1;
        if (minor < 1e-12) minor = major * 0.2;

        var top = new Vector2d(p2.X - p3.X, p2.Y - p3.Y);
        if (top.Length < 1e-12) top = new Vector2d(p1.X - p0.X, p1.Y - p0.Y);
        double ang = Math.Atan2(top.Y, top.X);
        var topMid = new Point2d((p3.X + p2.X) / 2, (p3.Y + p2.Y) / 2);
        Point2d centro = Centroide(p);
        var fora = new Vector2d(topMid.X - centro.X, topMid.Y - centro.Y);
        fora = fora.Length < 1e-12 ? new Vector2d(-top.Y, top.X).GetNormal() : fora.GetNormal();

        double h = Math.Min(minor * (ambos ? 0.145 : 0.18), major * (ambos ? 0.065 : 0.08));
        h = Math.Max(h, major * 0.012);
        double offset = h * 0.22;
        var pos = new Point2d(topMid.X + fora.X * offset, topMid.Y + fora.Y * offset);
        return (pos, ang, h, Math.Max(major * 0.92, h * 4));
    }

    private static double AnguloMaior(Point2d[] p)
    {
        if (p.Length < 4) return 0;
        double l1 = p[0].GetDistanceTo(p[1]), l2 = p[0].GetDistanceTo(p[3]);
        Point2d a = p[0], b = l1 >= l2 ? p[1] : p[3];
        return Math.Atan2(b.Y - a.Y, b.X - a.X);
    }

    /// <summary>Posicao (1, 2, 3...) da folha entre as pranchas que aparecem no mapa, na ordem das abas.
    /// Antes usava a ordem da aba entre todos os layouts e pulava numeros (pedido de 09/12/2026).</summary>
    private static int NumeroDe(List<(string Nome, int Ordem, ObjectId Btr, List<Point2d[]> Regioes)> folhas, string nome)
    {
        int n = 0;
        foreach (var f in folhas)
        {
            if (f.Regioes.Count == 0)
                continue;
            n++;
            if (f.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase))
                return n;
        }
        return Math.Max(1, folhas.FindIndex(f => f.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase)) + 1);
    }

    /// <summary>Numero/total do carimbo (textos marcados) ou numeracao propria (inicio, algarismos, total).</summary>
    private static string RotuloFolha(Transaction tr, DBDictionary dic, KeyMapConfig cfg, string nome, int ordem, int total)
    {
        int dig = Math.Clamp(cfg.Digitos, 1, 5);
        if (cfg.TotalManual <= 0)
            total += cfg.Inicio - 1; // total automatico = numero da ultima folha
        string numero = (ordem + cfg.Inicio - 1).ToString(new string('0', dig)), tot = "/" + total.ToString(new string('0', dig));
        // Numeracao do mapa e so dele: nao le nada do NP/carimbo (pedido de 09/12/2026).
        if (cfg.NomeAba)
            return nome;
        string num = numero + tot;
        return cfg.Rotulo switch { 1 => nome, 2 => nome + "\\P" + num, _ => num };
    }

    private static double Area(Point2d[] p)
    {
        double a = 0;
        for (int i = 0; i < p.Length; i++)
        {
            Point2d q = p[i], r = p[(i + 1) % p.Length];
            a += q.X * r.Y - r.X * q.Y;
        }
        return Math.Abs(a / 2);
    }

    private static Point2d Centroide(Point2d[] p) => new(p.Average(q => q.X), p.Average(q => q.Y));

    /// <summary>Marca de qual item e (texto de folha ou titulo), gravada no XData.</summary>
    private static string? TagDe(Entity e)
    {
        using ResultBuffer? rb = e.GetXDataForApplication(App);
        return rb?.AsArray().Skip(1).Select(v => v.Value as string)
            .FirstOrDefault(t => t is not null && (t == TagTitulo || t == TagNorte || t.StartsWith(TagFolha, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Poe todo o mapa do layout num grupo do AutoCAD (C3D_MAPACHAVE_handle do layout). O grupo
    /// antigo do layout e reaproveitado: os objetos dele ja foram apagados pelo Limpar.
    /// </summary>
    private static void Agrupar(Transaction tr, BlockTableRecord btr, ObjectIdCollection ids)
    {
        if (ids.Count == 0)
            return;
        try
        {
            Database db = btr.Database;
            var gd = (DBDictionary)tr.GetObject(db.GroupDictionaryId, OpenMode.ForRead);
            string nome = "C3D_MAPACHAVE_" + btr.Handle;
            Group g;
            if (gd.Contains(nome) && tr.GetObject(gd.GetAt(nome), OpenMode.ForWrite) is Group velho)
            {
                g = velho;
                g.Clear();
            }
            else
            {
                g = new Group("Mapa-chave do layout (Civil3D2026Plugin)", true);
                gd.UpgradeOpen();
                gd.SetAt(nome, g);
                tr.AddNewlyCreatedDBObject(g, true);
            }
            g.Append(ids);
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", $"Mapa-chave: nao agrupado ({ex.Message}).");
        }
    }

    private const string TagFolha = "folha:";
    private const string TagTitulo = "titulo";
    private const string TagNorte = "norte";

    private static void Adicionar(Transaction tr, BlockTableRecord btr, Entity ent, bool previa = false, string? tag = null)
    {
        btr.AppendEntity(ent);
        tr.AddNewlyCreatedDBObject(ent, true);
        Sanear(tr, btr.Database, ent);
        // Sempre com um valor: XData so com o nome do regapp e o jeito do AutoCAD APAGAR o XData, entao
        // os mapas gerados ate a 2.95.1 ficaram sem marca (por isso Remover nao os achava).
        var xd = new List<TypedValue>
        {
            new((int)DxfCode.ExtendedDataRegAppName, App),
            new((int)DxfCode.ExtendedDataAsciiString, previa ? MarcaPrevia : "mapa")
        };
        if (tag is not null)
            xd.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, tag)); // qual texto e (para "Copiar do layout")
        ent.XData = new ResultBuffer(xd.ToArray());
    }

    private static bool EhPrevia(ResultBuffer rb) =>
        rb.AsArray().Skip(1).Any(v => v.Value is string t && t == MarcaPrevia);

    /// <summary>Prefixo das layers do mapa-chave (plugin e LISP MAPACHAVE: BASE, VIEWPORT, TEXTO, HATCH, FOLHAS, DESTAQUE).</summary>
    private const string PrefixoLayer = "MAPA_CHAVE_";

    /// <summary>
    /// Apaga o mapa-chave do layout: o que o plugin criou (XData) e tambem o que esta nas layers
    /// MAPA_CHAVE_* sem XData (mapas da LISP MAPACHAVE ou de versoes antigas). Previas so se
    /// pedido. Retorna quantos objetos.
    /// </summary>
    private static int Limpar(Transaction tr, BlockTableRecord btr, bool incluirPrevias = false, bool soPrevias = false)
    {
        int n = 0, semMarca = 0;
        foreach (ObjectId id in btr)
        {
            if (tr.GetObject(id, OpenMode.ForRead) is not Entity e)
                continue;
            bool apagar;
            using (ResultBuffer? rb = e.GetXDataForApplication(App))
            {
                if (rb is not null)
                {
                    bool previa = EhPrevia(rb);
                    apagar = !((previa && !incluirPrevias) || (!previa && soPrevias));
                }
                else
                {
                    // Mapa feito pela LISP ou por versao antiga: reconhecido pela layer.
                    apagar = !soPrevias && e.Layer.StartsWith(PrefixoLayer, StringComparison.OrdinalIgnoreCase);
                    if (apagar)
                        semMarca++;
                }
            }
            if (!apagar)
                continue;
            tr.GetObject(id, OpenMode.ForWrite, false, true).Erase();
            n++;
        }
        if (semMarca > 0)
            Civil3D2026Plugin.Infrastructure.PluginLog.Diag("Layouts", $"Mapa-chave: {btr.Name}: {semMarca} objeto(s) nas layers MAPA_CHAVE_* sem marca do plugin (LISP/versao antiga) apagado(s).");
        return n;
    }

    private static void GarantirApp(Transaction tr, Database db)
    {
        var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
        if (rat.Has(App))
            return;
        rat.UpgradeOpen();
        var r = new RegAppTableRecord { Name = App };
        rat.Add(r);
        tr.AddNewlyCreatedDBObject(r, true);
    }

    private static void GarantirLayer(Transaction tr, Database db, string nome, short cor)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(nome))
            return;
        lt.UpgradeOpen();
        var ltr = new LayerTableRecord { Name = nome, Color = AcColor.FromColorIndex(AcColorMethod.ByAci, cor) };
        lt.Add(ltr);
        tr.AddNewlyCreatedDBObject(ltr, true);
    }
}

/// <summary>
/// Atualizacao automatica do mapa-chave: quando uma viewport ou um layout muda num desenho
/// com mapa-chave automatico, o mapa e refeito no proximo Idle (fora de comando).
/// </summary>
internal static class KeyMapSync
{
    private static readonly HashSet<Database> Ativos = new();
    private static readonly HashSet<Database> Sujos = new();
    private static readonly HashSet<Database> Ligados = new();
    private static bool _iniciado;
    private static bool _gerando;

    public static void Initialize()
    {
        if (_iniciado)
            return;
        _iniciado = true;
        AcApp.DocumentManager.DocumentCreated += (_, e) => Ligar(e.Document);
        foreach (Document d in AcApp.DocumentManager)
            Ligar(d);
        AcApp.Idle += OnIdle;
    }

    public static void Terminate()
    {
        if (!_iniciado)
            return;
        AcApp.Idle -= OnIdle;
        _iniciado = false;
    }

    /// <summary>Liga/desliga a atualizacao automatica de um desenho (chamado ao gravar a configuracao).</summary>
    public static void Atualizar(Database db, bool automatico)
    {
        if (automatico)
            Ativos.Add(db);
        else
            Ativos.Remove(db);
    }

    private static void Ligar(Document? doc)
    {
        if (doc is null)
            return;
        Database db = doc.Database;
        if (!Ligados.Add(db))
            return;

        db.ObjectModified += OnObjeto;
        db.ObjectAppended += OnObjeto;
        db.ObjectErased += OnApagado;
        try
        {
            if (LayoutKeyMap.Existe(db) && LayoutKeyMap.Ler(db).Automatico)
                Ativos.Add(db);
        }
        catch (System.Exception)
        {
        }
    }

    private static void OnObjeto(object? sender, ObjectEventArgs e)
    {
        if (_gerando || sender is not Database db || !Ativos.Contains(db))
            return;
        if (e.DBObject is Viewport or Autodesk.AutoCAD.DatabaseServices.Layout)
            Sujos.Add(db);
    }

    private static void OnApagado(object? sender, ObjectErasedEventArgs e)
    {
        if (_gerando || sender is not Database db || !Ativos.Contains(db))
            return;
        if (e.DBObject is Viewport or Autodesk.AutoCAD.DatabaseServices.Layout)
            Sujos.Add(db);
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (Sujos.Count == 0 || _gerando)
            return;
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null || !Sujos.Contains(doc.Database) || !doc.Editor.IsQuiescent)
            return;

        Sujos.Remove(doc.Database);
        try
        {
            _gerando = true;
            using (Civil3D2026Plugin.Infrastructure.PluginLog.Medir("Layouts", "Mapa-chave automatico"))
                LayoutKeyMap.Gerar(doc, reconstruirBase: false);
        }
        catch (System.Exception ex)
        {
            Civil3D2026Plugin.Infrastructure.PluginLog.Erro("Layouts", "Mapa-chave: atualizacao automatica falhou", ex);
            doc.Editor.WriteMessage($"\n[Mapa-chave] Atualizacao automatica falhou: {ex.Message}");
        }
        finally
        {
            _gerando = false;
        }
    }
}
