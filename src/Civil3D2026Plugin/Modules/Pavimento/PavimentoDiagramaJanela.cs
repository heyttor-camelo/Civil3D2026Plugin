using System.Globalization;

using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Propriedades do diagrama linear do DWG, no molde da aba Bands do Profile View Properties: lista das linhas (bands)
/// com visibilidade, titulo, altura e ordem, e as medidas gerais. Nao toca no AutoCAD (pode ser aberta fora do Civil).
/// </summary>
internal static class PavimentoDiagramaJanela
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    private static bool Num(string t, out double v)
        => double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    private static string NomeDaChave(LinhaOpcao padrao)
        => padrao.Chave == DiagramaLinear.ChaveAreas ? "Áreas" : "Faixa " + padrao.Chave[1..];

    /// <summary>
    /// <paramref name="atual"/>: propriedades em edicao; <paramref name="padrao"/>: as linhas que a via tem, com o titulo
    /// padrao de cada uma. O resultado traz so as propriedades (use <see cref="PavDiagrama.CopiarOpcoes"/>).
    /// </summary>
    internal static (WF.Form Janela, Func<PavDiagrama?> Resultado) Criar(PavDiagrama atual, List<LinhaOpcao> padrao, string tituloPadrao)
    {
        var d = new DialogoNativo("Propriedades do diagrama linear",
            "Diagrama linear do pavimento desenhado no DWG.\n\n" +
            "Bands: uma linha por faixa e a das áreas. Marque as que aparecem, mude o título e a " +
            "altura (em branco = altura geral) e use as setas para a ordem.\n" +
            "Station labels: escreve a estaca nas pontas de cada barra, na própria linha da faixa.\n" +
            "Text height: os demais tamanhos acompanham. A fonte vem do Text style PAV-DIAGRAMA, que você edita no STYLE.\n" +
            "Horizontal scale: unidades do desenho por metro de via.\n" +
            "Major interval: estacas entre os números da régua (0 = automático).\n" +
            "Bar label: o que o texto de cada barra mostra quando cabe.\n\n" +
            "As mesmas medidas mudam pelos grips da moldura.",
            "Aplicar", "Redesenha o diagrama com estas propriedades. U desfaz.");

        var grade = new WF.DataGridView
        {
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, AllowUserToOrderColumns = false,
            RowHeadersVisible = false, MultiSelect = false,
            ColumnHeadersHeightSizeMode = WF.DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            BackgroundColor = SD.SystemColors.Window, BorderStyle = WF.BorderStyle.Fixed3D,
            SelectionMode = WF.DataGridViewSelectionMode.FullRowSelect, EditMode = WF.DataGridViewEditMode.EditOnKeystrokeOrF2,
            MinimumSize = new SD.Size(430, 190), Margin = new WF.Padding(0),
        };
        grade.Columns.Add(new WF.DataGridViewCheckBoxColumn { Name = "ver", HeaderText = "", Width = 28, ToolTipText = "Band visível no diagrama." });
        grade.Columns.Add(new WF.DataGridViewTextBoxColumn { Name = "band", HeaderText = "Band", Width = 130, ReadOnly = true, SortMode = WF.DataGridViewColumnSortMode.NotSortable });
        grade.Columns.Add(new WF.DataGridViewTextBoxColumn
        {
            Name = "titulo", HeaderText = "Title", AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill, SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Texto na coluna da esquerda. Em branco = o padrão.",
        });
        var colAlt = new WF.DataGridViewTextBoxColumn
        {
            Name = "altura", HeaderText = "Height", Width = 70, SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Altura desta band. Em branco = a altura geral.",
        };
        colAlt.DefaultCellStyle.Alignment = WF.DataGridViewContentAlignment.MiddleRight;
        grade.Columns.Add(colAlt);
        grade.DataError += (_, e) => { e.ThrowException = false; DialogoNativo.Registrar("PAVIMENTO", "Janela do diagrama: " + e.Exception?.Message, null); };
        // a caixa de marcar vale no clique, sem esperar sair da celula
        grade.CurrentCellDirtyStateChanged += (_, _) => { if (grade.IsCurrentCellDirty && grade.CurrentCell is WF.DataGridViewCheckBoxCell) grade.CommitEdit(WF.DataGridViewDataErrorContexts.Commit); };

        void Linha(LinhaOpcao l)
        {
            LinhaOpcao p = padrao.First(x => x.Chave == l.Chave);
            int i = grade.Rows.Add(l.Visivel, NomeDaChave(p), l.Titulo.Length > 0 ? l.Titulo : p.Titulo, l.Altura > 0 ? l.Altura.ToString("0.##", Br) : "");
            grade.Rows[i].Tag = p;
        }
        foreach (LinhaOpcao l in DiagramaLinear.Resolver(padrao, atual.Linhas)) Linha(l);
        d.Dica(grade, "Bands do diagrama, de cima para baixo.");

        void Mover(int passo)
        {
            if (grade.CurrentRow is not WF.DataGridViewRow r) return;
            int i = r.Index, j = i + passo;
            if (j < 0 || j >= grade.Rows.Count) return;
            grade.EndEdit();
            grade.Rows.RemoveAt(i);
            grade.Rows.Insert(j, r);
            grade.CurrentCell = grade.Rows[j].Cells[1];
        }
        WF.Button cima = d.Botao("▲", "Move a band selecionada para cima.");
        WF.Button baixo = d.Botao("▼", "Move a band selecionada para baixo.");
        cima.AutoSize = baixo.AutoSize = false; cima.Width = baixo.Width = 30; cima.Height = baixo.Height = 24;
        cima.Click += (_, _) => Mover(-1);
        baixo.Click += (_, _) => Mover(1);
        var quadro = new WF.TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = false, Dock = WF.DockStyle.Fill, Margin = new WF.Padding(0), MinimumSize = new SD.Size(470, 190) };
        quadro.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
        quadro.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
        quadro.RowStyles.Add(new WF.RowStyle(WF.SizeType.Percent, 100f));
        grade.Dock = WF.DockStyle.Fill;
        quadro.Controls.Add(grade, 0, 0);
        quadro.Controls.Add(DialogoNativo.Fluxo(WF.FlowDirection.TopDown, cima, baixo), 1, 0);
        d.Esticar(quadro);

        var titulo = d.Dica(new WF.TextBox { Text = atual.Titulo ?? tituloPadrao, Width = 330 }, "Título em cima do diagrama. Em branco = sem título.");
        var texto = d.Dica(new WF.TextBox { Text = atual.Texto.ToString("0.###", Br), Width = 70 }, "Altura do texto, em unidades do desenho.");
        var altura = d.Dica(new WF.TextBox { Text = atual.AlturaLinha.ToString("0.###", Br), Width = 70 }, "Altura geral das bands.");
        var escala = d.Dica(new WF.TextBox { Text = atual.EscalaH.ToString("0.####", Br), Width = 70 }, "Unidades do desenho por metro de via.");
        var cada = d.Dica(new WF.TextBox { Text = atual.CadaEstaca.ToString(Br), Width = 70 }, "Estacas entre os números da régua. 0 = automático.");
        WF.CheckBox rCima = d.Caixa("Top", atual.ReguaCimaLigada, "Régua de estacas em cima.");
        WF.CheckBox rBaixo = d.Caixa("Bottom", atual.ReguaBaixoLigada, "Régua de estacas embaixo.");
        WF.CheckBox tSol = d.Caixa("Solução", atual.TextoSolucao, "Nome da solução na barra.");
        WF.CheckBox tExt = d.Caixa("Extensão", atual.TextoExtensao, "Extensão do trecho na barra.");
        WF.CheckBox tArea = d.Caixa("Área", atual.TextoArea, "Área do trecho na barra.");
        WF.CheckBox tEst = d.Caixa("Nas pontas das barras", atual.EstacasNasBarras, "Estaca onde cada trecho começa e acaba, escrita acima da barra.");
        d.Adicionar(DialogoNativo.Campos(
            (d.Rotulo("Title", "Título em cima do diagrama."), titulo),
            (d.Rotulo("Text height", "Altura do texto."), texto),
            (d.Rotulo("Band height", "Altura geral das bands."), altura),
            (d.Rotulo("Horizontal scale", "Unidades do desenho por metro de via."), escala),
            (d.Rotulo("Major interval", "Estacas entre os números da régua. 0 = automático."), cada),
            (d.Rotulo("Station ruler", "Réguas de estacas."), DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, rCima, rBaixo)),
            (d.Rotulo("Bar label", "O que o texto de cada barra mostra."), DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, tSol, tExt, tArea)),
            (d.Rotulo("Station labels", "Estaca nas pontas de cada barra."), tEst)));
        d.LarguraMinima = 480;

        WF.Button padraoBtn = d.NoRodape(d.Botao("Padrão", "Volta às bands e às medidas padrão."));
        padraoBtn.Click += (_, _) =>
        {
            var p = new PavDiagrama();
            grade.Rows.Clear();
            foreach (LinhaOpcao l in padrao) Linha(l);
            titulo.Text = tituloPadrao; texto.Text = p.Texto.ToString("0.###", Br); altura.Text = p.AlturaLinha.ToString("0.###", Br);
            escala.Text = p.EscalaH.ToString("0.####", Br); cada.Text = "0";
            rCima.Checked = rBaixo.Checked = tSol.Checked = tExt.Checked = tArea.Checked = tEst.Checked = true;
        };

        PavDiagrama? resultado = null;
        d.Validar = () =>
        {
            grade.EndEdit();
            if (!Num(texto.Text, out double h) || h < 0.01 || h > 1000) { d.Aviso("Text height inválido."); texto.Focus(); return false; }
            if (!Num(altura.Text, out double a) || a < 0.05 || a > 10000) { d.Aviso("Band height inválido."); altura.Focus(); return false; }
            if (!Num(escala.Text, out double k) || k < 0.001 || k > 1000) { d.Aviso("Horizontal scale inválido."); escala.Focus(); return false; }
            if (!int.TryParse(cada.Text.Trim(), out int n) || n < 0 || n > 1000) { d.Aviso("Major interval inválido: 0 ou um número inteiro de estacas."); cada.Focus(); return false; }
            var linhas = new List<LinhaOpcao>();
            bool alguma = false;
            foreach (WF.DataGridViewRow r in grade.Rows)
            {
                if (r.Tag is not LinhaOpcao p) continue;
                bool ver = r.Cells[0].Value is true;
                string t = (r.Cells[2].Value as string ?? "").Trim();
                string alt = (r.Cells[3].Value as string ?? "").Trim();
                double av = 0;
                if (alt.Length > 0 && (!Num(alt, out av) || av < 0.05 || av > 10000)) { d.Aviso("Height inválido na band " + NomeDaChave(p) + "."); grade.CurrentCell = r.Cells[3]; return false; }
                alguma |= ver;
                // titulo igual ao padrao fica em branco: assim acompanha o prefixo e a renumeracao das faixas
                linhas.Add(new LinhaOpcao(p.Chave, ver, t == p.Titulo ? "" : t, av));
            }
            if (!alguma) { d.Aviso("Deixe pelo menos uma band de faixa ou de áreas visível."); return false; }
            bool padraoLinhas = linhas.Count == padrao.Count && linhas.Zip(padrao).All(x => x.First.Chave == x.Second.Chave
                && x.First.Visivel == x.Second.Visivel && x.First.Titulo.Length == 0 && x.First.Altura <= 0);
            string tit = titulo.Text.Trim();
            resultado = new PavDiagrama
            {
                Texto = h, AlturaLinha = a, EscalaH = k, Tracking = atual.Tracking, CadaEstaca = n,
                Titulo = tit == tituloPadrao ? null : tit,
                ReguaCimaLigada = rCima.Checked, ReguaBaixoLigada = rBaixo.Checked,
                TextoSolucao = tSol.Checked, TextoExtensao = tExt.Checked, TextoArea = tArea.Checked, EstacasNasBarras = tEst.Checked,
                Linhas = padraoLinhas ? null : linhas,
            };
            return true;
        };
        return (d.Form, () => resultado);
    }
}
