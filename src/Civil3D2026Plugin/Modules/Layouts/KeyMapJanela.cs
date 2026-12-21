using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WF = System.Windows.Forms;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WS = System.Windows.Shapes;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Janela do mapa-chave (C3DMAPACHAVE > Janela): tudo num lugar so. Previa desenhada na janela, com
/// rotacao e encaixe (zoom e arrastar) ao vivo, titulo e seta do norte arrastaveis, e botoes para a
/// base, o corredor, a mascara, a espessura e o lugar no papel (esses pedem cliques no desenho: a
/// janela fecha, o comando faz a pergunta e a janela volta com os ajustes que estavam nela).
/// A previa usa a mesma conta de encaixe do desenho (LayoutKeyMap.Encaixe).
/// </summary>
internal static class KeyMapJanela
{
    private const string Mod = "Layouts";

    /// <summary>Ajustes da janela ainda nao aplicados nas pranchas.</summary>
    private sealed class Ajuste
    {
        public double Rot, Zoom = 1, PanX, PanY, TitX = -1, TitY = -1, NorX = -1, NorY = -1;
        public bool Norte, LayersOriginais = true;
        /// <summary>Numeracao das folhas: numero/total proprios do mapa ou nome da aba; total (0 = automatico), algarismos e inicio.</summary>
        public bool NomeAba;
        public int TotalManual, Digitos = 2, Inicio = 1;

        /// <summary>Cor da hachura que marca a folha (ACI e RGB; Rgb -1 = usa o ACI). CorMudou = escolhida nesta janela.</summary>
        public short CorAci = 1;
        public int CorRgb = -1;
        public bool CorMudou;

        /// <summary>Cor RGB da base toda (-1 = cores dos objetos) e por layer.</summary>
        public int CorBase = -1;
        public Dictionary<string, int> CoresLayer = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> TranspLayer = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> EspLayer = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Draw order das layers no bloco (a primeira na frente; vazia = ordem do Model).</summary>
        public List<string> OrdemLayers = new();

        /// <summary>Lineweight dos numeros das folhas, do titulo e da north arrow (null = como esta).</summary>
        public int? EspTexto, EspTitulo, EspNorte;

        /// <summary>Numeros de folha arrastados na previa (nome do layout -> posicao no Model) e pedido de voltar ao padrao.</summary>
        public Dictionary<string, Point2d> Textos = new(StringComparer.OrdinalIgnoreCase);
        public bool LimparTextos;

        /// <summary>"Override with current settings": numeros que voltam a posicao automatica e altura lida do layout (null = nao mexe).</summary>
        public HashSet<string> TextosPadrao = new(StringComparer.OrdinalIgnoreCase);
        public double? FatorTexto;

        /// <summary>Giro dos numeros lido do layout (nome -> angulo no Model) e os que voltam ao angulo automatico.</summary>
        public Dictionary<string, double> Giros = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> GirosPadrao = new(StringComparer.OrdinalIgnoreCase);

        public static Ajuste De(KeyMapConfig c) => new()
        {
            Rot = Normalizar(c.Rotacao), Zoom = Math.Clamp(c.Tamanho, ZoomMin, ZoomMax), PanX = c.PanX, PanY = c.PanY,
            TitX = c.TitX, TitY = c.TitY, NorX = c.NorX, NorY = c.NorY, Norte = c.Norte,
            NomeAba = c.NomeAba, TotalManual = c.TotalManual, Digitos = c.Digitos, Inicio = c.Inicio,
            LayersOriginais = c.LayersOriginais, CorAci = c.CorDestaque, CorRgb = c.CorDestaqueRgb,
            CorBase = c.CorBaseRgb, CoresLayer = new Dictionary<string, int>(c.CoresLayer, StringComparer.OrdinalIgnoreCase),
            TranspLayer = new Dictionary<string, int>(c.TranspLayer, StringComparer.OrdinalIgnoreCase),
            EspLayer = new Dictionary<string, int>(c.EspLayer, StringComparer.OrdinalIgnoreCase),
            OrdemLayers = new List<string>(c.OrdemLayers),
            EspTexto = c.EspTexto, EspTitulo = c.EspTitulo, EspNorte = c.EspNorte
        };

        public void Passar(KeyMapConfig c)
        {
            c.Molde = ""; // a previa (e o que ela aplica) e sempre o mapa gerado, nunca o copiado
            c.Rotacao = Rot; c.Tamanho = Zoom; c.PanX = PanX; c.PanY = PanY;
            c.TitX = TitX; c.TitY = TitY; c.NorX = NorX; c.NorY = NorY; c.Norte = Norte;
            c.NomeAba = NomeAba; c.TotalManual = TotalManual; c.Digitos = Digitos; c.Inicio = Inicio;
            c.LayersOriginais = LayersOriginais;
            c.CorBaseRgb = CorBase;
            c.CoresLayer.Clear();
            foreach (KeyValuePair<string, int> kv in CoresLayer)
                c.CoresLayer[kv.Key] = kv.Value;
            c.TranspLayer.Clear();
            foreach (KeyValuePair<string, int> kv in TranspLayer)
                c.TranspLayer[kv.Key] = kv.Value;
            c.EspLayer.Clear();
            foreach (KeyValuePair<string, int> kv in EspLayer)
                c.EspLayer[kv.Key] = kv.Value;
            c.OrdemLayers.Clear();
            c.OrdemLayers.AddRange(OrdemLayers);
            c.EspTexto = EspTexto;
            c.EspTitulo = EspTitulo;
            c.EspNorte = EspNorte;
            if (LimparTextos)
            {
                c.PosTexto.Clear();
                c.RotTexto.Clear();
                foreach (KeyMapEstilo e in c.Estilos.Values)
                {
                    e.PosTexto.Clear();
                    e.RotTexto.Clear();
                }
            }
            // Giro lido do layout (Override / Copiar de um mapa-chave) vale para todas as pranchas.
            foreach (string nome in GirosPadrao)
            {
                c.RotTexto.Remove(nome);
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.RotTexto.Remove(nome);
            }
            foreach (KeyValuePair<string, double> kv in Giros)
            {
                c.RotTexto[kv.Key] = kv.Value;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.RotTexto[kv.Key] = kv.Value;
            }
            foreach (string nome in TextosPadrao)
            {
                c.PosTexto.Remove(nome);
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.PosTexto.Remove(nome);
            }
            if (FatorTexto is double ft)
            {
                // Altura lida do layout vale para todas as pranchas, inclusive as de aparencia propria.
                c.FatorTexto = ft;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.FatorTexto = ft;
            }
            // Numero arrastado na janela vale para todas as pranchas, inclusive as de aparencia propria.
            foreach (KeyValuePair<string, Point2d> kv in Textos)
            {
                c.PosTexto[kv.Key] = kv.Value;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                    e.PosTexto[kv.Key] = kv.Value;
            }
            if (CorMudou)
            {
                // Cor escolhida na janela vale para todas as pranchas, inclusive as de aparencia propria.
                c.CorDestaque = CorAci;
                c.CorDestaqueRgb = CorRgb;
                foreach (KeyMapEstilo e in c.Estilos.Values)
                {
                    e.CorDestaque = CorAci;
                    e.CorDestaqueRgb = CorRgb;
                }
            }
        }
    }

    private const double ZoomMin = 0.25, ZoomMax = 8;

    /// <summary>Ajustes guardados enquanto a janela fecha para uma pergunta no desenho (mesmo desenho).</summary>
    private static Ajuste? _pendente;
    private static Document? _pendenteDoc;

    /// <summary>Janela aberta (sem travar o AutoCAD nem o explorador de pranchas) e acao pedida por ela.</summary>
    private static KeyMapForm? _aberta;
    private static Document? _abertaDoc;
    private static string _acao = "";

