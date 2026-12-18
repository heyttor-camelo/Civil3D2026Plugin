using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using SD = System.Drawing;
using WF = System.Windows.Forms;
using Civil3D2026Plugin.UI.Common;

namespace Civil3D2026Plugin.Modules.Ifc;

/// <summary>
/// Classes IFC por layer/estilo, so pela janela (pedido do Heyvid em 19/11/2026: "nao quero editar classes
/// via documento de texto algum"). Tipo e nome vem de listas do proprio desenho; a classe de uma lista com
/// a explicacao em portugues (pode digitar outra). Guarda no JSON do projeto (e, se pedir, no padrao).
/// </summary>
internal sealed class IfcMappingWindow
{
    internal static readonly (string Key, string Label)[] Kinds =
    {
        ("LayerName", "Layer"),
        ("ShapeStyleName", "Estilo de shape"),
        ("LinkStyleName", "Estilo de link"),
        ("CodeName", "Code da peça"),
        ("AlignmentStyleName", "Estilo de alinhamento"),
        ("SurfaceStyleName", "Estilo de superfície")
    };

    internal sealed class IfcClass
    {
        public string Cls { get; init; } = "";
        public string Desc { get; init; } = "";
        public string Display => Cls + "  ·  " + Desc;
        public override string ToString() => Cls;
    }

    internal static readonly List<IfcClass> Classes = new()
    {
        new() { Cls = "IfcKerb", Desc = "Meio-fio / sarjeta" },
        new() { Cls = "IfcPavement", Desc = "Pavimento" },
        new() { Cls = "IfcPavement.FLEXIBLE", Desc = "Pavimento flexível" },
        new() { Cls = "IfcPavement.RIGID", Desc = "Pavimento rígido" },
        new() { Cls = "IfcCourse.PAVEMENT", Desc = "Camada de pavimento" },
        new() { Cls = "IfcEarthworksFill.SUBGRADE", Desc = "Subleito" },
        new() { Cls = "IfcEarthworksFill.EMBANKMENT", Desc = "Aterro" },
        new() { Cls = "IfcEarthworksCut", Desc = "Corte" },
        new() { Cls = "IfcSlab", Desc = "Laje / calçada" },
        new() { Cls = "IfcPlate.COVER_PLATE", Desc = "Grelha / tampa" },
        new() { Cls = "IfcFooting.FOOTING_BEAM", Desc = "Viga baldrame" },
        new() { Cls = "IfcSurfaceFeature.PAVEMENTSURFACEMARKING", Desc = "Sinalização horizontal" },
        new() { Cls = "IfcWall", Desc = "Muro" },
        new() { Cls = "IfcRailing", Desc = "Guarda-corpo / defensa" },
        new() { Cls = "IfcGeographicElement.TERRAIN", Desc = "Terreno" },
        new() { Cls = "IfcPipeSegment", Desc = "Tubo" },
        new() { Cls = "IfcDistributionChamberElement", Desc = "Caixa / poço de visita" },
        new() { Cls = "IfcBuildingElementProxy", Desc = "Genérico" }
    };

