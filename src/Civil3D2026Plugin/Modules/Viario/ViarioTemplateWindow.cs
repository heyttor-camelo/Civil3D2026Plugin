using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Janela de modelos de intersecao (padrao §8.1, Windows Forms): lista de modelos, secoes, parametros e
/// pre-visualizacao desenhada pelo proprio motor da rede. Nao toca no AutoCAD (pode ser fotografada fora do Civil).
/// </summary>
internal sealed class ViarioTemplateWindow
{
    private readonly List<IntersectionTemplate> _templates = ViarioTemplates.All();
    private readonly List<RoadSection> _sections;
    private readonly DialogoNativo _d;
    private readonly WF.ListBox _list = new() { IntegralHeight = false };
    private readonly Vista _vista = new();
    private readonly WF.TableLayoutPanel _fields;
    private readonly WF.ComboBox _principal = Combo();
    private readonly WF.ComboBox _secundaria = Combo();
    private readonly WF.ComboBox _anel = Combo();
    private readonly WF.Label _notes;
    private bool _building;

    public WF.Form Form => _d.Form;

    public IntersectionTemplate? Selected { get; private set; }

    /// <summary>Secoes escolhidas (guardadas ao clicar Inserir, para ler depois de fechar a janela).</summary>
    public TemplateSections Sections => _escolhidas ?? Ler();

    private TemplateSections? _escolhidas;

    private TemplateSections Ler() => new()
    {
        Principal = SectionOf(_principal),
        Secundaria = SectionOf(_secundaria),
        Anel = SectionOf(_anel)
    };

