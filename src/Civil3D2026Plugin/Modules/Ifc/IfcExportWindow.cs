using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using SD = System.Drawing;
using WF = System.Windows.Forms;
using CivilCorridor = Autodesk.Civil.DatabaseServices.Corridor;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.CorridorTools.MFRebaixo;
using Civil3D2026Plugin.UI.Common;

namespace Civil3D2026Plugin.Modules.Ifc;

/// <summary>
/// Janela do C3DIFC: arquivo de saída (lembrado), o que exportar em árvore com caixas de marcar
/// (corredores, eixos, lombofaixas por peça e por travessia, superfícies, redes, objetos escolhidos no desenho),
/// opções e as classes IFC (janela própria, sem arquivo de texto). Tudo fica gravado no JSON do projeto.
/// 19/11/2026: "Selecionar no desenho" marca a caixa do que já está na lista (eixo, corredor, superfície, rede);
/// caixa marcada = sai no IFC (eixo marcado sai mesmo com o corredor desmarcado).
/// </summary>
internal sealed class IfcExportWindow : WF.Form
{
    // Resultado (lido pelo comando depois que a janela fecha com Exportar).
    public string IfcPath { get; private set; } = "";
    public List<ObjectId> Ids { get; } = new();
    public List<ObjectId> Rebuild { get; } = new();
    public string Selection { get; private set; } = "";

    private readonly Document _doc;
    private readonly string _criteriaPath;
    private readonly IfcCriteria _c;
    private readonly HashSet<ObjectId> _manual = new();

    /// <summary>Caixa de marcar de um item da arvore (imagem de estado do TreeNode: vazia, marcada, parcial).</summary>
    private sealed class Caixa
    {
        public WF.TreeNode No = null!;
        private bool? _valor = false;
        public event Action? Click;

        public bool? IsChecked
        {
            get => _valor;
            set
            {
                _valor = value;
                if (No is not null)
                    No.StateImageIndex = value == true ? 1 : value == false ? 0 : 2;
            }
        }

        /// <summary>So para manter a logica antiga: o estado parcial e desenhado pela imagem.</summary>
        public bool IsThreeState { get; set; }

        public void Clicar()
        {
            IsChecked = IsChecked != true;
            Click?.Invoke();
        }
    }

    private sealed class Node
    {
        public string Key = "";
        public string Label = "";
        public List<ObjectId> Ids = new();
        public Caixa Box = new();
        public List<Node> Children = new();
        public string Kind = "";
        public bool IsReference;
        public bool OutOfDate;
        public string Extra = "";
        public string Detail = "";
        /// <summary>Quantidade de um item que ainda nao tem objeto no desenho (trechos de pavimentacao).</summary>
        public int Qtd;
    }

    private readonly List<Node> _roots = new();
    private readonly WF.TreeView _tree = new();
    private readonly WF.TextBox _file = new();
    private readonly WF.TextBox _project = new();
    private readonly WF.TextBox _site = new();
    private readonly WF.ComboBox _axes = new() { DropDownStyle = WF.ComboBoxStyle.DropDownList };
    private readonly WF.ComboBox _refs = new() { DropDownStyle = WF.ComboBoxStyle.DropDownList };
    private readonly WF.CheckBox _simple = new();
    private readonly WF.CheckBox _fixShapes = new();
    private readonly WF.CheckBox _rebaixos = new();
    private readonly WF.CheckBox _basePoint = new();
    private readonly WF.TextBox _epsg = new();
    private readonly WF.Label _baseInfo = new();
    private readonly WF.CheckBox _baseDwg = new();
    private readonly WF.TextBox _layers = new();
    private readonly WF.Label _status = new();
    private readonly WF.ToolTip _tips = new() { AutoPopDelay = 20000 };
    private bool _syncing;

    public IfcExportWindow(Document doc, IfcCriteria criteria, string criteriaPath, IEnumerable<ObjectId> pickfirst)
    {
        _doc = doc;
        _c = criteria;
        _criteriaPath = criteriaPath;
        foreach (string h in _c.ManuaisHandles)
        {
            if (TryHandle(h, out ObjectId id))
                _manual.Add(id);
        }
        Text = "Exportar IFC 4.3";
        Font = new SD.Font("Segoe UI", 9f);
        AutoScaleMode = WF.AutoScaleMode.Dpi;
        AutoScaleDimensions = new SD.SizeF(96f, 96f);
        FormBorderStyle = WF.FormBorderStyle.Sizable;
        SizeGripStyle = WF.SizeGripStyle.Show;
        MaximizeBox = false;
        MinimizeBox = false;
        HelpButton = true;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = WF.FormStartPosition.CenterScreen;
        Padding = new WF.Padding(8);
        LogView.Atalho(this, "IFC");
        BuildUi();
        _file.Text = _c.SuggestedIfc(doc.Database.Filename);
        Fill();
        List<ObjectId> pick = pickfirst.ToList();
        if (pick.Count > 0)
            ApplyPicked(pick);
        Load += (_, _) => AjustarTamanho();
    }

    /// <summary>Tamanho inicial: opcoes inteiras e a arvore com ate ~22 linhas (limitado a 90% x 85% da tela).</summary>
    private void AjustarTamanho()
    {
        SD.Rectangle tela = WF.Screen.FromControl(this).WorkingArea;
        int linhas = Math.Min(Math.Max(_tree.GetNodeCount(true), 12), 22);
        int arvore = linhas * _tree.ItemHeight + 8;
        int outros = ClientSize.Height - _tree.Height;
        int w = Math.Max(ClientSize.Width, 640);
        ClientSize = new SD.Size(Math.Min(w, (int)(tela.Width * 0.9)), Math.Min(outros + arvore, (int)(tela.Height * 0.85)));
        MinimumSize = new SD.Size(Math.Min(Width, 600), Math.Min(Height, 480));
        Location = new SD.Point(tela.Left + (tela.Width - Width) / 2, tela.Top + (tela.Height - Height) / 2);
    }

    // ------------------------------------------------------------------
    // Interface
    // ------------------------------------------------------------------

