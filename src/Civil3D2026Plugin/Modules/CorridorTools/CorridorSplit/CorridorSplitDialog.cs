using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.EditorInput;

namespace Civil3D2026Plugin.Modules.CorridorTools.CorridorSplit;

/// <summary>
/// Snapshot exibido na interface. O indice de baseline e regiao e verificado
/// novamente no desenho antes de qualquer alteracao.
/// </summary>
internal sealed record RegionChoice(int BaselineIndex, int RegionIndex, string Label)
{
    public string BaselineName { get; init; } = "";
    public string RegionName { get; init; } = "";
    public string Horizontal { get; init; } = "";
    public string Vertical { get; init; } = "";
    public string Assembly { get; init; } = "";
    public double StartStation { get; init; }
    public double EndStation { get; init; }
    public string TargetSummary { get; init; } = "";
    public bool HasMissingTargets { get; init; }
    public int ParameterOverrides { get; init; }
    public int GeometryOverrides { get; init; }

    /// <summary>Texto da coluna Overrides (vazio se nao houver).</summary>
    public string OverrideColumn =>
        ParameterOverrides == 0 && GeometryOverrides == 0 ? "" :
        GeometryOverrides == 0 ? ParameterOverrides + " estaca(s)" :
        ParameterOverrides + " + " + GeometryOverrides + " geom.";

    /// <summary>Resumo para a linha de comando (vazio se nao houver).</summary>
    public string OverrideSummary =>
        ParameterOverrides == 0 && GeometryOverrides == 0 ? "" :
        "overrides em " + (ParameterOverrides + GeometryOverrides) + " estaca(s)" +
        (GeometryOverrides > 0 ? ", " + GeometryOverrides + " com geometria editada" : "");
}

/// <summary>
/// Layout semelhante a guia Parameters das propriedades do Corridor:
/// baselines em nos expansivos; regioes filhas marcaveis individualmente;
/// colunas Name, Horizontal/Vertical Baseline, Assembly, estacas e Targets.
/// </summary>
internal sealed class CorridorSplitDialog : Form
{
    private readonly List<RegionChoice> _choices;
    private readonly HashSet<RegionChoice> _checked = new();
    private readonly HashSet<int> _expanded = new();
    private readonly DataGridView _grid = new();
    private readonly TextBox _name = new();
    private readonly RadioButton _copy = new();
    private readonly RadioButton _move = new();
    private readonly Label _count = new();
    private readonly Button _execute = new();
    private readonly ToolTip _tips = new() { AutoPopDelay = 20000 };
    private readonly int _surfaces;
    private readonly string _origin;
    // Document e ObjectId guardados como object: a janela pode ser montada (e fotografada) fora do Civil.
    private readonly object? _document;
    private readonly object? _sourceId;
    private CorridorRegionPicker? _picker;
    private readonly Color _baselineBackground = SystemColors.ControlLight;
    private readonly Color _selectedBackground = Color.FromArgb(220, 238, 250);

    public IReadOnlyList<RegionChoice> Selected { get; private set; } = Array.Empty<RegionChoice>();
    public string TargetName { get; private set; } = "";
    public bool RemoveFromOriginal => _move.Checked;
    public bool AllowGeometryLoss { get; private set; }