    internal static string LabelOf(string key) => Kinds.FirstOrDefault(k => k.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Label ?? key;

    internal static string KeyOf(string label) => Kinds.FirstOrDefault(k => k.Label == label).Key ?? label;

    public List<IfcMapRow> Result { get; private set; } = new();

    /// <summary>Marcado: grava tambem no padrao (projetos novos comecam com estas classes).</summary>
    public bool SaveAsDefault { get; private set; }

    private readonly Dictionary<string, List<string>> _names;
    private readonly DialogoNativo _d;
    private readonly WF.DataGridView _grid = new();
    private readonly WF.CheckBox _asDefault;

    public WF.Form Form => _d.Form;

    public static IfcMappingWindow Criar(Database db, IEnumerable<IfcMapRow> rows) => new(DrawingNames(db), rows);

    /// <summary>Janela no padrao §8.1 (sem AutoCAD: as listas de nomes vem prontas).</summary>
    internal IfcMappingWindow(Dictionary<string, List<string>> names, IEnumerable<IfcMapRow> rows)
    {
        _names = names;
        _d = new DialogoNativo("Classes IFC",
            "Classe IFC atribuida a cada layer ou estilo do desenho. Linhas com Exportar desmarcado nao sao gravadas no arquivo; Classe IFC vazia = a extensao decide.\n\n" +
            "Tipo e Nome vem de listas do proprio desenho (pode digitar outro nome). A Classe IFC vem de uma lista com a descricao; pode digitar outra classe IFC 4.3.\n\n" +
            "Definir como padrao: desenhos que ainda nao foram exportados passam a usar esta tabela.",
            "OK", "Grava a tabela no projeto IFC deste desenho.");
        LogView.Atalho(_d.Form, "Ifc");

        var adicionar = _d.Botao("Adicionar", "Nova linha (Layer).");
        var remover = _d.Botao("Remover", "Remove as linhas selecionadas.");
        var padrao = _d.Botao("Restaurar padrao", "Substitui a tabela pelas classes padrao do plugin.");
        _d.Adicionar(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, adicionar, remover, padrao));
        MontarGrade();
        _d.Esticar(_grid);
        _asDefault = _d.NoRodape(_d.Caixa("Definir como padrao", false, "Desenhos que ainda nao foram exportados passam a usar esta tabela."));

        adicionar.Click += (_, _) =>
        {
            int i = AddRow(new IfcMapRow { Mapeamento = "LayerName" });
            _grid.CurrentCell = _grid.Rows[i].Cells[2];
        };
        remover.Click += (_, _) =>
        {
            foreach (WF.DataGridViewRow r in _grid.SelectedRows.Cast<WF.DataGridViewRow>().ToList())
                _grid.Rows.Remove(r);
        };
        padrao.Click += (_, _) =>
        {
            if (WF.MessageBox.Show(_d.Form, "Substituir a tabela pelas classes padrao?", "Classes IFC",
                    WF.MessageBoxButtons.YesNo, WF.MessageBoxIcon.Question) == WF.DialogResult.Yes)
                Load(IfcCriteria.DefaultRows());
        };
        _d.Validar = Save;
        Load(rows);
    }

    private void Load(IEnumerable<IfcMapRow> rows)
    {
        _grid.Rows.Clear();
        foreach (IfcMapRow r in rows)
            AddRow(r);
        int altura = _grid.ColumnHeadersHeight + Math.Min(Math.Max(_grid.Rows.Count, 6), 18) * _grid.RowTemplate.Height + 4;
        _grid.AutoResizeColumns(WF.DataGridViewAutoSizeColumnsMode.AllCells);
        foreach (WF.DataGridViewColumn col in _grid.Columns)
        {
            if (col.Name == "Obs")
                continue;
            int w = WF.TextRenderer.MeasureText(col.HeaderText, _grid.Font).Width;
            foreach (WF.DataGridViewRow r in _grid.Rows)
                w = Math.Max(w, WF.TextRenderer.MeasureText(r.Cells[col.Index].FormattedValue?.ToString() ?? "", _grid.Font).Width);
            col.Width = Math.Max(col.Width, w + (col is WF.DataGridViewComboBoxColumn ? 36 : 16));
        }
        int largura = _grid.Columns.Cast<WF.DataGridViewColumn>().Where(c => c.Name != "Obs").Sum(c => c.Width + 18) + 260 + WF.SystemInformation.VerticalScrollBarWidth + 4;
        _grid.MinimumSize = new SD.Size(largura, altura);
    }