    private void BuildUi()
    {
        string ajuda =
            "Exporta para IFC 4.3 o que estiver marcado na arvore (caixa marcada = sai no IFC; eixo marcado sai mesmo com o corredor desmarcado). " +
            "As escolhas ficam gravadas no projeto IFC deste desenho.\n\n" +
            "Alinhamentos: os dos corredores marcados entram pela regra (Eixos centrais: sem bordos, offsets e retornos de esquina); cada um pode ser alterado na lista.\n" +
            "Referencias externas: corredores vindos de outro desenho por data shortcut; em geral sao exportados no desenho de origem.\n\n" +
            "Simplificar grelhas: chapa com o mesmo contorno e espessura (arquivo bem menor).\n" +
            "Corrigir pecas cortadas: pecas omitidas pela exportacao da Autodesk em curvas fechadas recebem a geometria do solido do corredor.\n" +
            "Rebaixos separados: cada rebaixo do MFREBAIXO sai como elemento proprio (property set C3D_REBAIXO).\n" +
            "Ponto base e SRC: marcador PONTO BASE (IFC Project Base Point do desenho) e o codigo EPSG; o DWG do ponto base e gravado ao lado do IFC.\n\n" +
            "Selecionar no desenho: marca o que ja esta na lista; o resto entra em Outros objetos. Nada no desenho e alterado.\n\nCtrl+Shift+L abre o log.";
        HelpButtonClicked += (_, e) => { e.Cancel = true; WF.MessageBox.Show(this, ajuda, Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information); };
        HelpRequested += (_, e) => { e.Handled = true; WF.MessageBox.Show(this, ajuda, Text, WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information); };

        var top = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 0, 0, 6) };
        top.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        top.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        void Row(string label, WF.Control el, string tip)
        {
            int r = top.RowCount++;
            top.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
            var l = new WF.Label { Text = label, AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 6, 8, 3) };
            _tips.SetToolTip(l, tip);
            if (el is not WF.FlowLayoutPanel and not WF.TableLayoutPanel)
                _tips.SetToolTip(el, tip);
            el.Margin = new WF.Padding(3, 3, 3, 3);
            if (el is WF.TextBox or WF.TableLayoutPanel)
                el.Dock = WF.DockStyle.Fill;
            else
                el.Anchor = WF.AnchorStyles.Left;
            top.Controls.Add(l, 0, r);
            top.Controls.Add(el, 1, r);
        }
        WF.CheckBox Caixa(WF.CheckBox cb, string texto)
        {
            cb.Text = texto;
            cb.AutoSize = true;
            return cb;
        }

        var fileRow = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = WF.Padding.Empty };
        fileRow.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        fileRow.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        _file.Dock = WF.DockStyle.Fill;
        _file.MinimumSize = new SD.Size(380, 0);
        _tips.SetToolTip(_file, "Arquivo IFC de saida. O ultimo usado neste desenho e lembrado.");
        WF.Button browse = Button("Procurar...", Browse, "Escolher a pasta e o nome do arquivo IFC.");
        fileRow.Controls.Add(_file, 0, 0);
        fileRow.Controls.Add(browse, 1, 0);
        Row("Arquivo", fileRow, "Arquivo IFC de saida. O ultimo usado neste desenho e lembrado.");
        Row("Projeto", _project, "Nome do projeto no IFC (IfcProject).");
        Row("Local", _site, "Nome do local da obra no IFC (IfcSite).");
        _axes.Items.AddRange(new object[] { "Eixos centrais", "Todos", "Nenhum" });
        _axes.Width = 160;
        _axes.SelectedIndexChanged += (_, _) => { if (!_syncing) ApplyAxisRule(); };
        Row("Alinhamentos", _axes, "Alinhamentos dos corredores marcados automaticamente. Eixos centrais: sem bordos, offsets e retornos de esquina. Cada um pode ser alterado na lista.");
        _refs.Items.AddRange(new object[] { "Excluir", "Perguntar", "Incluir" });
        _refs.Width = 160;
        _refs.SelectedIndexChanged += (_, _) => { if (!_syncing) ApplyReferenceRule(); };
        Row("Data shortcuts", _refs, "Corredores vindos de outro desenho por data shortcut (referencias externas). Em geral sao exportados no desenho de origem.");

        Caixa(_simple, "Simplificar grelhas");
        _tips.SetToolTip(_simple, "Exporta as grelhas como chapa com o mesmo contorno e espessura. Reduz bastante o tamanho do arquivo; o desenho nao e alterado.");
        Caixa(_fixShapes, "Corrigir pecas cortadas");
        _tips.SetToolTip(_fixShapes, "A exportacao da Autodesk omite trechos de pecas em curvas fechadas (secoes que se cruzam). Essas pecas recebem a geometria do solido do corredor, gerado sem alterar o desenho. Classe, nome e propriedades nao mudam.");
        Caixa(_rebaixos, "Rebaixos separados");
        _tips.SetToolTip(_rebaixos, "Cada rebaixo do MFREBAIXO (entre as estacas de inicio e fim, com as rampas) sai como elemento proprio da guia e da sarjeta, com o property set C3D_REBAIXO. O desenho nao e alterado.");
        Row("Opcoes", DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, _simple, _fixShapes, _rebaixos), "Opcoes da exportacao.");

        Caixa(_basePoint, "Ponto base e SRC");
        _tips.SetToolTip(_basePoint, "Inclui o marcador vermelho PONTO BASE (ponta da piramide no ponto, com coordenadas no property set FDX_PontoBase) e grava o SRC com o codigo EPSG. O ponto e o IFC Project Base Point do desenho (Set IFC Base Point).");
        var lEpsg = new WF.Label { Text = "EPSG", AutoSize = true, Margin = new WF.Padding(12, 6, 3, 3) };
        _epsg.Width = 60;
        _tips.SetToolTip(_epsg, "Codigo EPSG do sistema de coordenadas. 31983 = SIRGAS 2000 / UTM 23S; 31982 = 22S; 31981 = 21S.");
        _tips.SetToolTip(lEpsg, "Codigo EPSG do sistema de coordenadas. 31983 = SIRGAS 2000 / UTM 23S; 31982 = 22S; 31981 = 21S.");
        Caixa(_baseDwg, "DWG do ponto base");
        _tips.SetToolTip(_baseDwg, "Grava ao lado do IFC o arquivo \"<nome do IFC> - PONTO BASE.dwg\", so com o ponto base em coordenadas reais (layer PONTO_BASE). Para usar, insira em 0,0,0.");
        _baseInfo.AutoSize = true;
        _baseInfo.ForeColor = SD.SystemColors.GrayText;
        _baseInfo.Margin = new WF.Padding(12, 6, 3, 3);
        foreach (WF.Control x in new WF.Control[] { _basePoint, _epsg, _baseDwg })
            x.Margin = new WF.Padding(3, 3, 3, 3);
        Row("Georreferenciamento", DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, _basePoint, lEpsg, _epsg, _baseDwg, _baseInfo), "Ponto base do projeto no IFC.");

        _tree.CheckBoxes = false;
        _tree.StateImageList = ImagensCaixa();
        _tree.Dock = WF.DockStyle.Fill;
        _tree.HideSelection = false;
        _tree.ShowNodeToolTips = true;
        _tree.MinimumSize = new SD.Size(0, 160);
        _tree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == WF.MouseButtons.Left && _tree.HitTest(e.Location).Location == WF.TreeViewHitTestLocations.StateImage && e.Node.Tag is Node n)
                n.Box.Clicar();
        };
        _tree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node.Tag is Node n && n.Children.Count == 0 && _tree.HitTest(e.Location).Location == WF.TreeViewHitTestLocations.Label)
                n.Box.Clicar();
        };
        _tree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == WF.Keys.Space && _tree.SelectedNode?.Tag is Node n)
            {
                n.Box.Clicar();
                e.Handled = e.SuppressKeyPress = true;
            }
        };
        _tips.SetToolTip(_tree, "Marcado = sai no IFC. Clique na caixa (ou Espaco) para marcar/desmarcar; grupo marca/desmarca tudo dentro.");

        var layersRow = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 6, 0, 0) };
        layersRow.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        layersRow.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        var ll = new WF.Label { Text = "Layers extras", AutoSize = true, Anchor = WF.AnchorStyles.Left, Margin = new WF.Padding(3, 6, 8, 3) };
        _layers.Dock = WF.DockStyle.Fill;
        _tips.SetToolTip(ll, "Objetos destas layers tambem sao exportados. Separe os nomes com ponto e virgula.");
        _tips.SetToolTip(_layers, "Objetos destas layers tambem sao exportados. Separe os nomes com ponto e virgula.");
        layersRow.Controls.Add(ll, 0, 0);
        layersRow.Controls.Add(_layers, 1, 0);

        var pickRow = DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight,
            Button("Selecionar no desenho", PickInDrawing, "Seleciona objetos no desenho. Os que ja estao na lista sao marcados; os demais entram em Outros objetos."),
            Button("Limpar outros objetos", ClearManual, "Remove da lista os itens de Outros objetos."),
            Button("Classes IFC...", EditMapping, "Classe IFC por layer ou estilo, e o que nao e exportado."));

        _status.AutoSize = true;
        _status.Anchor = WF.AnchorStyles.Left;
        _tips.SetToolTip(_status, "Resumo do que vai para o IFC.");
        WF.Button export = Button("Exportar", Export, "Exporta para o arquivo indicado.");
        export.MinimumSize = new SD.Size(80, 0);
        var cancel = new WF.Button { Text = "Cancelar", AutoSize = true, MinimumSize = new SD.Size(80, 0), FlatStyle = WF.FlatStyle.System, DialogResult = WF.DialogResult.Cancel, Anchor = WF.AnchorStyles.Right };
        _tips.SetToolTip(cancel, "Fecha sem exportar.");
        export.Anchor = WF.AnchorStyles.Right;
        var footer = new WF.TableLayoutPanel { ColumnCount = 3, AutoSize = true, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0, 10, 0, 0) };
        footer.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        footer.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        footer.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        footer.Controls.Add(_status, 0, 0);
        footer.Controls.Add(export, 1, 0);
        footer.Controls.Add(cancel, 2, 0);
        AcceptButton = export;
        // Sem CancelButton: Esc nao fecha nenhuma janela (decisao do Heyvid, 19/12/2026); so Cancelar ou o X.

        var root = new WF.TableLayoutPanel { ColumnCount = 1, Dock = WF.DockStyle.Fill, Margin = WF.Padding.Empty };
        root.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        foreach (WF.SizeType s in new[] { WF.SizeType.AutoSize, WF.SizeType.Percent, WF.SizeType.AutoSize, WF.SizeType.AutoSize, WF.SizeType.AutoSize })
            root.RowStyles.Add(s == WF.SizeType.Percent ? new WF.RowStyle(s, 100f) : new WF.RowStyle(s));
        root.Controls.Add(top, 0, 0);
        root.Controls.Add(_tree, 0, 1);
        root.Controls.Add(pickRow, 0, 2);
        root.Controls.Add(layersRow, 0, 3);
        root.Controls.Add(footer, 0, 4);
        Controls.Add(root);
        int largura = top.GetPreferredSize(SD.Size.Empty).Width + Padding.Horizontal + 8;
        ClientSize = new SD.Size(Math.Max(640, largura), 700);
    }

    /// <summary>Imagens de estado da arvore: caixa vazia, marcada e parcial, no estilo do Windows.</summary>
    private static WF.ImageList ImagensCaixa()
    {
        var lista = new WF.ImageList { ImageSize = new SD.Size(16, 16), ColorDepth = WF.ColorDepth.Depth32Bit };
        foreach (System.Windows.Forms.VisualStyles.CheckBoxState s in new[]
                 {
                     System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal,
                     System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal,
                     System.Windows.Forms.VisualStyles.CheckBoxState.MixedNormal
                 })
        {
            var bmp = new SD.Bitmap(16, 16);
            using (SD.Graphics g = SD.Graphics.FromImage(bmp))
            {
                SD.Size t = WF.CheckBoxRenderer.GetGlyphSize(g, s);
                WF.CheckBoxRenderer.DrawCheckBox(g, new SD.Point((16 - t.Width) / 2, (16 - t.Height) / 2), s);
            }
            lista.Images.Add(bmp);
        }
        return lista;
    }

    private WF.Button Button(string text, Action action, string tip)
    {
        var b = new WF.Button { Text = text, AutoSize = true, FlatStyle = WF.FlatStyle.System, Margin = new WF.Padding(0, 3, 6, 3) };
        _tips.SetToolTip(b, tip);
        b.Click += (_, _) =>
        {
            try
            {
                action();
            }
            catch (System.Exception ex)
            {
                PluginLog.Erro("IFC", "Janela do C3DIFC: " + ex.Message, ex);
                _status.Text = "Erro: " + ex.Message;
            }
        };
        return b;
    }

    // ------------------------------------------------------------------
    // Árvore: o que existe no desenho
    // ------------------------------------------------------------------

    private void Fill()
    {
        _syncing = true;
        _project.Text = _c.ProjetoNome;
        _site.Text = _c.LocalNome;
        _axes.SelectedIndex = _c.EixosModo switch { "todos" => 1, "nenhum" => 2, _ => 0 };
        string rm = (_c.CorredoresReferenciados ?? "Nao").ToLowerInvariant();
        _refs.SelectedIndex = rm.StartsWith("perg") ? 1 : rm.StartsWith("sim") ? 2 : 0;
        _simple.Checked = _c.GrelhaSimplificada;
        _fixShapes.Checked = _c.CorrigirPecasCortadas;
        _rebaixos.Checked = _c.SepararRebaixos;
        _basePoint.Checked = _c.PontoBase;
        _epsg.Text = string.IsNullOrWhiteSpace(_c.PontoBaseEpsg) ? "31983" : _c.PontoBaseEpsg;
        _baseDwg.Checked = _c.PontoBaseDwg;
        (double E, double N, double Z)? bp = IfcBasePointDwg.Find(_doc.Database);
        if (bp is { } pb)
        {
            _baseInfo.Text = IfcBasePointDwg.Format(pb.E, pb.N, pb.Z);
            if (IfcBasePointDwg.Zone(_doc.Database) is { Length: 0 })
            {
                _baseInfo.Text += "  ·  desenho sem zona";
                _baseInfo.ForeColor = SD.Color.DarkOrange;
            }
            _tips.SetToolTip(_baseInfo, "IFC Project Base Point do desenho.");
        }
        else
        {
            _baseInfo.Text = "Ponto base não definido";
            _baseInfo.ForeColor = SD.Color.OrangeRed;
            _tips.SetToolTip(_baseInfo, "O desenho não tem o ponto IFC Project Base Point. Use Add-ins > IFC Infrastructure > Set IFC Base Point antes de exportar.");
        }
        _layers.Text = string.Join("; ", _c.LayersExtras);
        _roots.Clear();
        Database db = _doc.Database;

        // Corredores e eixos.
        var corr = new Node { Key = "CORREDORES", Label = "Corredores", Kind = "grupo" };
        var axes = new Node { Key = "EIXOS", Label = "Alinhamentos dos corredores", Kind = "grupo" };
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in MFRebaixoData.CorridorIds(db, tr))
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not CivilCorridor c)
                    continue;
                bool reference = IsReference(c);
                bool stale = false;
                try
                {
                    stale = c.IsOutOfDate;
                }
                catch
                {
                    // Sem a informação.
                }
                int baselines = 0;
                var n = new Node { Key = "C:" + c.Name, Kind = "corredor", IsReference = reference, OutOfDate = stale, Ids = { id } };
                foreach (Autodesk.Civil.DatabaseServices.Baseline b in c.Baselines)
                {
                    baselines++;
                    ObjectId aid;
                    try
                    {
                        aid = b.AlignmentId;
                    }
                    catch
                    {
                        continue;
                    }
                    if (aid.IsNull)
                        continue;
                    // Alinhamento usado por mais de um corredor (ex.: KM_01 e KM_02 por referência): um item só,
                    // ligado a todos eles; ele entra se qualquer um desses corredores estiver marcado.
                    Node? seen = axes.Children.FirstOrDefault(x => x.Ids.Contains(aid));
                    if (seen is not null)
                    {
                        if (!AxisCorridors(seen).Contains(c.Name, StringComparer.OrdinalIgnoreCase))
                        {
                            seen.Extra += ";" + c.Name;
                            seen.Detail += ", " + c.Name;
                        }
                        continue;
                    }
                    string an = "?", type = "?";
                    try
                    {
                        if (tr.GetObject(aid, OpenMode.ForRead) is Autodesk.Civil.DatabaseServices.Alignment al)
                        {
                            an = al.Name;
                            type = al.AlignmentType.ToString();
                        }
                    }
                    catch
                    {
                        // Nome não lido.
                    }
                    axes.Children.Add(new Node { Key = "A:" + an, Label = an, Detail = $"{TypeName(type)} · {c.Name}", Kind = "eixo", Ids = { aid }, Extra = type + "|" + c.Name });
                }
                n.Label = c.Name;
                n.Detail = string.Join(" · ", new[] { reference ? "Referência externa" : "", stale ? "Desatualizado" : "" }.Where(x => x.Length > 0));
                corr.Children.Add(n);
            }
            tr.Commit();
        }
        _roots.Add(corr);
        _roots.Add(axes);

        // Lombofaixas: por peça e por travessia.
        var lomb = new Node { Key = "LOMBOFAIXAS", Label = "Lombofaixas", Kind = "grupo" };
        var pecas = new Node { Key = "PECAS", Label = "Componentes", Kind = "grupo" };
        foreach ((string key, string label) in new[] { ("Plato", "Platô"), ("Grelhas", "Grelhas e tampas"), ("Vigas", "Vigas baldrame"), ("Sinalizacao", "Sinalização horizontal"), ("Planta", "Hachuras de planta") })
        {
            List<ObjectId> ids = MFTravessia.Objects(db, null, key);
            pecas.Children.Add(new Node { Key = "P:" + key, Label = label, Kind = "peca", Ids = ids });
        }
        var travs = new Node { Key = "TRAVESSIAS", Label = "Travessias", Kind = "grupo" };
        List<MFTravessia.Stored> stored = MFTravessia.FindAll(db).Select(x => x.Data).GroupBy(x => x.Id).Select(g => g.First()).ToList();
        foreach (string tid in MFTravessia.AllIds(db))
        {
            MFTravessia.Stored? d = stored.FirstOrDefault(x => x.Id == tid);
            string label = d is null ? $"União {tid}" : $"{MFTravessia.CodeOf(db, d)}  {d.LabelA} – {d.LabelB}";
            travs.Children.Add(new Node { Key = "T:" + tid, Label = label, Kind = "travessia", Ids = MFTravessia.Objects(db, new List<string> { tid }, "Tudo") });
        }
        travs.Children.Sort((a, b) => string.CompareOrdinal(a.Label, b.Label));
        lomb.Children.Add(pecas);
        lomb.Children.Add(travs);
        _roots.Add(lomb);

        // Superfícies e redes.
        var surf = new Node { Key = "SUPERFICIES", Label = "Superfícies", Kind = "grupo" };
        var nets = new Node { Key = "REDES", Label = "Redes de tubulação", Kind = "grupo" };
        try
        {
            var civ = Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(db);
            using Transaction tr = db.TransactionManager.StartTransaction();
            foreach (ObjectId sid in civ.GetSurfaceIds())
            {
                string name = (tr.GetObject(sid, OpenMode.ForRead) as Autodesk.Civil.DatabaseServices.Surface)?.Name ?? "?";
                surf.Children.Add(new Node { Key = "S:" + name, Label = name, Kind = "superficie", Ids = { sid } });
            }
            foreach (ObjectId nid in civ.GetPipeNetworkIds())
            {
                string name = (tr.GetObject(nid, OpenMode.ForRead) as Autodesk.Civil.DatabaseServices.Network)?.Name ?? "?";
                nets.Children.Add(new Node { Key = "R:" + name, Label = name, Kind = "rede", Ids = { nid } });
            }
            tr.Commit();
        }
        catch (System.Exception ex)
        {
            _status.Text = "Falha ao ler superfícies e redes: " + ex.Message;
        }
        _roots.Add(surf);
        if (nets.Children.Count > 0)
            _roots.Add(nets);

        // Pavimentacao por faixas: os solidos das camadas sao criados so durante a exportacao.
        var pav = new Node { Key = "PAVIMENTO", Label = "Camadas do pavimento", Kind = "grupo" };
