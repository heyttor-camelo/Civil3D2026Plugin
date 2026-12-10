using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.FeatureLines;

/// <summary>
/// Copia da janela "Weed Vertices" do Civil 3D (recurso 17108 do AeccUiLandRes.dll: 189 x 182 unidades de dialogo,
/// MS Shell Dlg 8; aqui 1 unidade = 1,5 x 1,625 px a 96 dpi), com uma linha a mais: "Weed only elevation points".
/// Aparencia de janela nativa do Windows de proposito (pedido do Heyvid: copia fiel), nao o tema do plugin.
/// DialogResult.Retry = o botao de medir o comprimento no desenho.
/// </summary>
internal sealed class FeatureLineWeedDialog : Form
{
    private const int Extra = 14; // unidades de dialogo da linha nova

    private readonly Func<WeedOptions, int> _recalc;
    private readonly Func<double, string> _fmtAngle, _fmtGrade, _fmtLength;
    private readonly int _total;
    private readonly CheckBox _chkAngle, _chkGrade, _chkLength, _chkDist, _chkOnlyElev;
    private readonly TextBox _txtAngle, _txtGrade, _txtLength, _txtDist;
    private readonly Button _btnPick;
    private readonly Label _lblCount;
    private bool _loading = true;

    public FeatureLineWeedDialog(
        WeedOptions options,
        int totalVertices,
        Func<WeedOptions, int> recalc,
        Func<double, string> fmtAngle,
        Func<double, string> fmtGrade,
        Func<double, string> fmtLength)
    {
        Options = options.Clone();
        _total = totalVertices;
        _recalc = recalc;
        _fmtAngle = fmtAngle;
        _fmtGrade = fmtGrade;
        _fmtLength = fmtLength;

        Text = "Weed Vertices";
        Font = new Font("Segoe UI", 8.25f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(X(189), Y(182 + Extra));

        var grpFactors = new GroupBox { Text = "Weeding Factors", Bounds = R(7, 6, 171, 80) };
        _chkAngle = Check("Angle", 18, 24, 42);
        _txtAngle = Edit(73, 24);
        _chkGrade = Check("Grade", 18, 43, 42);
        _txtGrade = Edit(73, 43);
        _chkLength = Check("Length", 18, 62, 42);
        _txtLength = Edit(73, 62);
        _btnPick = new Button { Bounds = R(137, 61, 16, 14), Image = PickImage(), FlatStyle = FlatStyle.Standard };
        var grpClose = new GroupBox { Text = "Close Point Removal", Bounds = R(7, 94, 171, 38) };
        _chkDist = Check("3D distance", 18, 112, 52);
        _txtDist = Edit(71, 112);
        _chkOnlyElev = Check("Weed only elevation points", 9, 138, 169);
        _lblCount = new Label { Bounds = R(9, 140 + Extra, 169, 10), AutoSize = false };
        var ok = new Button { Text = "OK", Bounds = R(10, 159 + Extra, 52, 14), FlatStyle = FlatStyle.System };
        var cancel = new Button { Text = "Cancel", Bounds = R(66, 159 + Extra, 52, 14), FlatStyle = FlatStyle.System, DialogResult = DialogResult.Cancel };
        var help = new Button { Text = "Help", Bounds = R(122, 159 + Extra, 52, 14), FlatStyle = FlatStyle.System };

        // As posicoes acima sao as do recurso nativo (relativas a janela); dentro do grupo viram relativas a ele.
        int tab = 0;
        foreach (Control c in new Control[] { _chkAngle, _txtAngle, _chkGrade, _txtGrade, _chkLength, _txtLength, _btnPick })
        {
            c.Location = new Point(c.Left - grpFactors.Left, c.Top - grpFactors.Top);
            c.TabIndex = tab++;
            grpFactors.Controls.Add(c);
        }

        foreach (Control c in new Control[] { _chkDist, _txtDist })
        {
            c.Location = new Point(c.Left - grpClose.Left, c.Top - grpClose.Top);
            c.TabIndex = tab++;
            grpClose.Controls.Add(c);
        }

        Controls.AddRange(new Control[] { grpFactors, grpClose, _chkOnlyElev, _lblCount, ok, cancel, help });
        tab = 0;
        foreach (Control c in Controls)
            c.TabIndex = tab++;
        AcceptButton = ok;
        CancelButton = cancel;

        var tips = new ToolTip();
        tips.SetToolTip(_chkAngle, "Sai o vértice cuja deflexão em planta é menor que este ângulo.");
        tips.SetToolTip(_chkGrade, "Sai o vértice em que a rampa muda menos que este valor.");
        tips.SetToolTip(_chkLength, "Sai o vértice quando o anterior e o seguinte estão a até esta distância.");
        tips.SetToolTip(_btnPick, "Medir o comprimento no desenho");
        tips.SetToolTip(_chkDist, "Sai o vértice a menos desta distância (3D) do anterior.");
        tips.SetToolTip(_chkOnlyElev, "Ligado: só pontos de elevação saem; nenhum PI é removido.\nDesligado: igual ao WEEDFEATURES do Civil 3D.");

        _chkAngle.Checked = Options.UseAngle;
        _chkGrade.Checked = Options.UseGrade;
        _chkLength.Checked = Options.UseLength;
        _chkDist.Checked = Options.UseDistance3D;
        _chkOnlyElev.Checked = Options.OnlyElevationPoints;
        ShowValues();

        foreach (CheckBox c in new[] { _chkAngle, _chkGrade, _chkLength, _chkDist, _chkOnlyElev })
            c.CheckedChanged += (_, _) => Changed();
        foreach (TextBox t in new[] { _txtAngle, _txtGrade, _txtLength, _txtDist })
            t.Leave += (_, _) => Changed();
        _btnPick.Click += (_, _) =>
        {
            Changed();
            DialogResult = DialogResult.Retry;
            Close();
        };
        ok.Click += (_, _) =>
        {
            Changed();
            DialogResult = DialogResult.OK;
            Close();
        };
        help.Click += (_, _) => OpenHelp();
        HelpRequested += (_, e) =>
        {
            OpenHelp();
            e.Handled = true;
        };

        _loading = false;
        Shown += (_, _) => Changed();
    }

    public WeedOptions Options { get; }

    private static int X(int dlu) => (int)Math.Round(dlu * 1.5);

    private static int Y(int dlu) => (int)Math.Round(dlu * 1.625);

    private static Rectangle R(int x, int y, int w, int h) => new(X(x), Y(y), X(w), Y(h));

    private static CheckBox Check(string text, int x, int y, int w) =>
        new() { Text = text, Bounds = R(x, y, w, 12), FlatStyle = FlatStyle.System };

    private static TextBox Edit(int x, int y) => new() { Bounds = R(x, y, 59, 12), AutoSize = false };

    /// <summary>Icone do botao de medir no desenho (mira com seta), desenhado aqui para nao depender de recurso.</summary>
    private static Bitmap PickImage()
    {
        var bmp = new Bitmap(16, 16);
        using Graphics g = Graphics.FromImage(bmp);
        using var gray = new Pen(Color.FromArgb(110, 110, 110));
        g.DrawLine(gray, 1, 6, 11, 6);
        g.DrawLine(gray, 6, 1, 6, 11);
        g.DrawRectangle(gray, 4, 4, 4, 4);
        Point[] arrow = { new(8, 8), new(8, 15), new(10, 13), new(12, 15), new(13, 14), new(11, 12), new(14, 12) };
        g.FillPolygon(Brushes.White, arrow);
        g.DrawPolygon(Pens.Black, arrow);
        return bmp;
    }

    private static void OpenHelp()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://help.autodesk.com/view/CIV3D/2026/ENU/?guid=GUID-F31D6CDF-B8CA-4D2C-A1B2-CB0EF5C3B85F") { UseShellExecute = true });
        }
        catch
        {
            // sem navegador: nada a fazer
        }
    }

    private static bool TryNumber(string text, out double value)
    {
        Match m = Regex.Match(text.Trim(), @"^[-+]?\d*[.,]?\d+(?:[eE][-+]?\d+)?");
        if (m.Success && double.TryParse(m.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            value = Math.Abs(value);
            return true;
        }

        value = 0;
        return false;
    }

    private void ShowValues()
    {
        _txtAngle.Text = _fmtAngle(Options.Angle);
        _txtGrade.Text = _fmtGrade(Options.Grade);
        _txtLength.Text = _fmtLength(Options.Length);
        _txtDist.Text = _fmtLength(Options.Distance3D);
        _txtAngle.Enabled = _chkAngle.Checked;
        _txtGrade.Enabled = _chkGrade.Checked;
        _txtLength.Enabled = _chkLength.Checked;
        _btnPick.Enabled = _chkLength.Checked;
        _txtDist.Enabled = _chkDist.Checked;
    }

    /// <summary>Le a janela, refaz a contagem e o preview (ao marcar uma caixa ou sair de um campo, como no nativo).</summary>
    private void Changed()
    {
        if (_loading)
            return;
        _loading = true;
        try
        {
            Options.UseAngle = _chkAngle.Checked;
            Options.UseGrade = _chkGrade.Checked;
            Options.UseLength = _chkLength.Checked;
            Options.UseDistance3D = _chkDist.Checked;
            Options.OnlyElevationPoints = _chkOnlyElev.Checked;
            if (TryNumber(_txtAngle.Text, out double a))
                Options.Angle = a * Math.PI / 180;
            if (TryNumber(_txtGrade.Text, out double g))
                Options.Grade = g / 100;
            if (TryNumber(_txtLength.Text, out double l))
                Options.Length = l;
            if (TryNumber(_txtDist.Text, out double d))
                Options.Distance3D = d;
            ShowValues();
            int n = _recalc(Options);
            _lblCount.Text = string.Format(CultureInfo.InvariantCulture, "{0} of {1} vertices will be weeded", n, _total);
        }
        finally
        {
            _loading = false;
        }
    }
}