    /// <summary>Janela no padrao §8.1 (Windows Forms nativa, clara, ajuda no ?).</summary>
    public CorridorSplitDialog(string origin, List<RegionChoice> choices, int surfaces, object? document, object? sourceId)
    {
        Civil3D2026Plugin.UI.Common.LogView.Atalho(this, "CorridorSplit");
        _origin = origin;
        _choices = choices;
        _surfaces = surfaces;
        _document = document;
        _sourceId = sourceId;
        foreach (var x in choices) _expanded.Add(x.BaselineIndex);

        Text = "Dividir corredor - " + origin;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        FormBorderStyle = FormBorderStyle.Sizable;
        SizeGripStyle = SizeGripStyle.Show;
        MaximizeBox = false;
        MinimizeBox = false;
        HelpButton = true;
        ShowIcon = false;
        ShowInTaskbar = false;
        Padding = new Padding(8);

        string ajuda =
            "Marque as regioes do corredor " + origin + " que vao para o corredor novo. Marcar a baseline marca todas as regioes dela; " +
            "clicar no nome da baseline expande/recolhe. Clicar numa regiao destaca ela no desenho.\n\n" +
            "Copiar: o corredor original fica como esta. Transferir: as regioes saem do original depois que o destino e criado e validado.\n\n" +
            "E copiado: baselines, regioes, assemblies, targets, transitions e overrides de parametro por estaca. " +
            "Nao e copiado: geometria editada no Section Editor, Offset Baselines e as Corridor Surfaces (com boundaries e overrides)." +
            (surfaces > 0 ? "\n\nEste corredor tem " + surfaces + " Corridor Surface(s): antes de Transferir, salve uma copia do DWG." : "") +
            "\n\nCtrl+Shift+L abre o log.";
        HelpButtonClicked += (_, e) => { e.Cancel = true; MessageBox.Show(this, ajuda, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); };
        HelpRequested += (_, e) => { e.Handled = true; MessageBox.Show(this, ajuda, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(layout);

        var toolbar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
        AddButton(toolbar, "Selecionar no desenho", "Clique dentro da faixa das regioes no desenho para marcar/desmarcar (como o Select region from drawing).", (_, _) => SelectFromDrawing());
        AddButton(toolbar, "Todas", "Marca todas as regioes.", (_, _) => SetAll(true));
        AddButton(toolbar, "Nenhuma", "Desmarca todas.", (_, _) => SetAll(false));
        AddButton(toolbar, "Inverter", "Inverte a marcacao.", (_, _) => Invert());
        AddButton(toolbar, "Expandir/Recolher", "Mostra ou esconde as regioes de todas as baselines.", (_, _) => ToggleExpand());
        layout.Controls.Add(toolbar, 0, 0);

        BuildGrid();
        layout.Controls.Add(_grid, 0, 1);

        var opcoes = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 4, Margin = new Padding(0, 6, 0, 0) };
        opcoes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        opcoes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        opcoes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        opcoes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var rotulo = new Label { Text = "Corredor novo", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 3, 3) };
        _name.Text = origin + "_SPLIT";
        _name.Dock = DockStyle.Fill;
        _name.MinimumSize = new Size(220, 0);
        _tips.SetToolTip(rotulo, "Nome do corredor que recebe as regioes marcadas.");
        _tips.SetToolTip(_name, "Nome do corredor que recebe as regioes marcadas.");
        _copy.Text = "Copiar";
        _copy.AutoSize = true;
        _copy.Checked = true;
        _copy.Anchor = AnchorStyles.Left;
        _copy.Margin = new Padding(12, 5, 3, 3);
        _move.Text = "Transferir";
        _move.AutoSize = true;
        _move.Anchor = AnchorStyles.Left;
        _move.Margin = new Padding(6, 5, 3, 3);
        _tips.SetToolTip(_copy, "Copia as regioes; o corredor original fica como esta.");
        _tips.SetToolTip(_move, "Tira as regioes do original depois que o corredor novo e criado e validado.");
        _copy.CheckedChanged += (_, _) => _execute.Text = _move.Checked ? "Transferir" : "Copiar";
        opcoes.Controls.Add(rotulo, 0, 0);
        opcoes.Controls.Add(_name, 1, 0);
        opcoes.Controls.Add(_copy, 2, 0);
        opcoes.Controls.Add(_move, 3, 0);
        layout.Controls.Add(opcoes, 0, 2);

        var footer = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 3, Margin = new Padding(0, 10, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _count.AutoSize = true;
        _count.Anchor = AnchorStyles.Left;
        _tips.SetToolTip(_count, "Regioes marcadas e baselines que o corredor novo vai ter.");
        footer.Controls.Add(_count, 0, 0);
        _execute.Text = "Copiar";
        _execute.AutoSize = true;
        _execute.MinimumSize = new Size(80, 0);
        _execute.FlatStyle = FlatStyle.System;
        _execute.Anchor = AnchorStyles.Right;
        _execute.Click += (_, _) => Confirm();
        _tips.SetToolTip(_execute, "Cria o corredor novo com as regioes marcadas. Ctrl+Z desfaz.");
        var cancel = new Button { Text = "Cancelar", AutoSize = true, MinimumSize = new Size(80, 0), FlatStyle = FlatStyle.System, Anchor = AnchorStyles.Right, DialogResult = DialogResult.Cancel };
        footer.Controls.Add(_execute, 1, 0);
        footer.Controls.Add(cancel, 2, 0);
        layout.Controls.Add(footer, 0, 3);
        AcceptButton = _execute;
        // Sem CancelButton: Esc nao fecha (o botao Cancelar continua).

        DrawRows();
        Load += (_, _) => AjustarTamanho();
    }

    /// <summary>Tamanho inicial: colunas inteiras e todas as linhas, limitado a 90% x 80% da tela.</summary>
    private void AjustarTamanho()
    {
        _grid.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.AllCells);
        int w = _grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.Width) + SystemInformation.VerticalScrollBarWidth + 4;
        int h = _grid.ColumnHeadersHeight + _grid.Rows.Cast<DataGridViewRow>().Sum(r => r.Height) + 4;
        int outros = ClientSize.Height - _grid.Height;
        Rectangle tela = Screen.FromControl(this).WorkingArea;
        int cw = Math.Min(Math.Max(w + Padding.Horizontal, 640), (int)(tela.Width * 0.9));
        int ch = Math.Min(Math.Max(h + outros, 360), (int)(tela.Height * 0.8));
        ClientSize = new Size(cw, ch);
        MinimumSize = new Size(Math.Min(Width, 600), Math.Min(Height, 360));
        Location = new Point(tela.Left + (tela.Width - Width) / 2, tela.Top + (tela.Height - Height) / 2);
    }
    private void AddButton(Control parent, string text, string tip, EventHandler click)
    {
        var button = new Button
        {
            Text = text, AutoSize = true,
            Margin = new Padding(0, 0, 6, 0), FlatStyle = FlatStyle.System
        };
        _tips.SetToolTip(button, tip);
        button.Click += click;
        parent.Controls.Add(button);
    }

    private void BuildGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        _grid.ShowCellToolTips = true;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.AutoGenerateColumns = false;
        _grid.RowHeadersVisible = false;
        _grid.ReadOnly = true;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(190, 221, 245);
        _grid.DefaultCellStyle.SelectionForeColor = Color.Black;

        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Marcada", HeaderText = "", Width = 38,
            ThreeState = true, SortMode = DataGridViewColumnSortMode.NotSortable
        });
        AddTextColumn("Name", "Name", 325);
        AddTextColumn("Horizontal", "Horizontal Baseline", 150);
        AddTextColumn("Vertical", "Vertical Baseline", 150);
        AddTextColumn("Assembly", "Assembly", 137);
        AddTextColumn("Inicio", "Start Station", 100);
        AddTextColumn("Fim", "End Station", 100);
        AddTextColumn("Targets", "Targets", 90);
        AddTextColumn("Overrides", "Overrides", 110);

        _grid.CellClick += (_, args) =>
        {
            if (args.RowIndex < 0) return;
            var row = _grid.Rows[args.RowIndex];
            if (row.Tag is int baseline)
            {
                if (args.ColumnIndex == 0) ToggleBaseline(baseline);
                else if (args.ColumnIndex == 1)
                {
                    if (!_expanded.Add(baseline)) _expanded.Remove(baseline);
                    DrawRows();
                }
            }
            else if (row.Tag is RegionChoice region)
            {
                if (args.ColumnIndex == 0) ToggleRegion(region);
                else PreviewRow(region);
            }
        };
        _grid.CellDoubleClick += (_, args) =>
        {
            if (args.RowIndex < 0) return;
            if (_grid.Rows[args.RowIndex].Tag is RegionChoice region && args.ColumnIndex != 0)
                ToggleRegion(region);
        };
    }

    private void PreviewRow(RegionChoice region)
    {
        try
        {
            _picker ??= NovoPicker();
            _picker.PreviewChoice(region);
        }
        catch (System.Exception)
        {
            // Se a representacao geometrica nao estiver disponivel,
            // a selecao pela tabela continua funcionando.
        }
    }

    private void AddTextColumn(string name, string header, int width)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = name, HeaderText = header, Width = width,
            SortMode = DataGridViewColumnSortMode.NotSortable
        });
    }

    private static string Station(double value) =>
        value.ToString("F3", CultureInfo.InvariantCulture);

    private void DrawRows()
    {
        _grid.SuspendLayout();
        try
        {
            _grid.Rows.Clear();
            foreach (var group in _choices.GroupBy(x => x.BaselineIndex).OrderBy(x => x.Key))
            {
                var regions = group.ToList();
                var first = regions[0];
                int count = regions.Count(x => _checked.Contains(x));
                var state = count == 0 ? CheckState.Unchecked :
                    count == regions.Count ? CheckState.Checked : CheckState.Indeterminate;
                bool expanded = _expanded.Contains(group.Key);

                int index = _grid.Rows.Add(state,
                    (expanded ? "▾  " : "▸  ") + first.BaselineName,
                    first.Horizontal, first.Vertical, "", "", "",
                    count + "/" + regions.Count, "");
                var baseRow = _grid.Rows[index];
                baseRow.Tag = group.Key;
                baseRow.DefaultCellStyle.BackColor = _baselineBackground;
                baseRow.DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
                baseRow.DefaultCellStyle.ForeColor = Color.FromArgb(38, 53, 68);

                if (!expanded) continue;
                foreach (var region in regions)
                {
                    bool selected = _checked.Contains(region);
                    int rowIndex = _grid.Rows.Add(
                        selected ? CheckState.Checked : CheckState.Unchecked,
                        "     └  " + region.RegionName, "", "",
                        region.Assembly,
                        Station(region.StartStation), Station(region.EndStation),
                        (region.HasMissingTargets ? "⚠ " : "") + region.TargetSummary,
                        region.OverrideColumn);
                    var row = _grid.Rows[rowIndex];
                    row.Tag = region;
                    if (selected) row.DefaultCellStyle.BackColor = _selectedBackground;
                    if (region.HasMissingTargets)
                        row.Cells["Targets"].Style.ForeColor = Color.DarkGoldenrod;
                    if (region.GeometryOverrides > 0)
                        row.Cells["Overrides"].Style.ForeColor = Color.DarkGoldenrod;
                }
            }
            _grid.ClearSelection();
        }
        finally { _grid.ResumeLayout(); }
        int total = _checked.Count;
        int bases = _checked.Select(x => x.BaselineIndex).Distinct().Count();
        _count.Text = total + " de " + _choices.Count + " regiões, " + bases + " baseline(s)" +
            (_surfaces > 0 ? "   |   " + _surfaces + " Corridor Surface(s) não copiada(s)" : "");
        _picker?.ShowSelected(_checked);
    }

    private void ToggleRegion(RegionChoice choice)
    {
        if (!_checked.Add(choice)) _checked.Remove(choice);
        DrawRows();
    }

    private void ToggleBaseline(int baseline)
    {
        var regions = _choices.Where(x => x.BaselineIndex == baseline).ToList();
        bool mark = regions.Any(x => !_checked.Contains(x));
        foreach (var region in regions)
        {
            if (mark) _checked.Add(region);
            else _checked.Remove(region);
        }
        DrawRows();
    }

    private void SetAll(bool value)
    {
        _checked.Clear();
        if (value) foreach (var region in _choices) _checked.Add(region);
        DrawRows();
    }

    private void Invert()
    {
        foreach (var region in _choices)
            if (!_checked.Add(region)) _checked.Remove(region);
        DrawRows();
    }

    private void ToggleExpand()
    {
        var groups = _choices.Select(x => x.BaselineIndex).Distinct().ToList();
        bool expand = groups.Any(x => !_expanded.Contains(x));
        _expanded.Clear();
        if (expand) foreach (int group in groups) _expanded.Add(group);
        DrawRows();
    }

    /// <summary>
    /// Um clique dentro da faixa da regiao, como o Select region from drawing.
    /// O contorno azul e o tooltip acompanham o cursor; o destaque das regioes
    /// marcadas permanece enquanto a janela estiver aberta.
    /// </summary>
    private void SelectFromDrawing()
    {
        try
        {
            var picker = _picker ??= NovoPicker();
            if (picker.AvailableRegions == 0)
            {
                MessageBox.Show(this,
                    "O corredor não possui seções calculadas disponíveis para seleção gráfica.\n" +
                    "Selecione as regiões pela tabela ou reconstrua o Corridor.",
                    "CORRSPLIT", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            RegionChoice? found;
            var doc = (Autodesk.AutoCAD.ApplicationServices.Document)_document!;
            using (doc.Editor.StartUserInteraction(Handle))
                found = picker.PickMany(doc.Editor, choice =>
                {
                    bool marked = _checked.Add(choice);
                    if (!marked) _checked.Remove(choice);
                    picker.ShowSelected(_checked);
                    return marked;
                });

            if (found == null) return;
            _expanded.Add(found.BaselineIndex);
            DrawRows();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is RegionChoice item &&
                    item.BaselineIndex == found.BaselineIndex &&
                    item.RegionIndex == found.RegionIndex)
                {
                    row.Selected = true;
                    if (row.Index >= 0) _grid.FirstDisplayedScrollingRowIndex = row.Index;
                    break;
                }
            }
        }
        catch (System.Exception ex)
        {
            MessageBox.Show(this, "Falha na seleção gráfica: " + ex.Message,
                "CORRSPLIT", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private CorridorRegionPicker NovoPicker() =>
        new((Autodesk.AutoCAD.ApplicationServices.Document)_document!, (AcadDb.ObjectId)_sourceId!, _choices);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // Evitar deixar objetos transient (contornos de selecao) no CAD.
            _picker?.Dispose();
            _picker = null;
        }
        base.Dispose(disposing);
    }

    private void Confirm()
    {
        string name = _name.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) ||
            name.Equals(_origin, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Informe um nome diferente do corredor de origem.",
                "CORRSPLIT", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        Selected = _choices.Where(x => _checked.Contains(x)).ToArray();
        if (Selected.Count == 0)
        {
            MessageBox.Show(this, "Marque pelo menos uma região na árvore.",
                "CORRSPLIT", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        int geometry = Selected.Sum(x => x.GeometryOverrides);
        AllowGeometryLoss = false;
        if (geometry > 0)
        {
            string names = string.Join(", ", Selected.Where(x => x.GeometryOverrides > 0)
                .Select(x => x.RegionName + " (" + x.GeometryOverrides + ")"));
            if (MessageBox.Show(this,
                    geometry + " seção(ões) têm geometria editada no Section Editor: " + names + ".\n\n" +
                    "Essa edição não pode ser copiada pela API. No corredor novo essas estacas " +
                    "ficam com a seção calculada pela assembly (os overrides de parâmetro são copiados).\n\n" +
                    "Continuar mesmo assim?",
                    "CORRSPLIT - Geometria editada",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            AllowGeometryLoss = true;
        }

        if (_move.Checked &&
            MessageBox.Show(this,
                "As " + Selected.Count + " regiões selecionadas serão removidas do corredor " +
                "original APÓS a criação e validação do destino.\n" +
                (_surfaces > 0
                    ? "ATENÇÃO: as " + _surfaces + " Corridor Surfaces não serão copiadas.\n"
                    : "") +
                "Salve uma cópia do DWG antes do teste. Confirma?",
                "CORRSPLIT - Confirmar transferência",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        TargetName = name;
        DialogResult = DialogResult.OK;
        Close();
    }
}
