using System.Globalization;

using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Janelas de dialogo do modulo no padrao do docs/DEVELOPMENT.md §8.1 (Windows Forms nativo, compactas, ajuda no "?").
/// Cada Criar... monta a janela sem tocar no AutoCAD (pode ser aberta e fotografada fora do Civil); quem mostra e o painel.
/// </summary>
internal static class PavimentoDialogos
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    internal sealed record SolucaoEditada(string Nome, string Descricao, int Cor, int? Rgb, string Padrao, double Escala, double Angulo, int Espessura, double Placa);
    internal sealed record TrechoEditado(string Solucao, string Modo, double Inicio, double Fim);

    internal static readonly string[] Padroes = { "SOLID", "ANSI31", "ANSI32", "ANSI37", "AR-CONC", "AR-SAND", "DOTS", "HEX", "NET", "CROSS" };

    private static bool Num(string t, out double v)
        => double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    /// <summary>
    /// Solucao: nome, descricao, cor e Hatch pattern. <paramref name="escolherCor"/> abre a janela de cor do AutoCAD
    /// (Index Color / True Color) e devolve a cor escolhida; <paramref name="corDe"/> da a cor para pintar o quadro.
    /// </summary>
    internal static (WF.Form Janela, Func<SolucaoEditada?> Resultado) CriarSolucao(PavSolucao atual, bool nova, IEnumerable<string> outrosNomes,
        Func<PavSolucao, bool>? escolherCor, Func<PavSolucao, SD.Color> corDe)
    {
        var d = new DialogoNativo(nova ? "Nova solução" : "Editar solução - " + atual.Nome,
            "Solução: tipo de tratamento do pavimento aplicado aos trechos.\n\n" +
            "Nome: como aparece na nota de serviço (A, B, Tipo 1, PED...).\n" +
            "Color e Lineweight: os do layer da solução (cor Index Color ou True Color). As hachuras são ByLayer.\n" +
            "Hatch pattern, Scale e Angle: aparência da hachura em planta. Scale e Angle não valem para SOLID.\n" +
            "Placa: pavimento rígido (PED). O trecho é dividido em placas iguais, de comprimento próximo deste, com as juntas, " +
            "as cotas e as etiquetas de junta (II, IV, V) nos layers -JUNTAS e -COTAS da solução. 0 = sem juntas.\n\n" +
            "Mudou a aparência de uma solução em uso: as hachuras dela são redesenhadas.",
            "Gravar", "Grava a solução no desenho.");
        var copia = new PavSolucao { Nome = atual.Nome, Cor = atual.Cor, Rgb = atual.Rgb };

        var nome = d.Dica(new WF.TextBox { Text = atual.Nome, Width = 140 }, "Nome curto, como na nota de serviço.");
        var desc = d.Dica(new WF.TextBox { Text = atual.Descricao, Width = 380, Multiline = true, Height = 36, WordWrap = true }, "Descrição do tratamento.");
        var quadro = d.Dica(new WF.Panel { Width = 34, Height = 18, BorderStyle = WF.BorderStyle.FixedSingle, BackColor = corDe(copia), Cursor = WF.Cursors.Hand, Margin = new WF.Padding(3, 4, 3, 2) },
            "Clique para escolher a cor: Index Color ou True Color.");
        var corTxt = new WF.Label { Text = copia.CorTexto, AutoSize = true, Margin = new WF.Padding(3, 6, 3, 2) };
        var corBtn = d.Botao("...", "Escolher a cor: Index Color ou True Color.");
        corBtn.AutoSize = false; corBtn.Width = 30; corBtn.Height = 22;
        void Cor()
        {
            try
            {
                if (escolherCor == null || !escolherCor(copia)) return;
                quadro.BackColor = corDe(copia);
                corTxt.Text = copia.CorTexto;
            }
            catch (System.Exception ex)
            {
                DialogoNativo.Registrar("PAVIMENTO", "Janela da solução: escolha da cor", ex);
                d.Aviso("A cor não foi trocada. Log: Ctrl+Shift+L.");
            }
        }
        quadro.Click += (_, _) => Cor();
        corBtn.Click += (_, _) => Cor();
        corBtn.Enabled = escolherCor != null;
        var padrao = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDown, Width = 140, FlatStyle = WF.FlatStyle.System }, "Hatch pattern da solução em planta.");
        padrao.Items.AddRange(Padroes.Cast<object>().ToArray());
        padrao.Text = string.IsNullOrWhiteSpace(atual.Padrao) ? "SOLID" : atual.Padrao;
        var escala = d.Dica(new WF.TextBox { Text = atual.Escala.ToString("0.###", Br), Width = 70 }, "Pattern scale.");
        var angulo = d.Dica(new WF.TextBox { Text = atual.Angulo.ToString("0.#", Br), Width = 70 }, "Pattern angle, em graus.");
        var peso = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 140, FlatStyle = WF.FlatStyle.System }, "Lineweight do layer da solução.");
        foreach (int v in PavSolucao.Espessuras) peso.Items.Add(PavSolucao.TextoEspessura(v));
        peso.SelectedIndex = Math.Max(0, Array.IndexOf(PavSolucao.Espessuras, atual.Espessura));
        const string dicaPlaca = "Pavimento rígido: comprimento da placa de concreto. O trecho é dividido em placas iguais, com juntas e cotas. 0 = sem juntas.";
        var placa = d.Dica(new WF.TextBox { Text = atual.PlacaM.ToString("0.##", Br), Width = 70 }, dicaPlaca);
        void Ligar() { bool solido = padrao.Text.Trim().Equals("SOLID", StringComparison.OrdinalIgnoreCase); escala.Enabled = !solido; angulo.Enabled = !solido; }
        padrao.TextChanged += (_, _) => Ligar();
        Ligar();

        WF.FlowLayoutPanel linhaCor = DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, quadro, corTxt, corBtn);
        WF.TableLayoutPanel campos = DialogoNativo.Campos(
            (d.Rotulo("Nome", "Nome curto, como na nota de serviço."), nome),
            (d.Rotulo("Descrição", "Descrição do tratamento."), desc),
            (d.Rotulo("Color", "Color do layer da solução: Index Color ou True Color."), linhaCor),
            (d.Rotulo("Lineweight", "Lineweight do layer da solução."), peso),
            (d.Rotulo("Hatch pattern", "Hatch pattern da solução em planta."), padrao),
            (d.Rotulo("Scale", "Pattern scale. Não vale para SOLID."), escala),
            (d.Rotulo("Angle", "Pattern angle, em graus. Não vale para SOLID."), angulo),
            (d.Rotulo("Placa (m)", dicaPlaca), placa));
        d.Dica(corTxt, "Color do layer: número do Index Color ou R,G,B do True Color.");
        // so a descricao estica com a janela
        foreach (WF.Control c in new WF.Control[] { nome, linhaCor, peso, padrao, escala, angulo, placa }) c.Anchor = WF.AnchorStyles.Left;
        d.Adicionar(campos);

        SolucaoEditada? resultado = null;
        var outros = new HashSet<string>(outrosNomes, StringComparer.CurrentCultureIgnoreCase);
        d.Validar = () =>
        {
            string n = nome.Text.Trim();
            if (n.Length == 0) { d.Aviso("Informe o nome da solução."); nome.Focus(); return false; }
            if (outros.Contains(n)) { d.Aviso("Já existe uma solução com esse nome."); nome.Focus(); return false; }
            string p = padrao.Text.Trim().Length == 0 ? "SOLID" : padrao.Text.Trim().ToUpperInvariant();
            double esc = atual.Escala, ang = atual.Angulo;
            if (p != "SOLID")
            {
                if (!Num(escala.Text, out esc) || esc <= 0) { d.Aviso("Scale inválida."); escala.Focus(); return false; }
                if (!Num(angulo.Text, out ang)) { d.Aviso("Angle inválido."); angulo.Focus(); return false; }
            }
            double pl = 0;
            if (placa.Text.Trim().Length > 0 && (!Num(placa.Text, out pl) || pl < 0 || pl > 50 || (pl > 0 && pl < 0.5)))
            { d.Aviso("Placa: 0 ou de 0,5 a 50 m."); placa.Focus(); return false; }
            resultado = new SolucaoEditada(n, desc.Text.Trim(), copia.Cor, copia.Rgb, p, esc, ang, PavSolucao.Espessuras[Math.Max(0, peso.SelectedIndex)], pl);
            return true;
        };
        d.Form.Shown += (_, _) => { nome.Focus(); nome.SelectAll(); };
        return (d.Form, () => resultado);
    }

    /// <summary>Trecho: solucao, limite e estacas. <paramref name="de"/> e <paramref name="ate"/> sao as pontas do alvo (faixa ou area).</summary>
    internal static (WF.Form Janela, Func<TrechoEditado?> Resultado) CriarTrecho(PavTrecho t, IReadOnlyList<string> solucoes, double de, double ate)
    {
        var d = new DialogoNativo("Editar trecho - " + t.Id.ToString(Br) + ", " + t.AlvoTexto,
            "Trecho: uma solução aplicada a uma faixa (ou área) entre duas estacas.\n\n" +
            "Limite: Faixa inteira vai da divisa ao bordo do pavimento. Alargamento pega só a parte nova, entre o bordo existente " +
            "do cadastro e o bordo do pavimento.\n" +
            "Estacas: 27+15,40 ou em metros com m no fim (555,40m).\n\n" +
            "Ao aplicar, a hachura do trecho é redesenhada. U desfaz.",
            "Aplicar", "Grava o trecho e redesenha a hachura.");
        var sol = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 170, FlatStyle = WF.FlatStyle.System }, "Solução do trecho.");
        sol.Items.AddRange(solucoes.Cast<object>().ToArray());
        sol.SelectedItem = solucoes.FirstOrDefault(x => x.Equals(t.Solucao, StringComparison.CurrentCultureIgnoreCase));
        if (sol.SelectedIndex < 0 && sol.Items.Count > 0) sol.SelectedIndex = 0;
        var limite = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 170, FlatStyle = WF.FlatStyle.System },
            "Faixa inteira, ou só o alargamento além do bordo existente.");
        limite.Items.Add("Faixa inteira"); limite.Items.Add("Alargamento");
        limite.SelectedIndex = t.Modo == PavTrecho.Fatia ? 1 : 0;
        string faixaDe = $"Entre {Estaca.Texto(de)} e {Estaca.Texto(ate)}.";
        var ini = d.Dica(new WF.TextBox { Text = Estaca.Texto(t.Inicio), Width = 110 }, "Estaca inicial. " + faixaDe);
        var fim = d.Dica(new WF.TextBox { Text = Estaca.Texto(t.Fim), Width = 110 }, "Estaca final. " + faixaDe);
        WF.TableLayoutPanel campos = DialogoNativo.Campos(
            (d.Rotulo("Solução", "Solução do trecho."), sol),
            (d.Rotulo("Limite", "Faixa inteira, ou só o alargamento além do bordo existente."), limite),
            (d.Rotulo("Estaca inicial", "Estaca inicial. " + faixaDe), ini),
            (d.Rotulo("Estaca final", "Estaca final. " + faixaDe), fim));
        foreach (WF.Control c in new WF.Control[] { sol, limite, ini, fim }) c.Anchor = WF.AnchorStyles.Left;
        d.Adicionar(campos);
        d.LarguraMinima = 260;

        TrechoEditado? resultado = null;
        d.Validar = () =>
        {
            if (sol.SelectedItem is not string nome) { d.Aviso("Escolha a solução."); return false; }
            if (!Estaca.Ler(ini.Text, out double s1)) { d.Aviso("Estaca inicial inválida."); ini.Focus(); return false; }
            if (!Estaca.Ler(fim.Text, out double s2)) { d.Aviso("Estaca final inválida."); fim.Focus(); return false; }
            if (s2 < s1) (s1, s2) = (s2, s1);
            s1 = Math.Clamp(s1, de, ate); s2 = Math.Clamp(s2, de, ate);
            if (s2 - s1 < 0.01) { d.Aviso("Estaca inicial e final iguais, ou fora de " + Estaca.Texto(de) + " a " + Estaca.Texto(ate) + "."); return false; }
            resultado = new TrechoEditado(nome, limite.SelectedIndex == 1 ? PavTrecho.Fatia : PavTrecho.Inteira, s1, s2);
            return true;
        };
        return (d.Form, () => resultado);
    }

    /// <summary>
    /// Camadas da solucao: material (ou servico) e espessura em cm, na ordem de execucao. Linha sem espessura = servico
    /// medido so por area. <paramref name="padrao"/> sao as camadas da nota de referencia para o nome (vazio = sem botao).
    /// </summary>
    internal static (WF.Form Janela, Func<List<PavCamada>?> Resultado) CriarCamadas(string solucao, IReadOnlyList<PavCamada> atuais, IReadOnlyList<PavCamada> padrao)
    {
        var d = new DialogoNativo("Camadas - " + solucao,
            "Camadas da solução, para o cálculo dos volumes na Planilha.\n\n" +
            "Camada: material ou serviço (Fresagem, CBUQ binder, CBUQ capa...).\n" +
            "Espessura (cm): volume = área dos trechos da solução x espessura. Em branco = serviço medido só por área.\n\n" +
            "Nova linha: digite na última linha. Apagar: selecione a linha pelo cabeçalho à esquerda e tecle Delete.",
            "Gravar", "Grava as camadas da solução no desenho.");
        var grade = new WF.DataGridView
        {
            AllowUserToAddRows = true, AllowUserToDeleteRows = true, AllowUserToResizeRows = false, AllowUserToOrderColumns = false,
            RowHeadersWidth = 26, RowHeadersWidthSizeMode = WF.DataGridViewRowHeadersWidthSizeMode.DisableResizing,
            ColumnHeadersHeightSizeMode = WF.DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            BackgroundColor = SD.SystemColors.Window, BorderStyle = WF.BorderStyle.Fixed3D,
            SelectionMode = WF.DataGridViewSelectionMode.CellSelect, EditMode = WF.DataGridViewEditMode.EditOnKeystrokeOrF2,
            MinimumSize = new SD.Size(360, 170), Margin = new WF.Padding(0),
        };
        grade.Columns.Add(new WF.DataGridViewTextBoxColumn
        {
            Name = "camada", HeaderText = "Camada", AutoSizeMode = WF.DataGridViewAutoSizeColumnMode.Fill, SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Material ou serviço.",
        });
        var colEsp = new WF.DataGridViewTextBoxColumn
        {
            Name = "espessura", HeaderText = "Espessura (cm)", Width = 110, SortMode = WF.DataGridViewColumnSortMode.NotSortable,
            ToolTipText = "Em branco = serviço medido só por área.",
        };
        colEsp.DefaultCellStyle.Alignment = WF.DataGridViewContentAlignment.MiddleRight;
        grade.Columns.Add(colEsp);
        void Preencher(IEnumerable<PavCamada> camadas)
        {
            grade.Rows.Clear();
            foreach (PavCamada c in camadas) grade.Rows.Add(c.Material, c.Espessura > 0 ? c.Espessura.ToString("0.##", Br) : "");
        }
        Preencher(atuais);
        grade.DataError += (_, e) => { e.ThrowException = false; DialogoNativo.Registrar("PAVIMENTO", "Janela de camadas: " + e.Exception?.Message, null); };
        d.Dica(grade, "Camadas na ordem de execução. Nova linha: digite na última. Delete apaga a linha selecionada pelo cabeçalho à esquerda.");
        d.Esticar(grade);
        d.LarguraMinima = 360;
        if (padrao.Count > 0)
        {
            WF.Button b = d.NoRodape(d.Botao("Padrão", "Volta às camadas da nota de serviço de referência: " + PavCamada.Resumo(padrao) + "."));
            b.Click += (_, _) => Preencher(padrao);
        }

        List<PavCamada>? resultado = null;
        d.Validar = () =>
        {
            grade.EndEdit();
            var lista = new List<PavCamada>();
            foreach (WF.DataGridViewRow r in grade.Rows)
            {
                if (r.IsNewRow) continue;
                string material = (r.Cells[0].Value as string ?? "").Trim();
                string esp = (r.Cells[1].Value as string ?? "").Trim();
                if (material.Length == 0 && esp.Length == 0) continue;
                if (material.Length == 0) { d.Aviso("Informe o nome da camada."); grade.CurrentCell = r.Cells[0]; return false; }
                double e = 0;
                if (esp.Length > 0 && (!Num(esp, out e) || e < 0 || e > 300)) { d.Aviso("Espessura inválida: de 0 a 300 cm."); grade.CurrentCell = r.Cells[1]; return false; }
                lista.Add(new PavCamada { Material = material, Espessura = e });
            }
            resultado = lista;
            return true;
        };
        return (d.Form, () => resultado);
    }

    /// <summary>Numero novo de uma faixa.</summary>
    internal static (WF.Form Janela, Func<int?> Resultado) CriarNumero(int atual)
    {
        var d = new DialogoNativo("Numerar - Faixa " + atual.ToString(Br),
            "Troca o número da faixa em toda a extensão dela. Os trechos já lançados na faixa acompanham o número novo. U desfaz.",
            "Aplicar", "Troca o número da faixa.");
        var n = d.Dica(new WF.NumericUpDown { Minimum = 1, Maximum = 99, Value = Math.Clamp(atual, 1, 99), Width = 70 }, "Número novo, de 1 a 99.");
        WF.TableLayoutPanel campos = DialogoNativo.Campos((d.Rotulo("Número", "Número novo, de 1 a 99."), n));
        n.Anchor = WF.AnchorStyles.Left;
        d.Adicionar(campos);
        d.LarguraMinima = 220;
        int? resultado = null;
        d.Validar = () => { resultado = (int)n.Value; return true; };
        d.Form.Shown += (_, _) => { n.Focus(); n.Select(0, n.Text.Length); };
        return (d.Form, () => resultado);
    }
}