    private void MontarGrade()
    {
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = WF.DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = true;
        _grid.BackgroundColor = SD.SystemColors.Window;
        _grid.EditMode = WF.DataGridViewEditMode.EditOnEnter;
        _grid.ShowCellToolTips = true;
        _grid.Columns.Add(new WF.DataGridViewCheckBoxColumn { Name = "Exportar", HeaderText = "Exportar", ToolTipText = "Desmarcado: estes objetos nao vao para o IFC." });
        var tipo = new WF.DataGridViewComboBoxColumn { Name = "Tipo", HeaderText = "Tipo", FlatStyle = WF.FlatStyle.Flat, ToolTipText = "Por onde o objeto e reconhecido." };
        tipo.Items.AddRange(Kinds.Select(k => (object)k.Label).ToArray());
        tipo.MinimumWidth = 150;
        _grid.Columns.Add(tipo);
        _grid.Columns.Add(new WF.DataGridViewComboBoxColumn { Name = "Nome", HeaderText = "Nome", FlatStyle = WF.FlatStyle.Flat, MinimumWidth = 180, ToolTipText = "Layer ou estilo do desenho (pode digitar)." });
        var classe = new WF.DataGridViewComboBoxColumn { Name = "Classe", HeaderText = "Classe IFC", FlatStyle = WF.FlatStyle.Flat, MinimumWidth = 200, ToolTipText = "Classe IFC 4.3 (pode digitar outra). Vazio = automatica." };
        classe.Items.Add("");
        classe.Items.AddRange(Classes.Select(c => (object)c.Cls).ToArray());
        _grid.Columns.Add(classe);
        _grid.Columns.Add(new WF.DataGridViewTextBoxColumn { Name = "Desc", HeaderText = "Descricao", ReadOnly = true, MinimumWidth = 120 });
        _grid.Columns.Add(new WF.DataGridViewTextBoxColumn { Name = "Obs", HeaderText = "Observacao", MinimumWidth = 160, AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill });
        _grid.Columns["Desc"]!.DefaultCellStyle.ForeColor = SD.SystemColors.GrayText;

        // Combos de Nome e Classe aceitam texto digitado (vira item da celula).
        _grid.EditingControlShowing += (_, e) =>
        {
            if (e.Control is WF.ComboBox cb)
            {
                string col = _grid.Columns[_grid.CurrentCell.ColumnIndex].Name;
                cb.DropDownStyle = col is "Nome" or "Classe" ? WF.ComboBoxStyle.DropDown : WF.ComboBoxStyle.DropDownList;
                cb.MaxDropDownItems = 20;
            }
        };
        _grid.CellValidating += (_, e) =>
        {
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col is not ("Nome" or "Classe") || _grid.Rows[e.RowIndex].Cells[e.ColumnIndex] is not WF.DataGridViewComboBoxCell cell)
                return;
            string texto = (e.FormattedValue?.ToString() ?? "").Trim();
            if (!cell.Items.Contains(texto))
                cell.Items.Add(texto);
            if (_grid.EditingControl is WF.ComboBox cb)
            {
                if (!cb.Items.Contains(texto))
                    cb.Items.Add(texto);
                cb.SelectedItem = texto;
            }
            cell.Value = texto;
        };
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty && _grid.CurrentCell is WF.DataGridViewComboBoxCell or WF.DataGridViewCheckBoxCell
                && _grid.Columns[_grid.CurrentCell!.ColumnIndex].Name is "Tipo" or "Exportar")
                _grid.CommitEdit(WF.DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex < 0)
                return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Tipo")
                PreencherNomes(_grid.Rows[e.RowIndex]);
            else if (col == "Classe")
                AtualizarDescricao(_grid.Rows[e.RowIndex]);
        };
        _grid.DataError += (_, e) => e.ThrowException = false;
    }

    private int AddRow(IfcMapRow r)
    {
        int i = _grid.Rows.Add();
        WF.DataGridViewRow row = _grid.Rows[i];
        row.Cells["Exportar"].Value = r.Exportar;
        row.Cells["Tipo"].Value = LabelOf(r.Mapeamento);
        PreencherNomes(row);
        var nome = (WF.DataGridViewComboBoxCell)row.Cells["Nome"];
        if (!nome.Items.Contains(r.Nome))
            nome.Items.Add(r.Nome);
        nome.Value = r.Nome;
        var classe = (WF.DataGridViewComboBoxCell)row.Cells["Classe"];
        string cls = (r.ClasseIfc ?? "").Trim();
        if (!classe.Items.Contains(cls))
            classe.Items.Add(cls);
        classe.Value = cls;
        row.Cells["Obs"].Value = r.Observacao;
        AtualizarDescricao(row);
        return i;
    }

    private void PreencherNomes(WF.DataGridViewRow row)
    {
        var cell = (WF.DataGridViewComboBoxCell)row.Cells["Nome"];
        string atual = cell.Value?.ToString() ?? "";
        cell.Items.Clear();
        if (_names.TryGetValue(KeyOf(row.Cells["Tipo"].Value?.ToString() ?? "Layer"), out List<string>? l))
            cell.Items.AddRange(l.Cast<object>().ToArray());
        if (!cell.Items.Contains(atual))
            cell.Items.Add(atual);
        cell.Value = atual;
    }

    private static void AtualizarDescricao(WF.DataGridViewRow row)
    {
        string cls = row.Cells["Classe"].Value?.ToString() ?? "";
        string desc = string.IsNullOrWhiteSpace(cls)
            ? "Automatica"
            : Classes.FirstOrDefault(c => c.Cls.Equals(cls, StringComparison.OrdinalIgnoreCase))?.Desc ?? "";
        row.Cells["Desc"].Value = desc;
        row.Cells["Classe"].ToolTipText = desc;
    }

    private bool Save()
    {
        _grid.EndEdit();
        Result = _grid.Rows.Cast<WF.DataGridViewRow>()
            .Select(r => (Tipo: r.Cells["Tipo"].Value?.ToString() ?? "Layer", Nome: (r.Cells["Nome"].Value?.ToString() ?? "").Trim(),
                Exportar: r.Cells["Exportar"].Value is true, Classe: (r.Cells["Classe"].Value?.ToString() ?? "").Trim(), Obs: r.Cells["Obs"].Value?.ToString() ?? ""))
            .Where(r => r.Nome.Length > 0)
            .Select(r => new IfcMapRow { Mapeamento = KeyOf(r.Tipo), Nome = r.Nome, Exportar = r.Exportar, ClasseIfc = r.Exportar ? r.Classe : "", Observacao = r.Obs })
            .ToList();
        SaveAsDefault = _asDefault.Checked;
        return true;
    }
    /// <summary>Layers e estilos do desenho, para as listas de nome.</summary>
    private static Dictionary<string, List<string>> DrawingNames(Database db)
    {
        var d = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        using Transaction tr = db.TransactionManager.StartTransaction();
        try
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            d["LayerName"] = lt.Cast<ObjectId>().Select(id => ((LayerTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch
        {
            d["LayerName"] = new List<string>();
        }
        object? styles = null;
        try
        {
            styles = Autodesk.Civil.ApplicationServices.CivilDocument.GetCivilDocument(db).Styles;
        }
        catch
        {
            // Sem Civil: so layers.
        }
        foreach ((string key, string prop) in new[] { ("ShapeStyleName", "ShapeStyles"), ("LinkStyleName", "LinkStyles"), ("AlignmentStyleName", "AlignmentStyles"), ("SurfaceStyleName", "SurfaceStyles") })
        {
            var names = new List<string>();
            try
            {
                // Por reflexao: as colecoes de estilo variam entre builds do Civil 2026.
                if (styles?.GetType().GetProperty(prop)?.GetValue(styles) is IEnumerable col)
                {
                    foreach (object o in col)
                    {
                        if (o is ObjectId id && tr.GetObject(id, OpenMode.ForRead) is DBObject s && s.GetType().GetProperty("Name")?.GetValue(s) is string n)
                            names.Add(n);
                    }
                }
            }
            catch
            {
                // Lista vazia: digita o nome.
            }
            d[key] = names.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }
        // Codes usuais das subassemblies do projeto (a lista aceita digitar outro).
        d["CodeName"] = new List<string> { "SARJETA", "GUIA", "BASE", "PAVIMENTO1", "PAVIMENTO2" };
        tr.Commit();
        return d;
    }
}