    public ViarioTemplateWindow(List<RoadSection> sections, RoadSection current)
    {
        _sections = sections;
        _d = new DialogoNativo("Modelos de intersecao",
            "Escolha o modelo, as secoes de cada via e os parametros; a vista mostra o resultado calculado pelo motor da rede.\n\n" +
            "Linhas: branco = pista, ciano = face do meio-fio, verde = costas do meio-fio, cinza = alinhamento, laranja = canteiro, vermelho tracejado = eixos.\n\n" +
            "Depois de Inserir: clique o ponto da intersecao e gire com o mouse (ou digite o angulo). " +
            "Os eixos entram na rede e podem ser editados como qualquer outro.",
            "Inserir", "Fecha a janela e pede o ponto e o angulo da intersecao no desenho.");
        LogView.Atalho(_d.Form, "Viario");

        // Modelos.
        foreach (IntersectionTemplate t in _templates)
            _list.Items.Add(t.Name);
        int larguraLista = _templates.Select(t => WF.TextRenderer.MeasureText(t.Name, _d.Form.Font).Width).DefaultIfEmpty(120).Max() + 30;
        _list.MinimumSize = new SD.Size(Math.Max(160, larguraLista), 200);
        _list.Dock = WF.DockStyle.Fill;
        _list.SelectedIndexChanged += (_, _) => OnTemplateChanged();
        _d.Dica(_list, "Modelo de intersecao.");

        _vista.MinimumSize = new SD.Size(440, 360);
        _vista.Dock = WF.DockStyle.Fill;
        _vista.Margin = new WF.Padding(6, 3, 6, 3);

        // Secoes e parametros.
        WF.TableLayoutPanel secoes = DialogoNativo.Campos(
            (_d.Rotulo("Principal", "Secao da via principal."), _principal),
            (_d.Rotulo("Secundaria", "Secao da via secundaria."), _secundaria),
            (_d.Rotulo("Anel", "Secao do anel da rotatoria (so nos modelos com rotatoria)."), _anel));
        _fields = DialogoNativo.Campos();
        _notes = new WF.Label { AutoSize = true, ForeColor = SD.Color.DarkOrange, MaximumSize = new SD.Size(300, 0), Margin = new WF.Padding(3, 6, 3, 3) };
        var lado = new WF.TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0) };
        lado.Controls.Add(Grupo("Secoes", secoes), 0, 0);
        lado.Controls.Add(Grupo("Parametros", _fields), 0, 1);
        lado.Controls.Add(_notes, 0, 2);

        var grade = new WF.TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, Margin = new WF.Padding(0) };
        grade.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        grade.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        grade.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        grade.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        grade.Controls.Add(_list, 0, 0);
        grade.Controls.Add(_vista, 1, 0);
        grade.Controls.Add(lado, 2, 0);
        _d.Esticar(grade);

        foreach (WF.ComboBox combo in new[] { _principal, _secundaria, _anel })
        {
            foreach (RoadSection s in _sections)
                combo.Items.Add($"{s.Name} (pista {N(s.Pista)}" + (s.Canteiro > 0 ? $", canteiro {N(s.Canteiro)}" : "") + (s.PorFaixas ? ", por faixas" : "") + ")");
            combo.DropDownWidth = Math.Max(combo.Width, combo.Items.Cast<string>().Select(x => WF.TextRenderer.MeasureText(x, _d.Form.Font).Width).DefaultIfEmpty(0).Max() + 24);
            combo.SelectedIndex = Math.Max(0, _sections.FindIndex(s => s.Id == current.Id));
            combo.SelectedIndexChanged += (_, _) => RenderPreview();
            _d.Dica(combo, "Secao (pista, meio-fio, canteiro) usada no calculo.");
        }

        _d.Validar = () =>
        {
            Selected = _list.SelectedIndex >= 0 ? _templates[_list.SelectedIndex] : null;
            _escolhidas = Ler();
            if (Selected is null)
                _d.Aviso("Escolha um modelo.");
            return Selected is not null;
        };

        if (_list.Items.Count > 0)
            _list.SelectedIndex = 0;
    }

    private static WF.ComboBox Combo() => new() { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 190 };

    private static WF.GroupBox Grupo(string titulo, WF.Control conteudo)
    {
        var g = new WF.GroupBox { Text = titulo, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Dock = WF.DockStyle.Fill, Padding = new WF.Padding(6, 4, 6, 4), Margin = new WF.Padding(0, 0, 0, 6) };
        conteudo.Dock = WF.DockStyle.Fill;
        g.Controls.Add(conteudo);
        return g;
    }

    private RoadSection SectionOf(WF.ComboBox combo) =>
        _sections[Math.Clamp(combo.SelectedIndex, 0, _sections.Count - 1)];

    private void OnTemplateChanged()
    {
        if (_list.SelectedIndex < 0)
            return;

        IntersectionTemplate t = _templates[_list.SelectedIndex];
        _building = true;
        _d.Dicas.SetToolTip(_list, t.Name + ": " + t.Description);
        _d.Dicas.SetToolTip(_vista, t.Name + ": " + t.Description);
        _anel.Enabled = t.UsesRing;

        _fields.SuspendLayout();
        _fields.Controls.Clear();
        _fields.RowStyles.Clear();
        _fields.RowCount = 0;
        foreach (TemplateParam p in t.Params)
        {
            var box = new WF.TextBox { Text = N(p.Value), Width = 80 };
            TemplateParam param = p;
            box.TextChanged += (_, _) =>
            {
                string text = box.Text.Replace(',', '.');
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                {
                    param.Value = v;
                    box.BackColor = SD.SystemColors.Window;
                    RenderPreview();
                }
                else
                {
                    box.BackColor = SD.Color.MistyRose;
                }
            };
            int r = _fields.RowCount++;
            _fields.RowStyles.Add(new WF.RowStyle(WF.SizeType.AutoSize));
            WF.Label rotulo = _d.Rotulo(p.Label, p.Label);
            rotulo.Anchor = WF.AnchorStyles.Left;
            _fields.Controls.Add(rotulo, 0, r);
            _fields.Controls.Add(box, 1, r);
            _d.Dica(box, p.Label);
        }
        _fields.ResumeLayout();

        _building = false;
        RenderPreview();
    }

    private void RenderPreview()
    {
        if (_building || _list.SelectedIndex < 0)
            return;

        IntersectionTemplate t = _templates[_list.SelectedIndex];
        TemplateSections sections = Sections;
        var shapes = new List<(List<V2> Points, SD.Color Cor, float Espessura, bool Tracejada)>();
        try
        {
            TemplateBuild build = t.Build(sections);
            ViarioResult result = ViarioTemplates.Compute(build, sections, new List<AxisInput>(), new EngineSettings(), new V2(0, 0), 0.0, out List<AxisInput> placed);
            _notes.Text = string.Join("\n", build.Notes.Concat(result.Warnings.Distinct().Take(4)));
            foreach (AxisInput axis in placed)
                shapes.Add((Sample(axis.Path.Segs), SD.Color.IndianRed, 1f, true));
            foreach (OutputLine line in result.Lines)
                shapes.Add((Sample(line.Segs), CorDe(line.Level), line.Level == EdgeLevel.FaceMF ? 1.6f : 1f, false));
        }
        catch (Exception ex)
        {
            _notes.Text = "Erro no modelo: " + ex.Message;
        }
        _vista.Formas = shapes;
        _vista.Invalidate();
    }

    private static SD.Color CorDe(EdgeLevel level) => level switch
    {
        EdgeLevel.Pista => SD.Color.WhiteSmoke,
        EdgeLevel.FaceMF => SD.Color.Cyan,
        EdgeLevel.CostasMF => SD.Color.LimeGreen,
        EdgeLevel.Alinhamento => SD.Color.Gray,
        EdgeLevel.Canteiro => SD.Color.Orange,
        _ => SD.Color.Magenta
    };

    private static List<V2> Sample(IEnumerable<Seg> segs)
    {
        List<V2> pts = new();
        foreach (Seg s in segs)
        {
            int n = s.IsArc ? 12 : 1;
            for (int k = pts.Count == 0 ? 0 : 1; k <= n; k++)
                pts.Add(s.PointAt(k / (double)n));
        }

        return pts;
    }

    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Vista grafica (fundo escuro como o model space), redesenhada ao mudar de tamanho.</summary>
    private sealed class Vista : WF.Panel
    {
        public List<(List<V2> Points, SD.Color Cor, float Espessura, bool Tracejada)> Formas { get; set; } = new();

        public Vista()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = SD.Color.FromArgb(33, 40, 48);
            BorderStyle = WF.BorderStyle.FixedSingle;
        }

        protected override void OnPaint(WF.PaintEventArgs e)
        {
            base.OnPaint(e);
            List<V2> all = Formas.SelectMany(sh => sh.Points).ToList();
            double w = ClientSize.Width, h = ClientSize.Height;
            if (all.Count == 0 || w < 20 || h < 20)
                return;

            double minX = all.Min(p => p.X), maxX = all.Max(p => p.X);
            double minY = all.Min(p => p.Y), maxY = all.Max(p => p.Y);
            double scale = 0.92 * Math.Min(w / Math.Max(maxX - minX, 1e-6), h / Math.Max(maxY - minY, 1e-6));
            double cx = (minX + maxX) / 2.0, cy = (minY + maxY) / 2.0;

            e.Graphics.SmoothingMode = SD.Drawing2D.SmoothingMode.AntiAlias;
            foreach ((List<V2> pts, SD.Color cor, float esp, bool tracejada) in Formas)
            {
                if (pts.Count < 2)
                    continue;
                using var pen = new SD.Pen(cor, esp * DeviceDpi / 96f);
                if (tracejada)
                    pen.DashPattern = new[] { 6f, 4f };
                SD.PointF[] p = pts.Select(v => new SD.PointF((float)((w / 2.0) + ((v.X - cx) * scale)), (float)((h / 2.0) - ((v.Y - cy) * scale)))).ToArray();
                e.Graphics.DrawLines(pen, p);
            }
        }
    }
}