    /// <summary>"Separar por base" continua como estava quando a janela reabre.</summary>
    private static bool _separarPorBase;

    /// <summary>Acao que a janela pediu ao fechar ("Base", "Mascara"...); "" = nenhuma. Le e limpa.</summary>
    public static string TirarAcao()
    {
        string a = _acao;
        _acao = "";
        return a;
    }

    /// <summary>A base ou a mascara mudou: os ajustes guardados voltam ao encaixe automatico (zoom 100 %, centrado).</summary>
    public static void Reenquadrar()
    {
        if (_pendente is null)
            return;
        _pendente.Zoom = 1;
        _pendente.PanX = 0;
        _pendente.PanY = 0;
    }

    /// <summary>
    /// "Espessura", "Area", "Vista") fecham a janela e rodam C3DMAPACHAVE Janela, que pergunta e reabre.
    /// "Espessura", "Area") para o comando executar e reabrir a janela; "" = fechou.
    /// </summary>
    public static void Abrir(Document doc)
    {
        if (_aberta is not null)
        {
            if (ReferenceEquals(_abertaDoc, doc))
            {
                _aberta.Activate();
                return;
            }
            _aberta.Close();
        }
        LayoutKeyMap.DadosPrevia? d = LayoutKeyMap.LerPrevia(doc, out string erro);
        if (d is null)
        {
            doc.Editor.WriteMessage("\n[Mapa-chave] " + erro);
            _pendente = null;
            return;
        }

        KeyMapConfig cfg = d.Cfg;
        Ajuste aj = _pendente is not null && ReferenceEquals(_pendenteDoc, doc) ? _pendente : Ajuste.De(cfg);
        _pendente = null;
        _pendenteDoc = null;

        // Janela no padrao dos dialogos (DEVELOPMENT 8.1): controles em Windows Forms (KeyMapForm); a previa
        // continua a mesma, em WPF, hospedada na janela.
        var borda = new WC.Border { Background = ToolTheme.GraphicBack, BorderBrush = WM.Brushes.Gray, BorderThickness = new SW.Thickness(1) };
        var tela = new WC.Canvas { ClipToBounds = true, Background = WM.Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll, Focusable = true, FocusVisualStyle = null };
        borda.Child = tela;

        var avisos = new List<string>();
        if (!cfg.TemCaixa)
            avisos.Add("Posicao no papel nao definida.");
        if (d.CorredoresSemEscolha > 0)
            avisos.Add("Corredor sem feature lines escolhidas.");
        avisos.Add($"Base: {cfg.Base.Count(i => !i.IsNull && !i.IsErased)} objeto(s), {d.Folhas.Count} folha(s).");
        int[] espessuras = Enum.GetValues(typeof(LineWeight)).Cast<LineWeight>().Select(v => (int)v).Where(v => v >= 0).Distinct().OrderBy(v => v).ToArray();
        var w = new KeyMapForm(new KeyMapFormDados
        {
            Vista = string.IsNullOrEmpty(cfg.VistaVp) ? "Model" : "viewport",
            Resumo = string.Join("  ", avisos),
            TemMascara = cfg.TemMascara,
            LayersOriginais = aj.LayersOriginais,
            SepararPorBase = _separarPorBase,
            Norte = aj.Norte,
            NomeAba = aj.NomeAba,
            PodeAplicar = cfg.TemCaixa,
            Rot = aj.Rot,
            ZoomMin = ZoomMin * 100,
            ZoomMax = ZoomMax * 100,
            GiroViewport = d.GiroViewport is double gv ? Normalizar(gv) : null,
            Total = aj.TotalManual,
            Digitos = aj.Digitos,
            Inicio = aj.Inicio,
            Espessuras = espessuras,
            Ajuda =
                "Conteudo: Base, Corredor, Mascara, Lineweight, Posicao no papel e Vista perguntam no desenho; a janela fecha, pergunta e volta.\n" +
                (cfg.TemCaixa ? "" : "Posicao no papel nao definida: a previa usa uma caixa de 120 x 90.\n") +
                (d.CorredoresSemEscolha > 0 ? "O corredor da base so aparece depois de escolher as feature lines e hachuras em Corredor.\n" : "") +
                "\nCores: marque as layers na lista e use Cor, Transparency, Lineweight ou Originais. Clique no quadrado de cor para trocar so aquela layer. A cor da layer vale sobre a Base toda. Espaco marca as linhas selecionadas.\n" +
                "\nPrevia: arraste o mapa para posicionar e use a roda do mouse para aproximar. " +
                (d.Titulo ? "Arraste tambem o texto MAPA CHAVE, a north arrow e os numeros das folhas.\n" : "Arraste tambem a north arrow e os numeros das folhas (esta prancha esta sem titulo no estilo).\n") +
                "\nOverride with current settings: le o mapa do layout aberto como foi editado a mao (numeros das folhas movidos e altura deles, titulo, north arrow, rotacao) e leva para a previa. Copiar de um mapa-chave: o mesmo, lido do mapa-chave que voce clicar numa prancha. Aplicar nas pranchas leva para todas.\n" +
                "\nAplicar nas pranchas grava e redesenha o mapa em todas as pranchas que o recebem. Apagar mapa-chave apaga o desenho e guarda a configuracao. U desfaz."
        }, borda);

        void LerNumeracao()
        {
            aj.NomeAba = w.NomeAba.Checked;
            aj.TotalManual = w.TotalFixo.Checked ? (int)w.Total.Value : 0;
            aj.Digitos = (int)w.Digitos.Value;
            aj.Inicio = (int)w.Inicio.Value;
        }
        Vista? vista = null;
        bool lendo = false;
        void Redesenhar()
        {
            if (tela.ActualWidth < 10 || tela.ActualHeight < 10)
                return;
            aj.Passar(cfg);
            vista = Desenhar(tela, d, PincelDestaque(aj, 110), (rgb, layer) => aj.CoresLayer.TryGetValue(layer, out int cl) ? cl : aj.CorBase >= 0 ? aj.CorBase : rgb,
                layer => aj.TranspLayer.TryGetValue(layer, out int tp) ? tp : -1, aj.OrdemLayers);
            lendo = true;
            // Barra em meios graus; o campo mostra o angulo exato.
            w.BarraRotacao.Value = Math.Clamp((int)Math.Round(aj.Rot * 2), w.BarraRotacao.Minimum, w.BarraRotacao.Maximum);
            w.Rotacao.Value = (decimal)Math.Clamp(Math.Round(aj.Rot, 2), -180, 180);
            int pct = (int)Math.Round(aj.Zoom * 100);
            w.BarraZoom.Value = Math.Clamp(pct, w.BarraZoom.Minimum, w.BarraZoom.Maximum);
            w.Zoom.Value = Math.Clamp(pct, w.Zoom.Minimum, w.Zoom.Maximum);
            lendo = false;
        }

        void Girar(double graus)
        {
            if (lendo)
                return;
            aj.Rot = Normalizar(graus);
            Redesenhar();
        }
        void Aproximar(double pct)
        {
            if (lendo)
                return;
            aj.Zoom = Math.Clamp(pct / 100.0, ZoomMin, ZoomMax);
            Redesenhar();
        }
        w.BarraRotacao.ValueChanged += (_, _) => Girar(w.BarraRotacao.Value / 2.0);
        w.Rotacao.ValueChanged += (_, _) => Girar((double)w.Rotacao.Value);
        w.BarraZoom.ValueChanged += (_, _) => Aproximar(w.BarraZoom.Value);
        w.Zoom.ValueChanged += (_, _) => Aproximar((double)w.Zoom.Value);
        w.Norte.CheckedChanged += (_, _) => { aj.Norte = w.Norte.Checked; Redesenhar(); };
        w.LayersOriginais.CheckedChanged += (_, _) => aj.LayersOriginais = w.LayersOriginais.Checked;
        void NumeracaoMudou()
        {
            LerNumeracao();
            Redesenhar();
        }
        w.NomeAba.CheckedChanged += (_, _) => NumeracaoMudou();
        w.TotalFixo.CheckedChanged += (_, _) => NumeracaoMudou();
        w.Total.ValueChanged += (_, _) => NumeracaoMudou();
        w.Digitos.ValueChanged += (_, _) => NumeracaoMudou();
        w.Inicio.ValueChanged += (_, _) => NumeracaoMudou();
        void Amostra()
        {
            if (PincelDestaque(aj, 255) is WM.SolidColorBrush sb)
                KeyMapForm.Pintar(w.CorDestaque, (sb.Color.R << 16) | (sb.Color.G << 8) | sb.Color.B);
        }
        Amostra();
        // Cor original de cada layer na previa (primeira encontrada) para o quadradinho.
        var originais = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in d.Linhas.Concat(d.Areas))
            if (!originais.ContainsKey(it.Layer) || originais[it.Layer] < 0)
                originais[it.Layer] = it.Rgb;
        int? Escolher(int atual)
        {
            try
            {
                var dlg = new Autodesk.AutoCAD.Windows.ColorDialog
                {
                    Color = atual >= 0
                        ? Autodesk.AutoCAD.Colors.Color.FromRgb((byte)(atual >> 16), (byte)(atual >> 8), (byte)atual)
                        : Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 7),
                    IncludeByBlockByLayer = false
                };
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return null;
                Autodesk.AutoCAD.Colors.Color c = dlg.Color;
                if (c.IsByAci)
                {
                    var v = c.ColorValue;
                    return (v.R << 16) | (v.G << 8) | v.B;
                }
                return (c.Red << 16) | (c.Green << 8) | c.Blue;
            }
            catch (System.Exception ex)
            {
                w.Status("Cor nao escolhida: " + ex.Message);
                PluginLog.Erro(Mod, "Mapa-chave (janela): escolha de cor falhou", ex);
                return null;
            }
        }
        // Layers de cada objeto da base (para "Separar por base").
        var porOrigem = new SortedDictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in d.Linhas.Concat(d.Areas))
        {
            // Layer de xref (inclusive aninhado dentro de um bloco da base) agrupa pelo xref dela.
            int bar = it.Layer.IndexOf('|');
            string grupo = bar > 0 ? "Xref " + it.Layer.Substring(0, bar) : it.Origem;
            if (!porOrigem.TryGetValue(grupo, out SortedSet<string>? ls))
                porOrigem[grupo] = ls = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            ls.Add(it.Layer);
        }
        // Ordem de desenho que vale agora (a primeira na frente): a escolhida e, depois, as outras layers
        // na ordem do Model (a mais na frente primeiro).
        List<string> OrdemAtual()
        {
            var lista = aj.OrdemLayers.Where(originais.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var ja = new HashSet<string>(lista, StringComparer.OrdinalIgnoreCase);
            lista.AddRange(originais.Keys.Where(l => !ja.Contains(l))
                .OrderByDescending(l => d.PosLayer.TryGetValue(l, out long p) ? p : long.MinValue)
                .ThenBy(l => l, StringComparer.OrdinalIgnoreCase));
            return lista;
        }
        // Linhas da lista na ordem de desenho (a de cima fica na frente). Com "Separar por base": coluna Base, linhas
        // juntas por base, as bases na ordem da layer mais na frente de cada uma e, dentro da base, a ordem de desenho.
        List<(string? Base, string Layer)> Linhas()
        {
            List<string> ordem = OrdemAtual();
            if (!w.SepararPorBase.Checked || porOrigem.Count == 0)
                return ordem.Select(l => ((string?)null, l)).ToList();
            var pos = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < ordem.Count; i++)
                pos[ordem[i]] = i;
            int P(string l) => pos.TryGetValue(l, out int p) ? p : int.MaxValue;
            return porOrigem
                .OrderBy(g => g.Value.Select(P).DefaultIfEmpty(int.MaxValue).Min())
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .SelectMany(g => g.Value.OrderBy(P).Select(l => ((string?)g.Key, l)))
                .ToList();
        }
        void PreencherLista() => w.PreencherLayers(Linhas(), w.SepararPorBase.Checked && porOrigem.Count > 0);
        // Setas de Draw order: mexem as layers marcadas na ordem de desenho (lista de cima = na frente). Com
        // "Separar por base" a lista e a ordem: as setas mexem a layer dentro da base dela e, com a base toda
        // marcada, a base inteira passa pela vizinha. A ordem gravada continua uma lista so de layers.
        void MoverOrdem(int passo, string nomeAcao)
        {
            if (!TemMarcada())
                return;
            var marc = new HashSet<string>(w.Marcadas, StringComparer.OrdinalIgnoreCase);
            List<string> ordem = OrdemAtual();
            bool porBase = w.SepararPorBase.Checked && porOrigem.Count > 0;
            if (passo == int.MinValue)
                ordem = ordem.Where(marc.Contains).Concat(ordem.Where(l => !marc.Contains(l))).ToList();
            else if (passo == int.MaxValue)
                ordem = ordem.Where(l => !marc.Contains(l)).Concat(ordem.Where(marc.Contains)).ToList();
            else if (!porBase)
            {
                if (passo < 0)
                {
                    for (int i = 1; i < ordem.Count; i++)
                        if (marc.Contains(ordem[i]) && !marc.Contains(ordem[i - 1]))
                            (ordem[i - 1], ordem[i]) = (ordem[i], ordem[i - 1]);
                }
                else
                {
                    for (int i = ordem.Count - 2; i >= 0; i--)
                        if (marc.Contains(ordem[i]) && !marc.Contains(ordem[i + 1]))
                            (ordem[i + 1], ordem[i]) = (ordem[i], ordem[i + 1]);
                }
            }
            else
            {
                // Blocos = bases na ordem da lista; dentro do bloco, troca com a vizinha; base toda marcada troca com a base vizinha.
                List<(string Base, List<string> Layers)> blocos = Linhas()
                    .GroupBy(r => r.Base ?? "")
                    .Select(g => (g.Key, g.Select(r => r.Layer).ToList()))
                    .ToList();
                bool Toda(int b) => blocos[b].Layers.All(marc.Contains);
                if (passo < 0)
                {
                    for (int b = 0; b < blocos.Count; b++)
                    {
                        List<string> ls = blocos[b].Layers;
                        if (Toda(b))
                        {
                            if (b > 0 && !Toda(b - 1))
                                (blocos[b - 1], blocos[b]) = (blocos[b], blocos[b - 1]);
                            continue;
                        }
                        for (int i = 1; i < ls.Count; i++)
                            if (marc.Contains(ls[i]) && !marc.Contains(ls[i - 1]))
                                (ls[i - 1], ls[i]) = (ls[i], ls[i - 1]);
                    }
                }
                else
                {
                    for (int b = blocos.Count - 1; b >= 0; b--)
                    {
                        List<string> ls = blocos[b].Layers;
                        if (Toda(b))
                        {
                            if (b < blocos.Count - 1 && !Toda(b + 1))
                                (blocos[b + 1], blocos[b]) = (blocos[b], blocos[b + 1]);
                            continue;
                        }
                        for (int i = ls.Count - 2; i >= 0; i--)
                            if (marc.Contains(ls[i]) && !marc.Contains(ls[i + 1]))
                                (ls[i + 1], ls[i]) = (ls[i], ls[i + 1]);
                    }
                }
                ordem = blocos.SelectMany(x => x.Layers).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
            aj.OrdemLayers = ordem;
            if (porBase)
                aj.OrdemLayers = Linhas().Select(r => r.Layer).Distinct(StringComparer.OrdinalIgnoreCase).ToList(); // ordem = a lista como aparece
            PreencherLista();
            Cores();
            Redesenhar();
            w.Status($"Draw order: {w.Marcadas.Count} layer(s) {nomeAcao}. Falta Aplicar nas pranchas.");
            PluginLog.Info(Mod, $"Mapa-chave (janela): draw order {nomeAcao}{(porBase ? " (separado por base)" : "")} ({string.Join(", ", w.Marcadas)}). Ordem: {string.Join(", ", aj.OrdemLayers.Take(12))}{(aj.OrdemLayers.Count > 12 ? ", ..." : "")}.");
        }
        w.Subir.Click += (_, _) => MoverOrdem(-1, "para a frente");
        w.Descer.Click += (_, _) => MoverOrdem(1, "para tras");
        w.Frente.Click += (_, _) => MoverOrdem(int.MinValue, "bring to front");
        w.Fundo.Click += (_, _) => MoverOrdem(int.MaxValue, "send to back");
        int Original(string nome) => originais.TryGetValue(nome, out int o) ? o : -1;
        bool lendoBase = false;
        int ultimaBase = aj.CorBase;
        void Cores()
        {
            lendoBase = true;
            w.BaseToda.Checked = aj.CorBase >= 0;
            lendoBase = false;
            w.CorBase.Enabled = aj.CorBase >= 0;
            KeyMapForm.Pintar(w.CorBase, aj.CorBase);
            w.AtualizarLayers(nome => (
                aj.CoresLayer.TryGetValue(nome, out int cl) ? cl : aj.CorBase >= 0 ? aj.CorBase : Original(nome),
                aj.TranspLayer.TryGetValue(nome, out int tp) ? tp + " %" : "",
                aj.EspLayer.TryGetValue(nome, out int lw) ? KeyMapForm.Mm(lw) : ""));
        }
        w.CorDaLayer += nome =>
        {
            if (Escolher(aj.CoresLayer.TryGetValue(nome, out int a) ? a : Original(nome)) is not int nova)
                return;
            aj.CoresLayer[nome] = nova;
            Cores();
            Redesenhar();
        };
        w.OriginalDaLayer += nome =>
        {
            aj.CoresLayer.Remove(nome);
            aj.TranspLayer.Remove(nome);
            aj.EspLayer.Remove(nome);
            Cores();
            Redesenhar();
        };
        w.BaseToda.CheckedChanged += (_, _) =>
        {
            if (lendoBase)
                return;
            // Marcou: usa a ultima cor desta janela ou pergunta; cancelou a cor = desmarca de novo.
            if (w.BaseToda.Checked)
                aj.CorBase = ultimaBase >= 0 ? ultimaBase : Escolher(-1) ?? -1;
            else
                aj.CorBase = -1;
            if (aj.CorBase >= 0)
                ultimaBase = aj.CorBase;
            Cores();
            Redesenhar();
        };
        w.CorBase.Click += (_, _) =>
        {
            if (Escolher(aj.CorBase) is not int nova)
                return;
            aj.CorBase = ultimaBase = nova;
            Cores();
            Redesenhar();
        };
        w.SepararPorBase.CheckedChanged += (_, _) =>
        {
            _separarPorBase = w.SepararPorBase.Checked;
            PreencherLista();
            Cores();
            PluginLog.Info(Mod, $"Mapa-chave (janela): separar por base {(_separarPorBase ? "ligado" : "desligado")}: {porOrigem.Count} grupo(s) ({string.Join(", ", porOrigem.Select(g => g.Key + " " + g.Value.Count))}).");
        };
        bool TemMarcada()
        {
            if (w.Marcadas.Count > 0)
                return true;
            w.Status("Marque uma ou mais layers na lista.");
            return false;
        }
        w.CorLayers.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            string primeira = w.Marcadas.First();
            if (Escolher(aj.CoresLayer.TryGetValue(primeira, out int a) ? a : Original(primeira)) is not int nova)
                return;
            foreach (string n in w.Marcadas)
                aj.CoresLayer[n] = nova;
            w.Status($"Cor em {w.Marcadas.Count} layer(s). Falta Aplicar nas pranchas.");
            Cores();
            Redesenhar();
        };
        w.Transparencia.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            int v = (int)w.ValorTransp.Value;
            // 0 % = opaca de proposito (tira a transparencia propria); "Originais" volta a original.
            foreach (string n in w.Marcadas)
                aj.TranspLayer[n] = v;
            w.Status($"Transparency {v} % em {w.Marcadas.Count} layer(s){(v == 0 ? " (opacas)" : "")}. Falta Aplicar nas pranchas.");
            PluginLog.Info(Mod, $"Mapa-chave (janela): transparency {v} % em {string.Join(", ", w.Marcadas)}.");
            Cores();
            Redesenhar();
        };
        w.EspLayers.Click += (_, _) =>
        {
            if (!TemMarcada() || w.ValorEsp.SelectedIndex < 0)
                return;
            int v = espessuras[w.ValorEsp.SelectedIndex];
            foreach (string n in w.Marcadas)
                aj.EspLayer[n] = v;
            w.Status($"Lineweight {KeyMapForm.Mm(v)} mm em {w.Marcadas.Count} layer(s). Falta Aplicar nas pranchas.");
            Cores();
        };
        w.Originais.Click += (_, _) =>
        {
            if (!TemMarcada())
                return;
            foreach (string n in w.Marcadas)
            {
                aj.CoresLayer.Remove(n);
                aj.TranspLayer.Remove(n);
                aj.EspLayer.Remove(n);
            }
            w.Status($"Cor, transparency e lineweight originais em {w.Marcadas.Count} layer(s). Falta Aplicar nas pranchas.");
            Cores();
            Redesenhar();
        };
        // Transparencia original de cada layer (a do objeto/layer, como sai na prancha) para o campo de %.
        var tpOriginal = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in d.Linhas.Concat(d.Areas))
            if (!tpOriginal.TryGetValue(it.Layer, out int t0) || it.Tp > t0)
                tpOriginal[it.Layer] = it.Tp;
        // Clicou numa layer: o campo de % mostra a transparencia dela (a escolhida ou a original).
        w.Layers.SelectedIndexChanged += (_, _) =>
        {
            if (w.Layers.FocusedItem is not { Selected: true, Tag: string nome })
                return;
            int atual = aj.TranspLayer.TryGetValue(nome, out int tpE) ? tpE : tpOriginal.TryGetValue(nome, out int tpO) ? tpO : 0;
            w.ValorTransp.Value = Math.Clamp(atual, (int)w.ValorTransp.Minimum, (int)w.ValorTransp.Maximum);
        };
        PreencherLista();
        Cores();
        w.CorDestaque.Click += (_, _) =>
        {
            try
            {
                var dlg = new Autodesk.AutoCAD.Windows.ColorDialog
                {
                    Color = aj.CorRgb >= 0
                        ? Autodesk.AutoCAD.Colors.Color.FromRgb((byte)(aj.CorRgb >> 16), (byte)(aj.CorRgb >> 8), (byte)aj.CorRgb)
                        : Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aj.CorAci),
                    IncludeByBlockByLayer = false
                };
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return;
                Autodesk.AutoCAD.Colors.Color c = dlg.Color;
                if (c.IsByAci)
                {
                    aj.CorAci = c.ColorIndex;
                    aj.CorRgb = -1;
                }
                else
                {
                    aj.CorRgb = (c.Red << 16) | (c.Green << 8) | c.Blue;
                }
                aj.CorMudou = true;
                Amostra();
                Redesenhar();
            }
            catch (System.Exception ex)
            {
                w.Status("Cor nao escolhida: " + ex.Message);
                PluginLog.Erro(Mod, "Mapa-chave (janela): escolha de cor falhou", ex);
            }
        };
        w.Zero.Click += (_, _) => Girar(0);
        w.Viewport.Click += (_, _) => { if (d.GiroViewport is double g) Girar(g); };
        w.Enquadrar.Click += (_, _) => { aj.Zoom = 1; aj.PanX = 0; aj.PanY = 0; Redesenhar(); };
        w.PosicoesPadrao.Click += (_, _) => { aj.TitX = aj.TitY = aj.NorX = aj.NorY = -1; aj.Textos.Clear(); aj.TextosPadrao.Clear(); aj.Giros.Clear(); aj.GirosPadrao.Clear(); aj.LimparTextos = true; Redesenhar(); };
        // Como "VP overrides > Override with current settings": le o mapa do layout atual como foi editado
        // a mao (numeros movidos, altura dos textos, titulo, north arrow, giro) e leva para a previa;
        // Aplicar nas pranchas grava em todas.
        w.DoLayout.Click += (_, _) =>
        {
            try
            {
                string lay = LayoutManager.Current.CurrentLayout;
                LayoutKeyMap.AjustesDoLayout? lido = LayoutKeyMap.LerAjustesDoLayout(doc, lay, out string msg);
                if (lido is null)
                {
                    w.Status(msg);
                    return;
                }
                Levar(aj, lido);
                Redesenhar();
                w.Status(msg + " Falta Aplicar nas pranchas.");
                PluginLog.Info(Mod, "Mapa-chave (janela): override with current settings. " + msg);
            }
            catch (System.Exception ex)
            {
                w.Status("Falhou: " + ex.Message);
                PluginLog.Erro(Mod, "Mapa-chave (janela): override with current settings falhou", ex);
            }
        };
        // Teclado na previa (depois de clicar nela o foco fica no WPF, fora do KeyDown da janela).
        tela.KeyDown += (_, e) =>
        {
            if (e.Key == System.Windows.Input.Key.F1) { e.Handled = true; w.MostrarAjuda(); }
        };
        tela.SizeChanged += (_, _) => Redesenhar();

        // ---- Mouse na previa: arrastar o mapa, o titulo ou a seta; roda = zoom em torno do cursor.
        int alvo = 0; // 0 nada, 1 mapa, 2 titulo, 3 norte, 4 numero de folha
        string folhaArrastada = "";
        Point2d ultimo = default;
        tela.MouseLeftButtonDown += (_, e) =>
        {
            tela.Focus();
            if (vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            LayoutKeyMap.Encaixe enc = vista.Enc;
            double m = Math.Min(enc.Bw, enc.Bh), alt = m * 0.05, tamN = m * 0.14;
            Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc), pn = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
            LayoutKeyMap.RotuloPrevia? rot = vista.Rotulos.LastOrDefault(r => SobreRotulo(r, p));
            if (aj.Norte && p.GetDistanceTo(pn) < tamN * 0.7)
                alvo = 3;
            else if (rot is not null)
            {
                alvo = 4;
                folhaArrastada = rot.Nome;
            }
            else if (d.Titulo && Math.Abs(p.X - pt.X) < alt * 5 && p.Y < pt.Y + alt * 0.5 && p.Y > pt.Y - alt * 2)
                alvo = 2;
            else
                alvo = 1;
            ultimo = p;
            tela.CaptureMouse();
        };
        tela.MouseMove += (_, e) =>
        {
            if (alvo == 0 || vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            LayoutKeyMap.Encaixe enc = vista.Enc;
            double fx = (p.X - ultimo.X) / Math.Max(1e-9, enc.Bw), fy = (p.Y - ultimo.Y) / Math.Max(1e-9, enc.Bh);
            double x0 = Math.Min(enc.C0.X, enc.C1.X), y0 = Math.Min(enc.C0.Y, enc.C1.Y);
            switch (alvo)
            {
                case 1:
                    aj.PanX = Math.Clamp(aj.PanX + fx, -20, 20);
                    aj.PanY = Math.Clamp(aj.PanY + fy, -20, 20);
                    break;
                case 2:
                {
                    Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc);
                    aj.TitX = Math.Clamp((pt.X - x0) / enc.Bw + fx, 0, 1);
                    aj.TitY = Math.Clamp((pt.Y - y0) / enc.Bh + fy, 0, 1);
                    break;
                }
                case 3:
                {
                    Point2d pn = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
                    aj.NorX = Math.Clamp((pn.X - x0) / enc.Bw + fx, 0, 1);
                    aj.NorY = Math.Clamp((pn.Y - y0) / enc.Bh + fy, 0, 1);
                    break;
                }
                case 4:
                {
                    LayoutKeyMap.RotuloPrevia? rot = vista.Rotulos.FirstOrDefault(r => r.Nome.Equals(folhaArrastada, StringComparison.OrdinalIgnoreCase));
                    if (rot is not null)
                        aj.Textos[folhaArrastada] = enc.Model(new Point2d(rot.Pos.X + p.X - ultimo.X, rot.Pos.Y + p.Y - ultimo.Y));
                    break;
                }
            }
            ultimo = p;
            Redesenhar();
        };
        void Soltar()
        {
            alvo = 0;
            tela.ReleaseMouseCapture();
        }
        tela.MouseLeftButtonUp += (_, _) => Soltar();
        tela.LostMouseCapture += (_, _) => alvo = 0;
        tela.MouseWheel += (_, e) =>
        {
            if (vista is null)
                return;
            Point2d p = vista.Papel(e.GetPosition(tela));
            Point2d noModel = vista.Enc.Model(p);
            aj.Zoom = Math.Clamp(aj.Zoom * Math.Pow(1.1, e.Delta / 120.0), ZoomMin, ZoomMax);
            aj.Passar(cfg);
            // Mantem sob o cursor o mesmo ponto do mapa.
            LayoutKeyMap.Encaixe novo = LayoutKeyMap.Encaixe.De(d.CaixaMin, d.CaixaMax, d.Ext, d.Titulo, cfg);
            Point2d q = novo.Papel(noModel);
            aj.PanX = Math.Clamp(aj.PanX + (p.X - q.X) / Math.Max(1e-9, novo.Bw), -20, 20);
            aj.PanY = Math.Clamp(aj.PanY + (p.Y - q.Y) / Math.Max(1e-9, novo.Bh), -20, 20);
            Redesenhar();
            e.Handled = true;
        };

        // ---- Acoes que pedem cliques no desenho: guarda os ajustes, fecha e o comando reabre.
        void Sair(string qual)
        {
            _acao = qual;
            _pendente = aj;
            _pendenteDoc = doc;
            w.Close();
            // A pergunta roda como comando; ao terminar, o comando reabre a janela.
            doc.SendStringToExecute("\x03\x03" + C3DCommands.Layouts.MapaChave + " Janela ", true, false, true);
            try
            {
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
            }
            catch
            {
                // O comando roda mesmo sem foco.
            }
        }
        w.Base.Click += (_, _) => Sair("Base");
        w.Corredor.Click += (_, _) => Sair("Corredor");
        w.Mascara.Click += (_, _) => Sair("Mascara");
        w.Espessura.Click += (_, _) => Sair("Espessura");
        w.Posicao.Click += (_, _) => Sair("Area");
        w.Vista.Click += (_, _) => Sair("Vista");
        w.DeOutroMapa.Click += (_, _) => Sair("Copiar");

        w.Aplicar.Click += (_, _) =>
        {
            int pranchas = d.Folhas.Count + cfg.Extras.Count;
            // As pranchas seguem a previa: quem tinha aparencia propria (estilo ou mapa copiado com
            // "Copiar do layout atual") passa a usar a da janela (pedido de 21/12/2026: "o do preview e o certo").
            KeyMapConfig lida = LayoutKeyMap.Ler(doc.Database);
            int proprias = lida.Estilos.Count;
            bool comMolde = lida.Molde.Length > 0 || lida.Estilos.Values.Any(e => e.Molde.Length > 0);
            string aviso = proprias > 0 || comMolde
                ? $"\n{(proprias > 0 ? $"{proprias} prancha(s) com aparencia propria" : "O mapa copiado")}{(comMolde ? " (mapa copiado de um layout)" : "")} passa(m) a seguir esta previa."
                : "";
            if (WF.MessageBox.Show(w,
                    $"Redesenhar o mapa-chave nas pranchas (cerca de {pranchas}) igual a previa desta janela?{aviso}\n\nRotacao {aj.Rot:0.##} graus, encaixe {aj.Zoom * 100:0} %{(aj.Norte ? ", com north arrow" : "")}{(cfg.TemMascara ? ", cortado pela mascara" : "")}{(aj.FatorTexto is double fa ? $", altura dos numeros x{fa:0.##}" : "")}.\nAs viewports nao mudam. U (desfazer) volta ao mapa anterior.",
                    "Mapa-chave", WF.MessageBoxButtons.OKCancel, WF.MessageBoxIcon.Question) != WF.DialogResult.OK)
                return;
            try
            {
                LerNumeracao();
                KeyMapConfig atual = LayoutKeyMap.Ler(doc.Database);
                aj.Passar(atual);
                atual.Estilos.Clear();
                atual.Molde = "";
                if (!atual.Automatico)
                    atual.Automatico = true; // depois de apagar, aplicar religa a atualizacao automatica
                LayoutKeyMap.Gravar(doc, atual);
                OpResult r = LayoutKeyMap.Gerar(doc, true);
                w.Status(r.Mensagem);
                PluginLog.Info(Mod, $"Mapa-chave (janela): rotacao {aj.Rot:0.##}, zoom {aj.Zoom:0.##}, desloc. {aj.PanX:0.###};{aj.PanY:0.###}, titulo {aj.TitX:0.###};{aj.TitY:0.###}, norte {aj.Norte} {aj.NorX:0.###};{aj.NorY:0.###}. {r.Mensagem}");
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                w.Status("Falhou: " + ex.Message);
                PluginLog.Erro(Mod, "Mapa-chave (janela): aplicar falhou", ex);
            }
        };

        w.Apagar.Click += (_, _) =>
        {
            if (WF.MessageBox.Show(w,
                    "Apagar o mapa-chave de TODAS as pranchas?\n\nA base, o corredor e a mascara ficam guardados: \"Aplicar nas pranchas\" gera de novo. U (desfazer) tambem volta.",
                    "Mapa-chave", WF.MessageBoxButtons.OKCancel, WF.MessageBoxIcon.Warning) != WF.DialogResult.OK)
                return;
            try
            {
                OpResult r = LayoutKeyMap.Remover(doc);
                w.Status(r.Mensagem);
                w.Aplicar.Enabled = LayoutKeyMap.Ler(doc.Database).TemCaixa;
                PluginLog.Info(Mod, "Mapa-chave (janela): " + r.Mensagem);
                doc.Editor.UpdateScreen();
            }
            catch (System.Exception ex)
            {
                w.Status("Falhou: " + ex.Message);
                PluginLog.Erro(Mod, "Mapa-chave (janela): apagar falhou", ex);
            }
        };

        tela.Loaded += (_, _) => Redesenhar();
        // Sem travar: o explorador de pranchas e o desenho continuam usaveis com a janela aberta.
        void TrocouDesenho(object? _, DocumentCollectionEventArgs e)
        {
            if (!ReferenceEquals(e.Document, doc))
                w.Close();
        }
        void FechandoDesenho(object? _, DocumentCollectionEventArgs e)
        {
            if (ReferenceEquals(e.Document, doc))
                w.Close();
        }
        AcApp.DocumentManager.DocumentActivated += TrocouDesenho;
        AcApp.DocumentManager.DocumentToBeDestroyed += FechandoDesenho;
        w.FormClosed += (_, _) =>
        {
            AcApp.DocumentManager.DocumentActivated -= TrocouDesenho;
            AcApp.DocumentManager.DocumentToBeDestroyed -= FechandoDesenho;
            if (ReferenceEquals(_aberta, w))
            {
                _aberta = null;
                _abertaDoc = null;
            }
            LayoutKeyMap.AvisarMudanca();
        };
        if (_statusAoAbrir.Length > 0)
        {
            w.Status(_statusAoAbrir);
            _statusAoAbrir = "";
        }
        _aberta = w;
        _abertaDoc = doc;
        // Sem guardar posicao pelo AutoCAD: a propria janela lembra tamanho e lugar.
        AcApp.ShowModelessDialog(AcApp.MainWindow.Handle, w, false);
    }

    /// <summary>Leva para a previa o que foi lido de um mapa da prancha (Override / Copiar de um mapa-chave).</summary>
    private static void Levar(Ajuste aj, LayoutKeyMap.AjustesDoLayout lido)
    {
        aj.Rot = Normalizar(lido.Rotacao);
        if (lido.Titulo is Point2d tLido)
        {
            aj.TitX = tLido.X;
            aj.TitY = tLido.Y;
        }
        if (lido.Norte is Point2d nLido)
        {
            aj.NorX = nLido.X;
            aj.NorY = nLido.Y;
        }
        if (lido.FatorTexto is double ftLido)
            aj.FatorTexto = ftLido;
        if (lido.EspTexto is int eTx)
            aj.EspTexto = eTx;
        if (lido.EspTitulo is int eTi)
            aj.EspTitulo = eTi;
        if (lido.EspNorte is int eNo)
            aj.EspNorte = eNo;
        foreach (string nome in lido.NoPadrao)
        {
            aj.Textos.Remove(nome);
            aj.TextosPadrao.Add(nome);
        }
        foreach (KeyValuePair<string, Point2d> kv in lido.Movidos)
        {
            aj.TextosPadrao.Remove(kv.Key);
            aj.Textos[kv.Key] = kv.Value;
        }
        foreach (string nome in lido.GiroPadrao)
        {
            aj.Giros.Remove(nome);
            aj.GirosPadrao.Add(nome);
        }
        foreach (KeyValuePair<string, double> kv in lido.Girados)
        {
            aj.GirosPadrao.Remove(kv.Key);
            aj.Giros[kv.Key] = kv.Value;
        }
    }

    /// <summary>
    /// "Copiar de um mapa-chave" (acao da janela, roda dentro do C3DMAPACHAVE Janela): pede um clique
    /// num mapa-chave de prancha e leva as settings dele para a previa que vai reabrir. Nada muda no
    /// desenho ate "Aplicar nas pranchas".
    /// </summary>
    public static void CopiarDeMapa(Document doc)
    {
        Editor ed = doc.Editor;
        if (_pendente is null || !ReferenceEquals(_pendenteDoc, doc))
        {
            _pendente = Ajuste.De(LayoutKeyMap.Ler(doc.Database));
            _pendenteDoc = doc;
        }
        try
        {
            // Num layout com viewport ativa, o clique pegaria o Model: vai para o papel.
            if (!string.Equals(LayoutManager.Current.CurrentLayout, "Model", StringComparison.OrdinalIgnoreCase)
                && doc.Database.TileMode == false && (short)AcApp.GetSystemVariable("CVPORT") != 1)
                ed.SwitchToPaperSpace();
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso(Mod, "Mapa-chave (janela): nao foi para o papel antes do clique: " + ex.Message);
        }
        var o = new PromptEntityOptions("\nClique o mapa-chave de uma prancha para copiar as settings dele (Enter/Esc volta): ") { AllowNone = true };
        PromptEntityResult r = ed.GetEntity(o);
        if (r.Status != PromptStatus.OK)
        {
            _statusAoAbrir = "Nenhum mapa-chave escolhido.";
            return;
        }
        string? lay = LayoutKeyMap.LayoutDoMapa(doc, r.ObjectId, out string msg);
        LayoutKeyMap.AjustesDoLayout? lido = lay is null ? null : LayoutKeyMap.LerAjustesDoLayout(doc, lay, out msg);
        if (lido is null)
        {
            _statusAoAbrir = msg;
            ed.WriteMessage("\n[Mapa-chave] " + msg);
            PluginLog.Info(Mod, "Mapa-chave (janela): copiar de um mapa-chave: " + msg);
            return;
        }
        Levar(_pendente, lido);
        _statusAoAbrir = msg + " Falta Aplicar nas pranchas.";
        PluginLog.Info(Mod, "Mapa-chave (janela): copiar de um mapa-chave. " + msg);
    }

    /// <summary>Mensagem para a barra de status quando a janela reabre ("" = a padrao).</summary>
    private static string _statusAoAbrir = "";

    private static double Normalizar(double g)
    {
        double r = Math.IEEERemainder(g, 360);
        return Math.Round(r * 100) / 100;
    }

    // ------------------------------------------------------------------
    // Desenho da previa
    // ------------------------------------------------------------------

    private static readonly WM.Brush CorBase = Congelado(WM.Color.FromRgb(200, 200, 200));
    private static readonly WM.Brush CorArea = Congelado(WM.Color.FromArgb(110, 120, 150, 190));
    private static readonly WM.Brush CorFolha = Congelado(WM.Color.FromRgb(240, 200, 80));
    private static readonly WM.Brush CorDestaque = Congelado(WM.Color.FromArgb(90, 230, 70, 70));
    private static readonly WM.Brush CorPapel = Congelado(WM.Color.FromRgb(36, 38, 42));
    private static readonly WM.Brush CorCaixa = Congelado(WM.Color.FromRgb(235, 235, 235));
    private static readonly WM.Brush CorRef = Congelado(WM.Color.FromRgb(120, 120, 120));

    private static WM.Brush Congelado(WM.Color c)
    {
        var b = new WM.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    /// <summary>Cor do desenho (0xRRGGBB) como pincel; cores muito escuras clareiam para aparecer no fundo escuro.</summary>
    private static WM.Brush Pincel(int rgb, byte alfa, WM.Brush padrao)
    {
        if (rgb < 0)
        {
            // Sem cor propria: cor padrao da previa, com a transparencia pedida.
            if (alfa != 255 && padrao is WM.SolidColorBrush sb)
                return Congelado(WM.Color.FromArgb((byte)(sb.Color.A * alfa / 255), sb.Color.R, sb.Color.G, sb.Color.B));
            return padrao;
        }
        byte r = (byte)(rgb >> 16), g = (byte)(rgb >> 8), b = (byte)rgb;
        if (r < 60 && g < 60 && b < 60)
            r = g = b = 200;
        return Congelado(WM.Color.FromArgb(alfa, r, g, b));
    }

    /// <summary>Como a previa foi desenhada: encaixe usado e conversao tela -> papel (para o mouse).</summary>
    private sealed class Vista
    {
        public LayoutKeyMap.Encaixe Enc = null!;
        public double W, H, E;
        public Point2d Meio;
        public List<LayoutKeyMap.RotuloPrevia> Rotulos = new();

        public Point2d Papel(SW.Point t) => new(Meio.X + (t.X - W / 2) / E, Meio.Y - (t.Y - H / 2) / E);
    }

    /// <summary>Pincel com a cor do destaque (RGB ou ACI convertido).</summary>
    private static WM.Brush PincelDestaque(Ajuste aj, byte alfa)
    {
        try
        {
            if (aj.CorRgb >= 0)
                return Congelado(WM.Color.FromArgb(alfa, (byte)(aj.CorRgb >> 16), (byte)(aj.CorRgb >> 8), (byte)aj.CorRgb));
            var v = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, aj.CorAci).ColorValue;
            return Congelado(WM.Color.FromArgb(alfa, v.R, v.G, v.B));
        }
        catch (System.Exception)
        {
            return CorDestaque;
        }
    }

    private static Vista Desenhar(WC.Canvas tela, LayoutKeyMap.DadosPrevia d, WM.Brush destaque, Func<int, string, int> cor, Func<string, int> transp, IReadOnlyList<string> ordem)
    {
        tela.Children.Clear();
        KeyMapConfig cfg = d.Cfg;
        Point2d c0 = d.CaixaMin, c1 = d.CaixaMax;
        var enc = LayoutKeyMap.Encaixe.De(c0, c1, d.Ext, d.Titulo, cfg);

        // Papel -> tela: o lugar (caixa) e fixo e ocupa a previa; o mapa se mexe dentro dele.
        var mid = new Point2d((c0.X + c1.X) / 2, (c0.Y + c1.Y) / 2);
        double W = tela.ActualWidth, H = tela.ActualHeight, mg = 24;
        double e = Math.Min((W - 2 * mg) / Math.Max(1e-9, enc.Bw), (H - 2 * mg) / Math.Max(1e-9, enc.Bh));
        SW.Point Tela(Point2d p) => new(W / 2 + (p.X - mid.X) * e, H / 2 - (p.Y - mid.Y) * e);
        SW.Point Mod2Tela(Point2d p) => Tela(enc.Papel(p));

        SW.Point ta = Tela(c0), tb2 = Tela(c1);
        var caixaRet = new SW.Rect(ta, tb2);
        tela.Children.Add(Retangulo(ta, tb2, CorCaixa, CorPapel, false));

        // Corte igual ao do desenho: so aparece o que esta dentro do lugar e, havendo, da mascara.
        WM.Geometry recorte = new WM.RectangleGeometry(caixaRet);
        if (cfg.TemMascara)
        {
            WM.Geometry masc = Geometria(new[] { cfg.Mascara.ToArray() }, Mod2Tela, fechado: true, preencher: true);
            recorte = new WM.CombinedGeometry(WM.GeometryCombineMode.Intersect, recorte, masc);
            // Contorno da mascara so na previa (tracejado), para ver onde ela corta; nao vai para a prancha.
            tela.Children.Add(new WS.Path { Data = masc, Stroke = CorRef, StrokeThickness = 1, StrokeDashArray = new WM.DoubleCollection { 4, 3 }, Clip = new WM.RectangleGeometry(caixaRet), IsHitTestVisible = false });
        }

        var baseGrupo = new WC.Canvas { Width = W, Height = H, Clip = recorte, IsHitTestVisible = false };
        // Mesma transparencia da prancha: a escolhida na janela para a layer ou, sem escolha, a do proprio
        // objeto (ou da layer dele). Antes as areas saiam sempre meio transparentes na previa e opacas na prancha.
        byte Alfa(int tp) => (byte)Math.Round(255 * (100 - Math.Clamp(tp, 0, 90)) / 100.0);
        int Tp(string layer, int proprio) => transp(layer) is int t && t >= 0 ? t : proprio;
        // Draw order igual ao do bloco: layers fora da lista atras (areas e depois linhas, como antes); as da
        // lista por cima, da ultima para a primeira (a primeira fica na frente).
        var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int ri = 0; ri < ordem.Count; ri++)
            rank.TryAdd(ordem[ri], ri);
        int Camada(string layer) => rank.TryGetValue(layer, out int r) ? r : int.MaxValue;
        foreach (int camada in d.Areas.Select(a => Camada(a.Layer)).Concat(d.Linhas.Select(l => Camada(l.Layer))).Distinct().OrderByDescending(c => c))
        {
            foreach (var g in d.Areas.Where(a => Camada(a.Layer) == camada).GroupBy(a => (Cor: cor(a.Rgb, a.Layer), Tp: Tp(a.Layer, a.Tp))))
                baseGrupo.Children.Add(new WS.Path { Data = Geometria(g.Select(a => a.Pts), Mod2Tela, true, true), Fill = Pincel(g.Key.Cor, Alfa(g.Key.Tp), CorArea) });
            foreach (var g in d.Linhas.Where(l => Camada(l.Layer) == camada).GroupBy(l => (Cor: cor(l.Rgb, l.Layer), Tp: Tp(l.Layer, l.Tp))))
                baseGrupo.Children.Add(new WS.Path { Data = Geometria(g.Select(l => l.Pts), Mod2Tela, false, false), Stroke = Pincel(g.Key.Cor, Alfa(g.Key.Tp), CorBase), StrokeThickness = 0.9 });
        }

        // Folhas: contorno de todas; destaque da folha do layout atual.
        foreach ((string nome, List<Point2d[]> regioes) in d.Folhas)
        {
            bool atual = nome.Equals(d.LayoutAtual, StringComparison.OrdinalIgnoreCase);
            // Folha atual: um destaque por regiao, como a prancha (uma hachura por viewport). Numa geometria so,
            // a regra par/impar deixava vazio onde duas regioes se sobrepoem.
            foreach (Point2d[][] parte in atual ? regioes.Select(r => new[] { r }) : new[] { regioes.ToArray() })
                baseGrupo.Children.Add(new WS.Path
                {
                    Data = Geometria(parte, Mod2Tela, true, atual),
                    Stroke = CorFolha,
                    StrokeThickness = 1,
                    Fill = atual ? destaque : null
                });
        }
        tela.Children.Add(baseGrupo);

        // Numeros das folhas, onde vao sair na prancha (arrastaveis para desencavalar).
        List<LayoutKeyMap.RotuloPrevia> rotulos = LayoutKeyMap.RotulosPrevia(d, cfg, enc);
        foreach (LayoutKeyMap.RotuloPrevia r in rotulos)
        {
            var tb = new WC.TextBlock { Text = r.Texto, Foreground = CorCaixa, FontSize = Math.Max(5, r.Alt * e * 1.3), TextAlignment = SW.TextAlignment.Center, IsHitTestVisible = false, ToolTip = r.Nome };
            tb.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point ponto = Tela(r.Pos); // ponto de insercao = centro da base do texto
            WC.Canvas.SetLeft(tb, ponto.X - tb.DesiredSize.Width / 2);
            WC.Canvas.SetTop(tb, ponto.Y - tb.DesiredSize.Height);
            tb.RenderTransform = new WM.RotateTransform(-r.Ang * 180 / Math.PI, tb.DesiredSize.Width / 2, tb.DesiredSize.Height);
            tela.Children.Add(tb);
        }

        // Titulo (ponto = topo-centro do texto, como no desenho).
        double bw = enc.Bw, bh = enc.Bh, m = Math.Min(bw, bh);
        if (d.Titulo)
        {
            double alt = m * 0.05;
            Point2d pt = LayoutKeyMap.PosTitulo(cfg, enc);
            var tb = new WC.TextBlock { Text = "MAPA CHAVE", Foreground = CorCaixa, FontSize = Math.Max(6, alt * e * 1.3), IsHitTestVisible = false };
            tb.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point topo = Tela(pt);
            WC.Canvas.SetLeft(tb, topo.X - tb.DesiredSize.Width / 2);
            WC.Canvas.SetTop(tb, topo.Y);
            tela.Children.Add(tb);
            SW.Point l0 = Tela(new Point2d(pt.X - Math.Min(bw * 0.31, alt * 7), pt.Y - alt * 1.45));
            SW.Point l1 = Tela(new Point2d(pt.X + Math.Min(bw * 0.31, alt * 7), pt.Y - alt * 1.45));
            tela.Children.Add(new WS.Line { X1 = l0.X, Y1 = l0.Y, X2 = l1.X, Y2 = l1.Y, Stroke = CorCaixa, StrokeThickness = 1, IsHitTestVisible = false });
        }

        // Seta do norte: mesma posicao e tamanho do desenho, girada com o mapa.
        if (cfg.Norte)
        {
            double tam = m * 0.14;
            Point2d centro = LayoutKeyMap.PosNorte(cfg, enc, d.Titulo);
            double a = enc.Ang;
            Point2d R(double x, double y) => new(centro.X + (x * Math.Cos(a) - y * Math.Sin(a)) * tam, centro.Y + (x * Math.Sin(a) + y * Math.Cos(a)) * tam);
            var seta = new[] { R(0, 0.39), R(0.09, -0.1), R(0, 0), R(-0.09, -0.1) };
            tela.Children.Add(new WS.Path { Data = Geometria(new[] { seta }, Tela, true, true), Fill = CorCaixa, Stroke = CorCaixa, StrokeThickness = 1, IsHitTestVisible = false });
            var n = new WC.TextBlock { Text = "N", Foreground = CorCaixa, FontSize = Math.Max(7, tam * 0.16 * e), FontWeight = SW.FontWeights.Bold, IsHitTestVisible = false };
            n.Measure(new SW.Size(double.PositiveInfinity, double.PositiveInfinity));
            SW.Point pn = Tela(R(0, 0.47));
            WC.Canvas.SetLeft(n, pn.X - n.DesiredSize.Width / 2);
            WC.Canvas.SetTop(n, pn.Y - n.DesiredSize.Height / 2);
            n.RenderTransform = new WM.RotateTransform(-a * 180 / Math.PI, n.DesiredSize.Width / 2, n.DesiredSize.Height / 2);
            tela.Children.Add(n);
        }
        return new Vista { Enc = enc, W = W, H = H, E = e, Meio = mid, Rotulos = rotulos };
    }

    /// <summary>Clique (papel) em cima do numero de folha: na faixa do texto, no giro dele.</summary>
    private static bool SobreRotulo(LayoutKeyMap.RotuloPrevia r, Point2d p)
    {
        double dx = p.X - r.Pos.X, dy = p.Y - r.Pos.Y, c = Math.Cos(-r.Ang), sn = Math.Sin(-r.Ang);
        double x = dx * c - dy * sn, y = dx * sn + dy * c;
        string[] linhas = r.Texto.Split('\n');
        double meiaLarg = Math.Max(1, linhas.Max(l => l.Length)) * r.Alt * 0.45 + r.Alt * 0.3;
        return Math.Abs(x) <= meiaLarg && y >= -r.Alt * 0.4 && y <= r.Alt * (1.5 * linhas.Length + 0.2);
    }

    private static WS.Rectangle Retangulo(SW.Point a, SW.Point b, WM.Brush borda, WM.Brush? fundo, bool tracejado)
    {
        var r = new WS.Rectangle
        {
            Width = Math.Abs(b.X - a.X),
            Height = Math.Abs(b.Y - a.Y),
            Stroke = borda,
            StrokeThickness = 1,
            Fill = fundo
        };
        if (tracejado)
            r.StrokeDashArray = new WM.DoubleCollection { 4, 3 };
        WC.Canvas.SetLeft(r, Math.Min(a.X, b.X));
        WC.Canvas.SetTop(r, Math.Min(a.Y, b.Y));
        return r;
    }

    private static WM.Geometry Geometria(IEnumerable<Point2d[]> listas, Func<Point2d, SW.Point> f, bool fechado, bool preencher)
    {
        var g = new WM.StreamGeometry { FillRule = WM.FillRule.EvenOdd };
        using (WM.StreamGeometryContext ctx = g.Open())
        {
            foreach (Point2d[] p in listas)
            {
                if (p.Length < 2)
                    continue;
                ctx.BeginFigure(f(p[0]), preencher, fechado);
                ctx.PolyLineTo(p.Skip(1).Select(f).ToList(), true, false);
            }
        }
        g.Freeze();
        return g;
    }
}