#if !PASSAGEM_RAMPA
        try
        {
            foreach ((string sol, int trechos) in Pavimento.PavimentoIfc.Solucoes(db))
                pav.Children.Add(new Node { Key = "V:" + sol, Label = sol, Detail = trechos > 0 ? Plural(trechos, "trecho", "trechos") : "camadas sem espessura", Kind = "pavimento", Qtd = trechos });
        }
        catch (System.Exception ex)
        {
            PluginLog.Aviso("IFC", "C3DIFC: solucoes de pavimentacao nao lidas: " + ex.Message);
        }
#endif
        if (pav.Children.Count > 0)
            _roots.Add(pav);

        // Outros objetos escolhidos no desenho: um por linha, com o tipo e o nome.
        var manual = new Node { Key = "MANUAIS", Label = "Outros objetos", Kind = "grupo" };
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            foreach (ObjectId id in _manual.Where(x => !x.IsNull && !x.IsErased))
                {
                    (string label, string layer) = Describe(tr, id);
                    manual.Children.Add(new Node { Key = "M:" + id.Handle, Label = label, Detail = layer, Kind = "manual", Ids = { id } });
                }
            tr.Commit();
        }
        manual.Children.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.OrdinalIgnoreCase));
        _roots.Add(manual);

        // Marcações (critérios gravados ou padrão).
        foreach (Node n in corr.Children)
            n.Extra = n.IsReference ? (_c.CorredoresReferenciaMarcados.Contains(KeyName(n)) || _refs.SelectedIndex == 2 ? "on" : "off") : (_c.CorredoresDesmarcados.Contains(KeyName(n)) ? "off" : "on");
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        foreach (Node r in _roots)
            _tree.Nodes.Add(Item(r));
        Expandir(_tree.Nodes);
        _tree.EndUpdate();
        foreach (Node n in corr.Children)
            n.Box.IsChecked = n.Extra == "on" && _c.Corredores;
        ApplyAxisRule(keepManual: true);
        foreach (Node n in pecas.Children)
            n.Box.IsChecked = _c.Lombofaixas && _c.LombofaixasPecasMarcadas.Contains(n.Key[2..], StringComparer.OrdinalIgnoreCase);
        foreach (Node n in travs.Children)
            n.Box.IsChecked = _c.Lombofaixas && !_c.TravessiasDesmarcadas.Contains(n.Key[2..]);
        foreach (Node n in surf.Children)
            n.Box.IsChecked = _c.Superficies || _c.SuperficiesMarcadas.Contains(n.Key[2..], StringComparer.OrdinalIgnoreCase);
        foreach (Node n in nets.Children)
            n.Box.IsChecked = _c.RedesMarcadas.Contains(n.Key[2..], StringComparer.OrdinalIgnoreCase);
        foreach (Node n in pav.Children)
            n.Box.IsChecked = n.Qtd > 0 && _c.PavimentoSolucoes.Contains(KeyName(n), StringComparer.CurrentCultureIgnoreCase);
        foreach (Node n in manual.Children)
            n.Box.IsChecked = !_c.ManuaisDesmarcados.Contains(n.Key[2..]);
        foreach (Node r in _roots)
            SyncParent(r);
        _syncing = false;
        UpdateStatus();
    }

    private static string KeyName(Node n) => n.Key.Length > 2 ? n.Key[2..] : n.Key;

    private WF.TreeNode Item(Node n)
    {
        // Nome; detalhe (tipo, corredor, quantidade) entre parenteses ao lado.
        string detail = n.Detail;
        if (n.Children.Count > 0 || n.Kind == "peca")
            detail = Count(n).ToString(System.Globalization.CultureInfo.CurrentCulture);
        var tn = new WF.TreeNode(detail.Length > 0 ? $"{n.Label}   ({detail})" : n.Label) { Tag = n };
        if (n.Key == "PAVIMENTO")
            tn.ToolTipText = "Um sólido por camada de cada trecho, criado só durante a exportação e apagado em seguida.";
        if (n.Kind == "pavimento" && n.Qtd == 0)
        {
            tn.ForeColor = SD.SystemColors.GrayText;
            tn.ToolTipText = "Preencha a espessura das Camadas da solução no painel C3DPAVIMENTO.";
        }
        if (n.IsReference)
        {
            tn.ForeColor = SD.SystemColors.GrayText;
            tn.ToolTipText = "Referencia externa (data shortcut).";
        }
        n.Box = new Caixa { No = tn };
        n.Box.IsChecked = false;
        n.Box.Click += () =>
        {
            if (_syncing)
                return;
            _syncing = true;
            bool on = n.Box.IsChecked == true;
            SetAll(n, on);
            // Corredor marcado/desmarcado leva junto os eixos dele (pela regra de eixos).
            if (n.Kind == "corredor" || n.Key == "CORREDORES")
            {
                var names = new HashSet<string>((n.Kind == "corredor" ? new[] { n } : n.Children.ToArray()).Select(KeyName), StringComparer.OrdinalIgnoreCase);
                foreach (Node a in Find("EIXOS")?.Children ?? new List<Node>())
                {
                    if (AxisCorridors(a).Any(names.Contains))
                        a.Box.IsChecked = AxisRule(a);
                }
            }
            foreach (Node r in _roots)
                SyncParent(r);
            _syncing = false;
            UpdateStatus();
        };
        foreach (Node c in n.Children)
            tn.Nodes.Add(Item(c));
        return tn;
    }

    /// <summary>Grupos abertos, menos eixos e travessias (listas longas).</summary>
    private void Expandir(WF.TreeNodeCollection nos)
    {
        foreach (WF.TreeNode tn in nos)
        {
            if (tn.Tag is Node n && n.Kind == "grupo" && n.Key is not ("EIXOS" or "TRAVESSIAS"))
                tn.Expand();
            Expandir(tn.Nodes);
        }
    }

    private static int Count(Node n) => n.Children.Count > 0 ? n.Children.Sum(Count) : n.Ids.Count + n.Qtd;

    private static void SetAll(Node n, bool on)
    {
        n.Box.IsChecked = on;
        foreach (Node c in n.Children)
            SetAll(c, on);
    }

    /// <summary>Grupo marcado quando todos os filhos estão; meio-marcado quando parte.</summary>
    private static bool? SyncParent(Node n)
    {
        if (n.Children.Count == 0)
            return n.Box.IsChecked;
        var states = n.Children.Select(SyncParent).ToList();
        bool? s = states.All(x => x == true) ? true : states.All(x => x == false) ? false : null;
        n.Box.IsThreeState = s is null;
        n.Box.IsChecked = s;
        return s;
    }

    private Node? Find(string key) => All().FirstOrDefault(n => n.Key == key);

    private IEnumerable<Node> All()
    {
        var stack = new Stack<Node>(_roots);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            yield return n;
            foreach (Node c in n.Children)
                stack.Push(c);
        }
    }

    /// <summary>Corredores que usam o alinhamento (Extra = "tipo|corredor1;corredor2").</summary>
    private static string[] AxisCorridors(Node a) => (a.Extra.Split('|').ElementAtOrDefault(1) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A regra de eixos (centrais/todos/nenhum) pelo tipo do alinhamento.</summary>
    private bool TypeRule(Node a) =>
        _axes.SelectedIndex switch { 1 => true, 2 => false, _ => a.Extra.Split('|')[0].Equals("Centerline", StringComparison.OrdinalIgnoreCase) };

    /// <summary>Regra completa: o corredor do eixo está marcado e o tipo entra pela regra.</summary>
    private bool AxisRule(Node a)
    {
        string[] cs = AxisCorridors(a);
        return (cs.Length == 0 || cs.Any(n => Find("C:" + n) is not Node c || c.Box.IsChecked == true)) && TypeRule(a);
    }

    private void ApplyAxisRule(bool keepManual = false)
    {
        Node? axes = Find("EIXOS");
        if (axes is null)
            return;
        bool wasSyncing = _syncing;
        _syncing = true;
        foreach (Node a in axes.Children)
        {
            bool on = AxisRule(a);
            if (keepManual)
            {
                if (_c.EixosMarcados.Contains(KeyName(a)))
                    on = true;
                if (_c.EixosDesmarcados.Contains(KeyName(a)))
                    on = false;
            }
            a.Box.IsChecked = on;
        }
        SyncParent(axes);
        _syncing = wasSyncing;
        UpdateStatus();
    }

    private void ApplyReferenceRule()
    {
        Node? corr = Find("CORREDORES");
        if (corr is null)
            return;
        _syncing = true;
        foreach (Node n in corr.Children.Where(x => x.IsReference))
            n.Box.IsChecked = _refs.SelectedIndex == 2;
        ApplyAxisRule();
        SyncParent(corr);
        _syncing = false;
        UpdateStatus();
    }

    private List<ObjectId> Checked(out List<string> parts)
    {
        var ids = new List<ObjectId>();
        parts = new List<string>();
        Node? corr = Find("CORREDORES");
        if (corr is not null)
        {
            var on = corr.Children.Where(n => n.Box.IsChecked == true).ToList();
            ids.AddRange(on.SelectMany(n => n.Ids));
            if (on.Count > 0)
                parts.Add(Plural(on.Count, "corredor", "corredores"));
        }
        // Caixa marcada = sai (eixo marcado sai mesmo com o corredor dele desmarcado).
        var ax = Find("EIXOS")?.Children.Where(a => a.Box.IsChecked == true).ToList() ?? new List<Node>();
        ids.AddRange(ax.SelectMany(a => a.Ids));
        if (ax.Count > 0)
            parts.Add(Plural(ax.Count, "alinhamento", "alinhamentos"));
        Node? pecas = Find("PECAS");
        Node? travs = Find("TRAVESSIAS");
        if (pecas is not null && travs is not null)
        {
            var pieceIds = new HashSet<ObjectId>(pecas.Children.Where(p => p.Box.IsChecked == true).SelectMany(p => p.Ids));
            var travIds = new HashSet<ObjectId>(travs.Children.Where(t => t.Box.IsChecked == true).SelectMany(t => t.Ids));
            var both = pieceIds.Where(travIds.Contains).ToList();
            ids.AddRange(both);
            if (both.Count > 0)
                parts.Add(Plural(both.Count, "componente de lombofaixa", "componentes de lombofaixa"));
        }
        foreach ((string key, string one, string many) in new[] { ("SUPERFICIES", "superfície", "superfícies"), ("REDES", "rede", "redes") })
        {
            var on = Find(key)?.Children.Where(n => n.Box.IsChecked == true).ToList() ?? new List<Node>();
            ids.AddRange(on.SelectMany(n => n.Ids));
            if (on.Count > 0)
                parts.Add(Plural(on.Count, one, many));
        }
        var man = Find("MANUAIS")?.Children.Where(n => n.Box.IsChecked == true).ToList() ?? new List<Node>();
        ids.AddRange(man.SelectMany(n => n.Ids));
        if (man.Count > 0)
            parts.Add(Plural(man.Count, "outro objeto", "outros objetos"));
        int trechos = PavimentoMarcado().Sum(n => n.Qtd);
        if (trechos > 0)
            parts.Add("camadas de " + Plural(trechos, "trecho", "trechos") + " de pavimento");
        return ids.Distinct().ToList();
    }

    /// <summary>Solucoes de pavimentacao marcadas que tem camada com espessura.</summary>
    private List<Node> PavimentoMarcado() =>
        Find("PAVIMENTO")?.Children.Where(n => n.Qtd > 0 && n.Box.IsChecked == true).ToList() ?? new List<Node>();

    private void UpdateStatus()
    {
        if (_roots.Count == 0)
            return;
        List<ObjectId> ids = Checked(out List<string> parts);
        _status.Text = parts.Count == 0
            ? "Nenhum objeto selecionado."
            : ids.Count == 0 ? $"A exportar: {string.Join(", ", parts)}"
            : $"Objetos a exportar: {ids.Count}  ({string.Join(", ", parts)})";
    }

    internal static string Plural(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    internal static string Join(IList<string> parts) =>
        parts.Count <= 1 ? string.Join("", parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " e " + parts[^1];

    // ------------------------------------------------------------------
    // Botões
    // ------------------------------------------------------------------

    private void Browse()
    {
        string cur = _file.Text.Trim().Trim('"');
        string? dir = null;
        try
        {
            dir = Path.GetDirectoryName(cur);
        }
        catch
        {
            // Caminho inválido: usa a pasta do desenho.
        }
        using var dlg = new WF.SaveFileDialog
        {
            Title = "Arquivo IFC 4.3",
            Filter = "IFC (*.ifc)|*.ifc",
            InitialDirectory = !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : Path.GetDirectoryName(_doc.Database.Filename),
            FileName = Path.GetFileName(cur).Length > 0 ? Path.GetFileName(cur) : Path.GetFileNameWithoutExtension(_doc.Database.Filename) + ".ifc",
            OverwritePrompt = false
        };
        if (dlg.ShowDialog(this) == WF.DialogResult.OK)
            _file.Text = dlg.FileName;
    }

    private void PickInDrawing()
    {
        Editor ed = _doc.Editor;
        var picked = new List<ObjectId>();
        using (EditorUserInteraction ui = ed.StartUserInteraction(Handle))
        {
            var po = new PromptSelectionOptions { MessageForAdding = "\nSelecione os objetos para exportar: " };
            PromptSelectionResult r = ed.GetSelection(po);
            if (r.Status == PromptStatus.OK)
                picked.AddRange(r.Value.GetObjectIds());
            ui.End();
        }
        if (picked.Count > 0)
            ApplyPicked(picked);
    }

    /// <summary>
    /// Escolhidos no desenho: o que já está na lista (corredor, eixo, superfície, rede) fica com a caixa marcada;
    /// o resto (alinhamento fora de corredor, sólido, bloco...) entra em "Outros objetos escolhidos no desenho".
    /// </summary>
    private void ApplyPicked(List<ObjectId> picked)
    {
        var leaves = All().Where(n => n.Kind is "corredor" or "eixo" or "superficie" or "rede").ToList();
        int listed = 0, added = 0;
        _syncing = true;
        foreach (ObjectId id in picked.Distinct())
        {
            List<Node> hit = leaves.Where(n => n.Ids.Contains(id)).ToList();
            if (hit.Count > 0)
            {
                foreach (Node n in hit)
                {
                    n.Box.IsChecked = true;
                    if (n.Kind == "corredor")
                    {
                        foreach (Node a in Find("EIXOS")?.Children.Where(a => AxisCorridors(a).Contains(KeyName(n), StringComparer.OrdinalIgnoreCase)) ?? Enumerable.Empty<Node>())
                            a.Box.IsChecked = TypeRule(a);
                    }
                }
                listed++;
                continue;
            }
            if (_manual.Add(id))
                added++;
            _c.ManuaisDesmarcados.Remove(id.Handle.ToString());
        }
        _syncing = false;
        SaveMarks();
        Fill();
        _status.Text = (listed + added) switch
        {
            0 => _status.Text,
            1 => "1 objeto marcado.",
            int k => $"{k} objetos marcados."
        };
    }

    private void ClearManual()
    {
        _manual.Clear();
        _c.ManuaisDesmarcados.Clear();
        SaveMarks();
        Fill();
    }

    private void EditMapping()
    {
        SaveMarks();
        var w = IfcMappingWindow.Criar(_doc.Database, _c.Mapeamento);
        using (w.Form)
        {
            if (w.Form.ShowDialog(this) != WF.DialogResult.OK)
                return;
        }
        _c.Mapeamento = w.Result;
        SaveMarks();
        if (w.SaveAsDefault)
        {
            IfcCriteria def = File.Exists(IfcCriteria.DefaultPath) ? IfcCriteria.Read(IfcCriteria.DefaultPath) : new IfcCriteria { Eixos = "principais" };
            def.Mapeamento = w.Result;
            IfcCriteria.Save(def, IfcCriteria.DefaultPath);
        }
        _status.Text = "Classes IFC atualizadas.";
    }

    /// <summary>Grava no JSON do projeto o que está marcado na janela.</summary>
    private void SaveMarks()
    {
        _c.ProjetoNome = _project.Text.Trim();
        _c.LocalNome = _site.Text.Trim();
        _c.Eixos = _axes.SelectedIndex switch { 1 => "todos", 2 => "nenhum", _ => "principais" };
        _c.CorredoresReferenciados = _refs.SelectedIndex switch { 1 => "Perguntar", 2 => "Sim", _ => "Nao" };
        _c.GrelhaSimplificada = _simple.Checked;
        _c.CorrigirPecasCortadas = _fixShapes.Checked;
        _c.SepararRebaixos = _rebaixos.Checked;
        _c.PontoBase = _basePoint.Checked;
        _c.PontoBaseEpsg = string.IsNullOrWhiteSpace(_epsg.Text) ? "31983" : _epsg.Text.Trim();
        _c.PontoBaseDwg = _baseDwg.Checked;
        _c.LayersExtras = _layers.Text.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        if (_roots.Count > 0)
        {
            Node corr = Find("CORREDORES")!;
            _c.Corredores = corr.Children.Count == 0 || corr.Children.Any(n => n.Box.IsChecked == true);
            _c.CorredoresDesmarcados = corr.Children.Where(n => !n.IsReference && n.Box.IsChecked != true).Select(KeyName).ToList();
            _c.CorredoresReferenciaMarcados = corr.Children.Where(n => n.IsReference && n.Box.IsChecked == true).Select(KeyName).ToList();
            _c.EixosMarcados = new List<string>();
            _c.EixosDesmarcados = new List<string>();
            foreach (Node a in Find("EIXOS")!.Children)
            {
                bool rule = AxisRule(a);
                bool on = a.Box.IsChecked == true;
                if (on && !rule)
                    _c.EixosMarcados.Add(KeyName(a));
                if (!on && rule)
                    _c.EixosDesmarcados.Add(KeyName(a));
            }
            Node pecas = Find("PECAS")!;
            _c.LombofaixasPecasMarcadas = pecas.Children.Where(n => n.Box.IsChecked == true).Select(KeyName).ToList();
            Node travs = Find("TRAVESSIAS")!;
            _c.Lombofaixas = _c.LombofaixasPecasMarcadas.Count > 0 && (travs.Children.Count == 0 || travs.Children.Any(n => n.Box.IsChecked == true));
            _c.TravessiasDesmarcadas = travs.Children.Where(n => n.Box.IsChecked != true).Select(KeyName).ToList();
            _c.SuperficiesMarcadas = Find("SUPERFICIES")!.Children.Where(n => n.Box.IsChecked == true).Select(KeyName).ToList();
            _c.Superficies = false;
            _c.RedesMarcadas = Find("REDES")?.Children.Where(n => n.Box.IsChecked == true).Select(KeyName).ToList() ?? new List<string>();
            _c.PavimentoSolucoes = PavimentoMarcado().Select(KeyName).ToList();
            _c.ManuaisDesmarcados = Find("MANUAIS")!.Children.Where(n => n.Box.IsChecked != true).Select(KeyName).ToList();
            _c.ManuaisIncluir = true;
        }
        _c.ManuaisHandles = _manual.Where(x => !x.IsNull && !x.IsErased).Select(x => x.Handle.ToString()).ToList();
        IfcCriteria.Save(_c, _criteriaPath);
    }

    private void Export()
    {
        // Arquivo: um caminho só, o do alto da janela (lembrado para a próxima vez).
        string ifc = _file.Text.Trim().Trim('"');
        if (ifc.Length == 0)
        {
            _status.Text = "Informe o arquivo de saída.";
            return;
        }
        if (!ifc.EndsWith(".ifc", StringComparison.OrdinalIgnoreCase))
            ifc += ".ifc";
        string? dir;
        try
        {
            ifc = Path.GetFullPath(ifc);
            dir = Path.GetDirectoryName(ifc);
        }
        catch (System.Exception)
        {
            _status.Text = "Caminho de arquivo inválido.";
            return;
        }
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            _status.Text = $"Pasta não encontrada: {dir}";
            return;
        }
        if (File.Exists(ifc) && WF.MessageBox.Show(this, $"{Path.GetFileName(ifc)} já existe. Deseja substituí-lo?", "Exportar IFC",
                WF.MessageBoxButtons.YesNo, WF.MessageBoxIcon.Question) != WF.DialogResult.Yes)
            return;
        _file.Text = ifc;

        // Corredor de referência: "perguntar".
        Node corr = Find("CORREDORES")!;
        List<Node> refsOff = corr.Children.Where(n => n.IsReference && n.Box.IsChecked != true).ToList();
        if (_refs.SelectedIndex == 1 && refsOff.Count > 0)
        {
            WF.DialogResult a = WF.MessageBox.Show(this,
                $"Incluir as referências externas na exportação?\n\n{string.Join("\n", refsOff.Select(KeyName))}",
                "Referências externas", WF.MessageBoxButtons.YesNoCancel, WF.MessageBoxIcon.Question);
            if (a == WF.DialogResult.Cancel)
                return;
            if (a == WF.DialogResult.Yes)
            {
                _syncing = true;
                refsOff.ForEach(n => n.Box.IsChecked = true);
                _syncing = false;
            }
        }
        List<ObjectId> ids = Checked(out List<string> parts);
        if (ids.Count == 0 && PavimentoMarcado().Count == 0)
        {
            _status.Text = "Nenhum objeto selecionado.";
            return;
        }

        // Desatualizados: só os do próprio desenho podem ter Rebuild; referência se atualiza na origem.
        List<Node> on = corr.Children.Where(n => n.Box.IsChecked == true).ToList();
        List<Node> stale = on.Where(n => n.OutOfDate && !n.IsReference).ToList();
        List<Node> staleRef = on.Where(n => n.OutOfDate && n.IsReference).ToList();
        string refNote = staleRef.Count > 0
            ? $"\n\nReferências externas desatualizadas (atualize no desenho de origem):\n{string.Join("\n", staleRef.Select(KeyName))}"
            : "";
        if (stale.Count > 0)
        {
            WF.DialogResult a = WF.MessageBox.Show(this,
                $"Os corredores abaixo estão desatualizados. Reconstruir antes de exportar?\n\n{string.Join("\n", stale.Select(KeyName))}" + refNote,
                "Corredores desatualizados", WF.MessageBoxButtons.YesNoCancel, WF.MessageBoxIcon.Warning);
            if (a == WF.DialogResult.Cancel)
                return;
            if (a == WF.DialogResult.Yes)
                Rebuild.AddRange(stale.SelectMany(n => n.Ids));
        }
        else if (staleRef.Count > 0)
        {
            WF.MessageBox.Show(this, refNote.Trim(), "Referências externas", WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
        }

        _c.UltimoArquivoIfc = ifc;
        IfcCriteria.LastFolder = dir;
        SaveMarks();
        IfcPath = ifc;
        Ids.AddRange(ids);
        List<string> refsLeft = corr.Children.Where(n => n.IsReference && n.Box.IsChecked != true).Select(KeyName).ToList();
        Selection = Join(parts) + (refsLeft.Count > 0 ? Environment.NewLine + $"Referências externas não exportadas: {string.Join(", ", refsLeft)}." : "");
        DialogResult = WF.DialogResult.OK;
    }

    // ------------------------------------------------------------------
    // Auxiliares
    // ------------------------------------------------------------------

    private bool TryHandle(string h, out ObjectId id)
    {
        id = ObjectId.Null;
        try
        {
            return _doc.Database.TryGetObjectId(new Handle(Convert.ToInt64(h, 16)), out id) && !id.IsErased;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>("Alinhamento EIXO 01", "layer") ...</summary>
    private static (string Label, string Layer) Describe(Transaction tr, ObjectId id)
    {
        try
        {
            DBObject o = tr.GetObject(id, OpenMode.ForRead);
            string? name = o.GetType().GetProperty("Name")?.GetValue(o) as string;
            string layer = o is Entity e ? e.Layer : "";
            string kind = o switch
            {
                Autodesk.Civil.DatabaseServices.Alignment => "Alinhamento",
                CivilCorridor => "Corredor",
                Autodesk.Civil.DatabaseServices.Surface => "Superfície",
                Autodesk.Civil.DatabaseServices.FeatureLine => "Feature line",
                Autodesk.Civil.DatabaseServices.Pipe => "Tubo",
                Autodesk.Civil.DatabaseServices.Structure => "Estrutura",
                Solid3d => "Sólido 3D",
                BlockReference br => "Bloco " + br.Name,
                _ => o.GetRXClass().DxfName is { Length: > 0 } dxf ? dxf : o.GetType().Name
            };
            return (string.IsNullOrWhiteSpace(name) ? kind : $"{kind} {name}", layer);
        }
        catch
        {
            return ("Objeto " + id.Handle, "");
        }
    }

    private static bool IsReference(DBObject o)
    {
        try
        {
            foreach (string name in new[] { "IsReferenceObject", "IsReferenceSubObject", "IsDataReference" })
            {
                if (o.GetType().GetProperty(name)?.GetValue(o) is bool b && b)
                    return true;
            }
        }
        catch
        {
            // Sem a propriedade.
        }
        return false;
    }

    private static string TypeName(string type) => type switch
    {
        "Centerline" => "Eixo central",
        "Offset" => "Offset",
        "CurbReturn" => "Retorno de esquina",
        "Rail" => "Ferrovia",
        "Miscellaneous" => "Diversos",
        _ => type
    };
}
