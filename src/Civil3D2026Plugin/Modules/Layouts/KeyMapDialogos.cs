using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using SW = System.Windows;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>Valores iniciais da janela do mapa-chave (sem tipos do AutoCAD).</summary>
internal sealed class KeyMapFormDados
{
    public string Vista = "Model", Resumo = "", Ajuda = "";
    public bool TemMascara, LayersOriginais = true, SepararPorBase, Norte, NomeAba, PodeAplicar = true;
    public double Rot, ZoomMin = 25, ZoomMax = 800;
    public double? GiroViewport;
    public int Total, Digitos = 2, Inicio = 1;

    /// <summary>Espessuras de linha em centesimos de mm.</summary>
    public int[] Espessuras = Array.Empty<int>();
}

/// <summary>
/// Janela do mapa-chave no padrao do docs/DEVELOPMENT.md §8.1 (pedido do Heyvid em 19/12/2026): so os
/// controles, em Windows Forms nativo. A previa interativa e o elemento WPF de KeyMapJanela, hospedado num
/// ElementHost que estica com a janela. Nao toca em nada do AutoCAD: quem liga os eventos e KeyMapJanela.
/// </summary>
internal sealed class KeyMapForm : WF.Form
{
    private static readonly CultureInfo Cult = CultureInfo.CurrentCulture;

    public readonly WF.Button Base, Corredor, Mascara, Espessura, Posicao, Vista;
    public readonly WF.CheckBox LayersOriginais, BaseToda, Todas, SepararPorBase, Norte, TotalFixo;
    public readonly WF.Button CorDestaque, CorBase, CorLayers, Transparencia, EspLayers, Originais, Subir, Descer, Frente, Fundo;
    public readonly WF.NumericUpDown ValorTransp, Rotacao, Zoom, Total, Digitos, Inicio;
    public readonly WF.ComboBox ValorEsp;
    public readonly WF.ListView Layers;
    public readonly WF.TrackBar BarraRotacao, BarraZoom;
    public readonly WF.Button Zero, Viewport, Enquadrar, PosicoesPadrao, DoLayout, DeOutroMapa;
    public readonly WF.RadioButton NumeroTotal, NomeAba;
    public readonly WF.Button Aplicar, Apagar, Fechar;

    /// <summary>Clique no quadrado de cor da linha ou "Cor..." no menu dela.</summary>
    public event Action<string>? CorDaLayer;

    /// <summary>"Original" no menu da linha.</summary>
    public event Action<string>? OriginalDaLayer;

    /// <summary>Layers com a caixa marcada: os botoes de cor, transparencia e espessura valem para elas.</summary>
    public HashSet<string> Marcadas { get; } = new(StringComparer.OrdinalIgnoreCase);

    private readonly WF.ToolTip _dicas = new() { AutoPopDelay = 20000 };
    private readonly WF.ImageList _amostras = new() { ColorDepth = WF.ColorDepth.Depth32Bit, ImageSize = new SD.Size(22, 14) };
    private readonly WF.TableLayoutPanel _lado, _rodape;
    private readonly WF.Label _status;
    private readonly string _ajuda;
    private bool _lendo;

    /// <summary>Coluna Base visivel ("Separar por base").</summary>
    private bool _mostrarBase;

    /// <summary>
    /// Ligado ate a janela aparecer: ao criar a lista, o Windows avisa ItemChecked item a item com a colecao
    /// ainda incompleta (linhas nulas) - so depois disso a marcacao vale (19/12/2026).
    /// </summary>
    private bool _carregando = true;

    /// <summary>Tamanho e lugar da ultima janela: ela fecha e reabre a cada pergunta no desenho.</summary>
    private static SD.Rectangle? _ultimo;

    public KeyMapForm(KeyMapFormDados d, SW.UIElement previa)
    {
        _ajuda = d.Ajuda;
        Text = "Mapa-chave";
        Font = new SD.Font("Segoe UI", 9f);
        AutoScaleDimensions = new SD.SizeF(96f, 96f);
        AutoScaleMode = WF.AutoScaleMode.Dpi;
        FormBorderStyle = WF.FormBorderStyle.Sizable;
        SizeGripStyle = WF.SizeGripStyle.Show;
        MaximizeBox = MinimizeBox = false;
        HelpButton = true;
        ShowIcon = ShowInTaskbar = false;
        StartPosition = WF.FormStartPosition.Manual;
        Padding = new WF.Padding(8);
        KeyPreview = true;

        // ---- Conteudo
        Base = Botao("Base...", "Objetos do Model que formam o mapa. A janela fecha para a selecao e volta em seguida.");
        Corredor = Botao("Corredor...", "Feature lines e hachuras do corredor que entram no mapa.");
        Mascara = Botao("Mascara...", (d.TemMascara ? "Mascara definida. " : "") + "So o que esta dentro do contorno aparece, e o mapa se encaixa nele.");
        Espessura = Botao("Lineweight...", "Espessura das linhas da base e do contorno das folhas.");
        Posicao = Botao("Posicao no papel...", "Dois cantos no papel: a regiao da prancha onde o mapa fica, igual em todas.");
        Vista = Botao("Vista: " + d.Vista + "...", "Vista que a base copia: Model ou uma viewport. Layers desligadas ou congeladas nela ficam fora do mapa e as cores trocadas na viewport valem.");
        var gBotoes = Tabela(3);
        foreach (WF.Button b in new[] { Base, Corredor, Mascara, Espessura, Posicao, Vista })
        {
            b.Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right;
            gBotoes.Controls.Add(b);
        }
        LayersOriginais = Caixa("Layers e cores originais", d.LayersOriginais, "Marcado: cada objeto fica na layer e na cor dele. Desmarcado: tudo na layer MAPA_CHAVE_BASE, com a cor dela.");

        // ---- Cores
        CorDestaque = Quadro("Cor da hachura que marca a folha da prancha.");
        BaseToda = Caixa("Base toda", false, "Marcado: uma cor para toda a base. Desmarcado: cores dos objetos.");
        CorBase = Quadro("Cor da base toda.");
        var lCores = Linha(Rotulo("Destaque da folha", "Cor da hachura que marca a folha da prancha."), CorDestaque, BaseToda, CorBase);
        Todas = Caixa("Todas", false, "Marca ou desmarca todas as layers da lista.");
        SepararPorBase = Caixa("Separar por base", d.SepararPorBase, "Mostra a coluna Base (xref, bloco, corredor de onde a layer vem) e ordena por ela. Clique na celula Base para marcar todas as layers daquela base. A cor continua valendo para a layer inteira.");
        Layers = new WF.ListView
        {
            View = WF.View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
            MultiSelect = true,
            HeaderStyle = WF.ColumnHeaderStyle.Nonclickable,
            SmallImageList = _amostras,
            ShowItemToolTips = true,
            Dock = WF.DockStyle.Fill,
            MinimumSize = new SD.Size(0, 90),
            Margin = new WF.Padding(3, 2, 3, 2)
        };
        Layers.Columns.Add("Layer");
        Layers.Columns.Add("Base");
        Layers.Columns.Add("Transparency");
        Layers.Columns.Add("Lineweight");
        Dica(Layers, "Marque as layers e use os botoes abaixo. A ordem da lista e o Draw order: a de cima fica na frente. Clique no quadrado de cor para trocar so aquela layer; na celula Base, marca todas as layers daquela base.");
        CorLayers = Botao("Cor...", "Cor das layers marcadas.");
        Originais = Botao("Originais", "Volta a cor, a transparencia e a espessura originais das layers marcadas.");
        ValorTransp = Numero(0, 90, 50, 0, 48, "Transparencia em %: 0 = opaca, 90 = quase invisivel. Ao clicar numa layer da lista, mostra a dela.");
        Transparencia = Botao("Transparency", "Aplica o % ao lado nas layers marcadas (0 = opacas). A previa mostra como sai na prancha. Originais volta a transparencia original.");
        ValorEsp = Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, FlatStyle = WF.FlatStyle.System, Width = 56, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 2, 3, 2) }, "Espessura em mm.");
        foreach (int v in d.Espessuras)
            ValorEsp.Items.Add(Mm(v));
        if (ValorEsp.Items.Count > 0)
            ValorEsp.SelectedIndex = Math.Max(0, Array.IndexOf(d.Espessuras, 35));
        EspLayers = Botao("Lineweight", "Aplica a espessura nas layers marcadas. Vale sobre a da base toda.");
        Subir = Botao("▲", "Draw order: as layers marcadas sobem uma posicao (mais para a frente). A lista mostra as layers na ordem de desenho: a de cima fica na frente.");
        Descer = Botao("▼", "Draw order: as layers marcadas descem uma posicao (mais para tras).");
        Frente = Botao("Bring to front", "Draw order: as layers marcadas vao para o topo da lista (na frente de todas).");
        Fundo = Botao("Send to back", "Draw order: as layers marcadas vao para o fim da lista (atras de todas).");
        foreach (WF.Button b in new[] { Subir, Descer })
            b.MinimumSize = new SD.Size(28, 0);

        // ---- Rotacao e encaixe
        BarraRotacao = Barra(-360, 360, 90, 30, "Gira o mapa no papel (anti-horario). Setas do teclado: 0,5 grau.");
        Rotacao = Numero(-180, 180, d.Rot, 2, 64, "Angulo em graus, anti-horario.");
        Zero = Botao("0", "Norte do Model para cima.");
        Zero.MinimumSize = new SD.Size(28, 0);
        Viewport = Botao("Viewport", d.GiroViewport is double g ? $"Gira o mapa como a maior viewport do layout atual ({g:0.##} graus)." : "Abra um layout com viewport de planta para usar o giro dela.");
        Viewport.Enabled = d.GiroViewport.HasValue;
        BarraZoom = Barra((int)d.ZoomMin, (int)d.ZoomMax, 100, 10, "Aproxima ou afasta o mapa. 100 % = mapa (ou mascara) inteiro no lugar.");
        Zoom = Numero(d.ZoomMin, d.ZoomMax, 100, 0, 64, "Encaixe em %. 100 % = mapa (ou mascara) inteiro no lugar.");
        Enquadrar = Botao("Enquadrar", "Mapa inteiro e centrado no lugar.");
        var gMov = new WF.TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        gMov.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        gMov.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        gMov.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        gMov.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        gMov.Controls.Add(Rotulo("Rotacao", "Graus, anti-horario."), 0, 0);
        gMov.Controls.Add(BarraRotacao, 1, 0);
        gMov.Controls.Add(Rotacao, 2, 0);
        gMov.Controls.Add(Linha(Zero, Viewport), 3, 0);
        gMov.Controls.Add(Rotulo("Encaixe %", "100 % = mapa (ou mascara) inteiro no lugar."), 0, 1);
        gMov.Controls.Add(BarraZoom, 1, 1);
        gMov.Controls.Add(Zoom, 2, 1);
        gMov.Controls.Add(Linha(Enquadrar), 3, 1);
        Norte = Caixa("North arrow", d.Norte, "Seta do norte no mapa, girada junto com ele.");
        PosicoesPadrao = Botao("Posicoes padrao", "Titulo no topo, north arrow no canto superior direito e numeros das folhas na posicao automatica.");
        DoLayout = Botao("Override with current settings", "Le o mapa-chave do layout aberto como foi editado a mao: posicao e altura dos numeros das folhas, posicao do titulo e da north arrow e rotacao. A previa mostra o resultado; Aplicar nas pranchas leva para todas. U desfaz.");
        DeOutroMapa = Botao("Copiar de um mapa-chave", "Clique o mapa-chave de qualquer prancha: posicao e altura dos numeros das folhas, titulo, north arrow e rotacao dele vao para a previa. Aplicar nas pranchas leva para todas. U desfaz.");

        // ---- Numeracao das folhas
        NumeroTotal = Opcao("Numero e total", !d.NomeAba, "Numera as folhas do mapa em sequencia, na ordem das abas (01/06). Independe da numeracao do carimbo (NP).");
        NomeAba = Opcao("Nome da aba", d.NomeAba, "Cada folha mostra o nome da aba do layout.");
        Digitos = Numero(1, 4, Math.Clamp(d.Digitos, 1, 4), 0, 40, "1 = 1/4, 2 = 01/04, 3 = 001/004.");
        Inicio = Numero(0, 9999, Math.Clamp(d.Inicio, 0, 9999), 0, 52, "Numero da primeira folha.");
        TotalFixo = Caixa("Total", d.Total > 0, "Marcado: total digitado. Desmarcado: automatico (numero da ultima folha do mapa).");
        Total = Numero(1, 9999, Math.Clamp(d.Total, 1, 9999), 0, 52, "Total de folhas depois da barra.");
        void Habilitar()
        {
            Digitos.Enabled = Inicio.Enabled = TotalFixo.Enabled = NumeroTotal.Checked;
            Total.Enabled = NumeroTotal.Checked && TotalFixo.Checked;
        }
        NumeroTotal.CheckedChanged += (_, _) => Habilitar();
        TotalFixo.CheckedChanged += (_, _) => Habilitar();
        Habilitar();

        // ---- Montagem: lateral (a lista de layers estica) + previa + rodape
        var cores = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        cores.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        void NaCores(WF.Control c, bool estica = false)
        {
            cores.RowStyles.Add(estica ? new WF.RowStyle(WF.SizeType.Percent, 100f) : new WF.RowStyle(WF.SizeType.AutoSize));
            cores.Controls.Add(c, 0, cores.RowStyles.Count - 1);
        }
        NaCores(lCores);
        NaCores(Linha(Todas, SepararPorBase));
        NaCores(Layers, true);
        NaCores(Linha(CorLayers, Originais));
        NaCores(Linha(Rotulo("Draw order", "Ordem das layers dentro do mapa-chave: a de cima da lista fica na frente. Vale na previa e nas pranchas (Aplicar nas pranchas)."), Subir, Descer, Frente, Fundo));
        NaCores(Linha(ValorTransp, Transparencia, ValorEsp, EspLayers));

        _lado = new WF.TableLayoutPanel { ColumnCount = 1, Dock = WF.DockStyle.Fill, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(8, 0, 0, 0) };
        _lado.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        void NoLado(string titulo, bool estica, params WF.Control[] cs)
        {
            _lado.RowStyles.Add(estica ? new WF.RowStyle(WF.SizeType.Percent, 100f) : new WF.RowStyle(WF.SizeType.AutoSize));
            _lado.Controls.Add(Grupo(titulo, cs), 0, _lado.RowStyles.Count - 1);
        }
        NoLado("Conteudo", false, gBotoes, LayersOriginais);
        NoLado("Cores", true, cores);
        NoLado("Posicao", false, gMov, Linha(Norte, PosicoesPadrao), Linha(DoLayout), Linha(DeOutroMapa));
        NoLado("Numeracao das folhas", false, Linha(NumeroTotal, NomeAba),
            Linha(Rotulo("Algarismos", "1 = 1/4, 2 = 01/04, 3 = 001/004."), Digitos, Rotulo("Inicio", "Numero da primeira folha."), Inicio, TotalFixo, Total));

        var host = new System.Windows.Forms.Integration.ElementHost { Dock = WF.DockStyle.Fill, Child = previa, TabStop = false, Margin = new WF.Padding(0) };

        _status = new WF.Label { Text = d.Resumo, AutoEllipsis = true, AutoSize = false, Dock = WF.DockStyle.Fill, TextAlign = SD.ContentAlignment.MiddleLeft, Margin = new WF.Padding(0) };
        _dicas.SetToolTip(_status, d.Resumo);
        Apagar = Botao("Apagar mapa-chave", "Apaga o mapa-chave de todas as pranchas. Base, corredor e mascara ficam guardados. U desfaz.");
        Aplicar = Botao("Aplicar nas pranchas", "Grava os ajustes e redesenha o mapa-chave em todas as pranchas que o recebem. U desfaz.");
        Aplicar.Enabled = d.PodeAplicar;
        Fechar = Botao("Fechar", "Fecha sem aplicar o que ainda nao foi aplicado.");
        Fechar.MinimumSize = new SD.Size(80, 0);
        _rodape = new WF.TableLayoutPanel { ColumnCount = 4, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 8, 0, 0) };
        _rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        _rodape.Controls.Add(_status, 0, 0);
        int col = 1;
        foreach (WF.Button b in new[] { Apagar, Aplicar, Fechar })
        {
            _rodape.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
            _rodape.Controls.Add(b, col++, 0);
        }

        var raiz = new WF.TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        raiz.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        raiz.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        raiz.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        raiz.Controls.Add(host, 0, 0);
        raiz.Controls.Add(_lado, 1, 0);
        raiz.Controls.Add(_rodape, 0, 1);
        raiz.SetColumnSpan(_rodape, 2);
        Controls.Add(raiz);

        LigarLista();

        // Sem AcceptButton: Enter confirma o numero digitado (a previa muda) e nao deve abrir o "Aplicar".
        // Janela sem modo: F1 tratado no KeyDown (o laco de mensagens e o do AutoCAD).
        // Esc nao fecha (decisao do Heyvid, 19/12/2026): so Fechar ou o X.
        Fechar.Click += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == WF.Keys.F1) { e.Handled = e.SuppressKeyPress = true; MostrarAjuda(); }
        };
        HelpButtonClicked += (_, e) => { e.Cancel = true; MostrarAjuda(); };
        Load += (_, _) => AjustarTamanho();
        Shown += (_, _) => _carregando = false;
        FormClosed += (_, _) =>
        {
            if (WindowState == WF.FormWindowState.Normal)
                _ultimo = Bounds;
            _dicas.Dispose();
            _amostras.Dispose();
        };
    }

    public void MostrarAjuda() => WF.MessageBox.Show(this, _ajuda, Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);

    public void Status(string texto)
    {
        _status.Text = texto;
        _dicas.SetToolTip(_status, texto);
    }

    /// <summary>Cor do quadrado (0xRRGGBB; -1 = sem cor).</summary>
    public static void Pintar(WF.Button quadro, int rgb) =>
        quadro.BackColor = rgb < 0 ? SD.SystemColors.Control : SD.Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);

    public static string Mm(int centesimos) => (centesimos / 100.0).ToString("0.00", Cult);

    // ---------------------------------------------------------------- lista de layers

    /// <summary>
    /// Monta as linhas na ordem dada (a de cima fica na frente no Draw order). Com base (Separar por base), cada
    /// linha mostra na coluna Base o objeto de origem; a mesma layer pode aparecer em mais de uma base.
    /// </summary>
    public void PreencherLayers(IEnumerable<(string? Base, string Layer)> linhas, bool mostrarBase)
    {
        _lendo = true;
        _mostrarBase = mostrarBase;
        Layers.BeginUpdate();
        Layers.Items.Clear();
        Layers.Groups.Clear();
        // Base numa coluna propria (pedido de 21/12/2026), nao ListViewGroup nem linha de titulo: dentro do AutoCAD
        // os grupos do ListView nao aparecem. Clique na celula Base marca/desmarca todas as layers daquela base.
        foreach ((string? b, string n) in linhas)
            Layers.Items.Add(new WF.ListViewItem(new[] { n, b ?? "", "", "" }) { Tag = n, Checked = Marcadas.Contains(n), ToolTipText = b is null ? n : n + "\nBase: " + b });
        Layers.EndUpdate();
        _lendo = false;
        AcertarTodas();
        AjustarColunas();
    }

    /// <summary>Cor, transparencia e espessura de cada linha, sem perder a rolagem nem a marcacao.</summary>
    public void AtualizarLayers(Func<string, (int Rgb, string Transp, string Esp)> valor)
    {
        Layers.BeginUpdate();
        foreach (WF.ListViewItem it in Itens())
        {
            if (it.Tag is not string nome)
                continue;
            (int rgb, string transp, string esp) = valor(nome);
            string chave = Amostra(rgb);
            if (it.ImageKey != chave) it.ImageKey = chave;
            if (it.SubItems[2].Text != transp) it.SubItems[2].Text = transp;
            if (it.SubItems[3].Text != esp) it.SubItems[3].Text = esp;
        }
        Layers.EndUpdate();
        AjustarColunas();
    }

    private string Amostra(int rgb)
    {
        string chave = rgb < 0 ? "sem" : rgb.ToString("X6", CultureInfo.InvariantCulture);
        if (_amostras.Images.ContainsKey(chave))
            return chave;
        var bmp = new SD.Bitmap(_amostras.ImageSize.Width, _amostras.ImageSize.Height);
        using (SD.Graphics gr = SD.Graphics.FromImage(bmp))
        {
            gr.Clear(SD.Color.Transparent);
            var r = new SD.Rectangle(1, 1, bmp.Width - 4, bmp.Height - 3);
            if (rgb >= 0)
            {
                using var b = new SD.SolidBrush(SD.Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255));
                gr.FillRectangle(b, r);
            }
            gr.DrawRectangle(SD.Pens.Gray, r);
        }
        _amostras.Images.Add(chave, bmp);
        return chave;
    }

    /// <summary>Marca (ou desmarca) todas as layers de uma base, em todas as linhas em que aparecem.</summary>
    public void MarcarBase(string nomeBase, bool marcar)
    {
        var nomes = new HashSet<string>(Itens()
            .Where(i => i.Tag is string && i.SubItems[1].Text.Equals(nomeBase, StringComparison.OrdinalIgnoreCase))
            .Select(i => (string)i.Tag!), StringComparer.OrdinalIgnoreCase);
        _lendo = true;
        foreach (WF.ListViewItem it in Itens())
            if (it.Tag is string n && nomes.Contains(n) && it.Checked != marcar)
                it.Checked = marcar;
        _lendo = false;
        foreach (string n in nomes)
            if (marcar) Marcadas.Add(n); else Marcadas.Remove(n);
        AcertarTodas();
    }

    private bool BaseMarcada(string nomeBase) => Itens()
        .Where(i => i.SubItems[1].Text.Equals(nomeBase, StringComparison.OrdinalIgnoreCase)).All(i => i.Checked);

    private void LigarLista()
    {
        Layers.ItemChecked += (_, e) =>
        {
            if (_lendo || _carregando || e.Item?.Tag is not string nome)
                return;
            if (e.Item.Checked) Marcadas.Add(nome); else Marcadas.Remove(nome);
            // Mesma layer em outra base: marca junto.
            _lendo = true;
            foreach (WF.ListViewItem it in Itens())
                if (!ReferenceEquals(it, e.Item) && nome.Equals(it.Tag as string, StringComparison.OrdinalIgnoreCase) && it.Checked != e.Item.Checked)
                    it.Checked = e.Item.Checked;
            _lendo = false;
            AcertarTodas();
        };
        // Espaco com varias linhas selecionadas: marca/desmarca todas elas.
        Layers.KeyDown += (_, e) =>
        {
            if (e.KeyCode == WF.Keys.A && e.Control)
            {
                foreach (WF.ListViewItem it in Itens())
                    it.Selected = true;
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == WF.Keys.Space && Layers.SelectedItems.Count > 1)
            {
                bool marcar = !Layers.SelectedItems[0].Checked;
                foreach (WF.ListViewItem it in Layers.SelectedItems)
                    it.Checked = marcar;
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        Todas.CheckedChanged += (_, _) =>
        {
            if (_lendo)
                return;
            _lendo = true;
            Marcadas.Clear();
            foreach (WF.ListViewItem it in Itens())
            {
                it.Checked = Todas.Checked;
                if (Todas.Checked && it.Tag is string n)
                    Marcadas.Add(n);
            }
            _lendo = false;
        };

        string? alvo = null, alvoBase = null;
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Cor...", null, (_, _) => { if (alvo is not null) CorDaLayer?.Invoke(alvo); });
        menu.Items.Add("Original", null, (_, _) => { if (alvo is not null) OriginalDaLayer?.Invoke(alvo); });
        var sep = new WF.ToolStripSeparator();
        var marcarBase = new WF.ToolStripMenuItem("Marcar as layers desta base", null, (_, _) => { if (alvoBase is not null) MarcarBase(alvoBase, true); });
        var desmarcarBase = new WF.ToolStripMenuItem("Desmarcar as layers desta base", null, (_, _) => { if (alvoBase is not null) MarcarBase(alvoBase, false); });
        menu.Items.AddRange(new WF.ToolStripItem[] { sep, marcarBase, desmarcarBase });
        menu.Opening += (_, e) =>
        {
            WF.ListViewItem? f = Layers.FocusedItem is { Selected: true } fi ? fi : null;
            alvo = f?.Tag as string;
            alvoBase = f is not null && _mostrarBase && f.SubItems[1].Text.Length > 0 ? f.SubItems[1].Text : null;
            sep.Visible = marcarBase.Visible = desmarcarBase.Visible = alvoBase is not null;
            e.Cancel = alvo is null;
        };
        Layers.ContextMenuStrip = menu;
        Layers.MouseUp += (_, e) =>
        {
            if (e.Button != WF.MouseButtons.Left || WF.Control.ModifierKeys != WF.Keys.None)
                return;
            WF.ListViewHitTestInfo h = Layers.HitTest(e.Location);
            if (h.Location == WF.ListViewHitTestLocations.Image && h.Item?.Tag is string n)
                CorDaLayer?.Invoke(n);
            else if (_mostrarBase && h.Item is not null && h.SubItem is not null && h.Item.SubItems.IndexOf(h.SubItem) == 1 && h.SubItem.Text.Length > 0)
                MarcarBase(h.SubItem.Text, !BaseMarcada(h.SubItem.Text)); // clique na celula Base: marca/desmarca a base toda
        };
        Layers.Resize += (_, _) => AjustarColunas();
    }

    private void AcertarTodas()
    {
        _lendo = true;
        var layers = Itens().Where(i => i.Tag is string).ToList();
        Todas.Checked = layers.Count > 0 && layers.All(i => i.Checked);
        _lendo = false;
    }

    /// <summary>
    /// Linhas da lista sem as nulas: enquanto o Windows cria a lista (ou muda o tamanho dela antes de a janela
    /// aparecer) a colecao pode devolver linhas nulas, e AjustarColunas caia com NullReferenceException (2.214.3).
    /// </summary>
    private IEnumerable<WF.ListViewItem> Itens()
    {
        int n = Layers.Items.Count;
        for (int i = 0; i < n && i < Layers.Items.Count; i++)
        {
            WF.ListViewItem? it;
            try
            {
                it = Layers.Items[i];
            }
            catch (Exception ex) when (ex is NullReferenceException or ArgumentOutOfRangeException)
            {
                it = null; // lista sendo montada pelo Windows
            }
            if (it is not null && it.SubItems.Count >= 4)
                yield return it;
        }
    }

    /// <summary>Base, Transparency e Lineweight na largura do conteudo/titulo; Layer ocupa o resto. Base so com "Separar por base".</summary>
    private void AjustarColunas()
    {
        // Chamado no Resize da lista, que o Windows dispara tambem enquanto cria/recria a lista (DPI, outro monitor),
        // com linhas ainda nulas: na 2.214.3 a janela caia com NullReferenceException aqui. Nada de erro nesse meio
        // tempo: a largura das colunas e acertada de novo no proximo Resize/atualizacao.
        if (_ajustandoColunas || Layers is null || Layers.RecreatingHandle || Layers.Columns.Count < 4 || Layers.Font is null)
            return;
        _ajustandoColunas = true;
        try
        {
            AjustarColunasAgora();
        }
        catch (Exception ex) when (ex is NullReferenceException or ArgumentOutOfRangeException or InvalidOperationException)
        {
            try { Civil3D2026Plugin.Infrastructure.PluginLog.Aviso("Layouts", "Mapa-chave (janela): largura das colunas da lista nao ajustada agora (" + ex.GetType().Name + "): " + ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()); } catch { }
        }
        finally
        {
            _ajustandoColunas = false;
        }
    }

    private bool _ajustandoColunas;

    private void AjustarColunasAgora()
    {
        int resto = Layers.ClientSize.Width;
        for (int i = 1; i < 4; i++)
        {
            int w = WF.TextRenderer.MeasureText(Layers.Columns[i].Text, Layers.Font).Width + 14;
            if (i == 1)
            {
                w = 0;
                if (_mostrarBase)
                {
                    w = WF.TextRenderer.MeasureText(Layers.Columns[1].Text, Layers.Font).Width + 14;
                    foreach (WF.ListViewItem it in Itens())
                        w = Math.Max(w, WF.TextRenderer.MeasureText(it.SubItems[1].Text, Layers.Font).Width + 14);
                    w = Math.Min(w, Math.Max(80, Layers.ClientSize.Width / 3));
                }
            }
            if (Layers.Columns[i].Width != w)
                Layers.Columns[i].Width = w;
            resto -= w;
        }
        resto = Math.Max(resto, 100);
        if (Layers.Columns[0].Width != resto)
            Layers.Columns[0].Width = resto;
    }

    // ---------------------------------------------------------------- tamanho

    private void AjustarTamanho()
    {
        float esc = DeviceDpi / 96f;
        SD.Size lado = _lado.GetPreferredSize(SD.Size.Empty);
        int rodape = _rodape.GetPreferredSize(SD.Size.Empty).Height + _rodape.Margin.Vertical;
        int fixoW = lado.Width + _lado.Margin.Horizontal + Padding.Horizontal, fixoH = rodape + Padding.Vertical;
        int bordaW = Width - ClientSize.Width, bordaH = Height - ClientSize.Height;
        MinimumSize = new SD.Size(fixoW + (int)(280 * esc) + bordaW, lado.Height + fixoH + bordaH);

        SD.Rectangle tela = (_ultimo is SD.Rectangle u0 ? WF.Screen.FromRectangle(u0) : WF.Screen.FromPoint(WF.Cursor.Position)).WorkingArea;
        if (_ultimo is SD.Rectangle u)
        {
            Bounds = new SD.Rectangle(
                Math.Max(tela.Left, Math.Min(u.X, tela.Right - u.Width)), Math.Max(tela.Top, Math.Min(u.Y, tela.Bottom - u.Height)), u.Width, u.Height);
            return;
        }
        // Lista com umas dez linhas de layers; a previa fica quase quadrada.
        int linhas = Math.Clamp(Layers.Items.Count, 4, 10);
        int h = lado.Height + fixoH + Math.Max(0, linhas * (Layers.Font.Height + 4) + Layers.Font.Height + 12 - Layers.MinimumSize.Height);
        int w = fixoW + (int)(600 * esc);
        ClientSize = new SD.Size(Math.Min(w, (int)(tela.Width * 0.9)), Math.Min(h, (int)(tela.Height * 0.8)));
        Location = new SD.Point(tela.Left + (tela.Width - Width) / 2, tela.Top + (tela.Height - Height) / 2);
    }

    // ---------------------------------------------------------------- fabricas

    private T Dica<T>(T c, string dica) where T : WF.Control
    {
        _dicas.SetToolTip(c, dica);
        return c;
    }

    private WF.Button Botao(string texto, string dica) =>
        Dica(new WF.Button { Text = texto, AutoSize = true, FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 2, 3, 2) }, dica);

    private WF.Button Quadro(string dica)
    {
        var b = new WF.Button { Size = new SD.Size(30, 18), FlatStyle = WF.FlatStyle.Flat, UseVisualStyleBackColor = false, Cursor = WF.Cursors.Hand, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(0, 4, 14, 4), AccessibleName = dica };
        b.FlatAppearance.BorderColor = SD.Color.Gray;
        return Dica(b, dica);
    }

    private WF.CheckBox Caixa(string texto, bool marcada, string dica) =>
        Dica(new WF.CheckBox { Text = texto, Checked = marcada, AutoSize = true, FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 3, 6, 3) }, dica);

    private WF.RadioButton Opcao(string texto, bool marcada, string dica) =>
        Dica(new WF.RadioButton { Text = texto, Checked = marcada, AutoSize = true, FlatStyle = WF.FlatStyle.System, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 3, 6, 3) }, dica);

    private WF.Label Rotulo(string texto, string dica) =>
        Dica(new WF.Label { Text = texto, AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 4, 4, 4) }, dica);

    private WF.NumericUpDown Numero(double min, double max, double valor, int casas, int largura, string dica) =>
        Dica(new WF.NumericUpDown
        {
            Minimum = (decimal)min, Maximum = (decimal)max, DecimalPlaces = casas,
            Value = (decimal)Math.Clamp(valor, min, max), Width = largura, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 2, 3, 2)
        }, dica);

    private WF.TrackBar Barra(int min, int max, int marcas, int salto, string dica) =>
        Dica(new WF.TrackBar { Minimum = min, Maximum = max, TickFrequency = marcas, SmallChange = 1, LargeChange = salto, AutoSize = false, Height = 28, Width = 110, Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right, Margin = new WF.Padding(0) }, dica);

    private static WF.TableLayoutPanel Tabela(int colunas)
    {
        var t = new WF.TableLayoutPanel { ColumnCount = colunas, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        for (int i = 0; i < colunas; i++)
            t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f / colunas));
        return t;
    }

    private static WF.FlowLayoutPanel Linha(params WF.Control[] cs)
    {
        WF.FlowLayoutPanel f = DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, cs);
        f.Anchor = WF.AnchorStyles.Left;
        return f;
    }

    private static WF.GroupBox Grupo(string titulo, WF.Control[] cs)
    {
        var g = new WF.GroupBox { Text = titulo, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Padding = new WF.Padding(6, 3, 6, 4), Margin = new WF.Padding(0, 0, 0, 6) };
        var t = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        foreach (WF.Control c in cs)
        {
            bool enche = cs.Length == 1;
            t.RowStyles.Add(enche ? new WF.RowStyle(WF.SizeType.Percent, 100f) : new WF.RowStyle(WF.SizeType.AutoSize));
            if (c is WF.TableLayoutPanel)
                c.Dock = WF.DockStyle.Fill;
            t.Controls.Add(c, 0, t.RowStyles.Count - 1);
        }
        g.Controls.Add(t);
        return g;
    }
}

/// <summary>Janela "Corredor no mapa-chave": codes de ponto, link e shape para marcar (sem tipos do AutoCAD).</summary>
internal sealed class KeyMapCorredorDialogo
{
    public DialogoNativo D { get; }
    public WF.ListView Pontos { get; }
    public WF.ListView Links { get; }
    public WF.ListView Shapes { get; }

    public KeyMapCorredorDialogo(List<string> corredores, List<string> pontos, List<string> links, List<string> shapes,
        ICollection<string> mPontos, ICollection<string> mLinks, ICollection<string> mShapes)
    {
        D = new DialogoNativo("Corredor no mapa-chave",
            "Marque os codes do corredor que entram no mapa-chave.\n\n" +
            "Feature lines: linhas pelos codes de ponto (bordos, eixo, meio-fio).\n" +
            "Links e Shapes: hachura em planta na largura de cada link ou shape do code.\n\n" +
            "A escolha vale para todos os corredores da base. Cada code vai para uma layer propria (MAPA_CHAVE_FL_, MAPA_CHAVE_LINK_, MAPA_CHAVE_SHAPE_): cor e transparencia se ajustam pela layer.\n\n" +
            "Espaco marca ou desmarca as linhas selecionadas (Shift/Ctrl).",
            "Usar no mapa", "Guarda a escolha e desenha o corredor na base do mapa-chave.");
        string nomes = string.Join(", ", corredores);
        D.NoRodape(D.Dica(new WF.Label { Text = nomes, AutoEllipsis = true, AutoSize = false, Width = 200, Height = 18 }, (corredores.Count == 1 ? "Corredor: " : "Corredores: ") + nomes));

        var grade = new WF.TableLayoutPanel { ColumnCount = 3, RowCount = 2, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        grade.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        grade.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
        int maior = Math.Max(pontos.Count, Math.Max(links.Count, shapes.Count));
        WF.ListView Coluna(int col, string titulo, string dica, List<string> codes, ICollection<string> marcados)
        {
            WF.ListView lv = D.Dica(D.ListaMarcar(titulo), dica);
            foreach (string c in codes)
                lv.Items.Add(new WF.ListViewItem(c) { Checked = marcados.Contains(c) });
            DialogoNativo.AjustarLista(lv, 18, Math.Min(maior, 18));
            lv.MinimumSize = new SD.Size(Math.Max(lv.MinimumSize.Width, 150), Math.Max(lv.MinimumSize.Height, 120));
            lv.Dock = WF.DockStyle.Fill;
            lv.Resize += (_, _) => lv.Columns[0].Width = Math.Max(60, lv.ClientSize.Width);
            WF.CheckBox todos = D.Caixa("Todos", codes.Count > 0 && codes.All(marcados.Contains), "Marca ou desmarca todos os codes da coluna.");
            todos.Enabled = codes.Count > 0;
            // Ate a janela aparecer, o ItemChecked chega com a lista incompleta (ver KeyMapForm._carregando).
            bool lendo = true;
            D.Form.Shown += (_, _) => lendo = false;
            todos.CheckedChanged += (_, _) =>
            {
                if (lendo)
                    return;
                lendo = true;
                foreach (WF.ListViewItem it in lv.Items)
                    it.Checked = todos.Checked;
                lendo = false;
            };
            lv.ItemChecked += (_, _) =>
            {
                if (lendo)
                    return;
                lendo = true;
                todos.Checked = lv.Items.Count > 0 && lv.Items.Cast<WF.ListViewItem>().All(i => i.Checked);
                lendo = false;
            };
            grade.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f / 3));
            grade.Controls.Add(lv, col, 0);
            grade.Controls.Add(todos, col, 1);
            return lv;
        }
        Pontos = Coluna(0, "Feature lines", "Linhas pelos codes de ponto (bordos, eixo, meio-fio).", pontos, mPontos);
        Links = Coluna(1, "Links", "Hachura em planta da largura de cada link do code (pista, calcada).", links, mLinks);
        Shapes = Coluna(2, "Shapes", "Hachura em planta da largura de cada shape do code.", shapes, mShapes);
        D.Esticar(grade);
    }
}
