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
    internal sealed record TrechoEditado(string Solucao, string Modo, double Inicio, double Fim, bool LarguraCheia = false);

    internal static readonly string[] Padroes = { "SOLID", "ANSI31", "ANSI32", "ANSI37", "AR-CONC", "AR-SAND", "DOTS", "HEX", "NET", "CROSS" };

    private static bool Num(string t, out double v)
        => double.TryParse(t.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

    /// <summary>
    /// Solucao: nome, descricao, cor e Hatch pattern. <paramref name="escolherCor"/> abre a janela de cor do AutoCAD
    /// (Index Color / True Color) e devolve a cor escolhida; <paramref name="corDe"/> da a cor para pintar o quadro.
    /// </summary>
    internal static (WF.Form Janela, Func<SolucaoEditada?> Resultado) CriarSolucao(PavSolucao atual, bool nova, IEnumerable<string> outrosNomes,
        Func<PavSolucao, bool>? escolherCor, Func<PavSolucao, SD.Color> corDe, Func<(List<ItemPadrao> Itens, string? Falha)>? patterns = null)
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
        var padraoBtn = d.Botao("...", "Escolher o Hatch pattern pela amostra, como na Hatch Pattern Palette.");
        padraoBtn.AutoSize = false; padraoBtn.Width = 30; padraoBtn.Height = 22;
        padraoBtn.Enabled = patterns != null;
        padraoBtn.Click += (_, _) =>
        {
            try
            {
                var (itens, falha) = patterns!();
                var (j, r) = PavimentoPadraoJanela.Criar(itens, padrao.Text.Trim(), falha);
                using (j)
                    if (j.ShowDialog(d.Form) == WF.DialogResult.OK && r() is string nomeP)
                    {
                        if (!padrao.Items.Contains(nomeP)) padrao.Items.Add(nomeP);
                        padrao.Text = nomeP;
                    }
            }
            catch (System.Exception ex)
            {
                DialogoNativo.Registrar("PAVIMENTO", "Janela da solução: escolha do Hatch pattern", ex);
                d.Aviso("Não deu para abrir a lista de patterns. Log: Ctrl+Shift+L.");
            }
        };
        WF.FlowLayoutPanel linhaPadrao = DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, padrao, padraoBtn);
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
            (d.Rotulo("Hatch pattern", "Hatch pattern da solução em planta."), linhaPadrao),
            (d.Rotulo("Scale", "Pattern scale. Não vale para SOLID."), escala),
            (d.Rotulo("Angle", "Pattern angle, em graus. Não vale para SOLID."), angulo),
            (d.Rotulo("Placa (m)", dicaPlaca), placa));
        d.Dica(corTxt, "Color do layer: número do Index Color ou R,G,B do True Color.");
        // so a descricao estica com a janela
        foreach (WF.Control c in new WF.Control[] { nome, linhaCor, peso, linhaPadrao, escala, angulo, placa }) c.Anchor = WF.AnchorStyles.Left;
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
        var cheia = d.Adicionar(d.Caixa("Largura cheia", t.LarguraCheia,
            "O trecho fica com a largura inteira e interrompe os outros trechos no mesmo lugar (ex.: PED por cima da Implantação). Desligar devolve a área a eles."));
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
            resultado = new TrechoEditado(nome, limite.SelectedIndex == 1 ? PavTrecho.Fatia : PavTrecho.Inteira, s1, s2, cheia.Checked);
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

    /// <summary>Configuracao confirmada. <see cref="Alvo"/> = lista de layers a preencher clicando no desenho (nulo = so aplicar).</summary>
    internal sealed record ConfigEditada(PavConfig Config, string? Alvo);

    private static string Juntar(IEnumerable<string> l) => string.Join("; ", l);
    private static List<string> Separar(string t)
        => t.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    /// <summary>
    /// Configuracao do modulo. <paramref name="layers"/> sao os layers dos XREFs, sem o prefixo do XREF. A configuracao recebida
    /// nao e alterada: o resultado traz outra.
    /// </summary>
    internal static (WF.Form Janela, Func<ConfigEditada?> Resultado) CriarConfig(PavConfig atual, IReadOnlyList<string> corridors, IReadOnlyList<string> alignments,
        IReadOnlyList<string> layers, string leitura)
    {
        var d = new DialogoNativo("Configuração - Pavimentação por faixas",
            "Corridors: os do viário, um ou vários (por data shortcut também; são só lidos). Marcados = lidos juntos, como uma via só.\n" +
            "Alignment: o do centro da via, referência das estacas de todos os Corridors marcados.\n" +
            "Link code: topo do pavimento. Feature line code: bordo do pavimento. Os nomes mudam entre o Civil 3D Metric e o Brasil " +
            "(Pave1 = PAVIMENTO1, Flange = GUIA): os dois, separados por ponto e vírgula.\n\n" +
            "Layers: nomes dentro dos XREFs, sem o prefixo do XREF; aceitam * e ?, separados por ponto e vírgula. " +
            "Lista: marca os layers numa lista. Selecionar: clique na linha no desenho; a janela volta ao terminar.\n\n" +
            "Números: ponto ou vírgula nas casas decimais.\n\n" +
            "Aplicar grava tudo no próprio DWG e lê o Corridor e os XREFs." + leitura,
            "Aplicar", "Grava a configuração no DWG e lê o Corridor e os XREFs. O Corridor não é alterado.");

        WF.ComboBox Combo(IReadOnlyList<string> nomes, string valor, string dica)
        {
            var c = d.Dica(new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 260, FlatStyle = WF.FlatStyle.System }, dica);
            c.Items.AddRange(nomes.Cast<object>().ToArray());
            // nome gravado que nao esta no desenho agora (data shortcut quebrado, por exemplo) nao se perde
            if (valor.Length > 0 && !c.Items.Contains(valor)) c.Items.Add(valor);
            c.SelectedItem = valor.Length > 0 ? valor : null;
            return c;
        }
        WF.TextBox Caixa(string valor, string dica, int largura) => d.Dica(new WF.TextBox { Text = valor, Width = largura }, dica);
        WF.GroupBox Grupo(string titulo, params (string Rotulo, WF.Control Campo, string Dica)[] campos)
        {
            WF.TableLayoutPanel t = DialogoNativo.Campos(campos.Select(x => ((WF.Control)d.Rotulo(x.Rotulo, x.Dica), x.Campo)).ToArray());
            t.Dock = WF.DockStyle.Top;
            var g = new WF.GroupBox { Text = titulo, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Padding = new WF.Padding(6, 4, 6, 4), Margin = new WF.Padding(0, 0, 0, 8) };
            g.Controls.Add(t);
            return g;
        }

        const string dCorridor = "Corridors do viário, lidos juntos no mesmo Alignment. Marcado = lido. Podem ser por data shortcut; são só lidos.\nSem nenhum marcado, o pavimento é a área entre as polylines de Bordo do pavimento.";
        const string dAlignment = "Alignment de referência das estacas: o do centro da via.";
        const string dLink = "Link code do topo do pavimento. Equivalentes separados por ponto e vírgula (Pave1; PAVIMENTO1).";
        const string dGuia = "Point code da feature line do bordo do pavimento (Flange; GUIA).";
        const string dDivisa = "Layers das linhas de divisão de fluxo nos XREFs. Aceita * e ?; separados por ponto e vírgula.";
        const string dIgnorar = "Layers que casam com os de divisa mas não dividem faixa (bordo, retenção, canalização).";
        const string dBordo = "Layers das polylines que limitam o pavimento, no desenho ou nos XREFs.\nValem como as Feature lines de bordo do Corridor e completam onde elas faltam.";
        const string dExistente = "Layer do bordo existente no XREF do cadastro (TOP_SARJETA).";
        const string dSarjeta = "Layer do contorno do meio-fio e sarjeta existentes no cadastro (TOP_BORDO).\nNo limite Alargamento a área começa na linha desse contorno voltada para a pista.";
        const string dLargSarjeta = "Largura da sarjeta existente onde o cadastro não tem o contorno dela.\n0 = o alargamento começa no bordo existente.";
        const string dVao = "As linhas de divisa e de bordo são emendadas nos vãos (até 150 m).\nVão até este valor: emendado sem aviso. Maior: emendado e listado em Pendências.";
        const string dLargura = "Abaixo desta largura não é faixa; linha pintada mais perto do bordo que isto não divide faixa.";
        const string dDivisaMin = "Divisa, já emendada, mais curta que isto é ignorada: as faixas dos dois lados viram uma.\nVale para o desenho todo; para juntar faixas num lugar só, use Juntar faixas.";
        const string dLayer = "Prefixo do layer das hachuras; cada solução tem o seu (PAV-SOL-A...).";
        const string dTransp = "Transparency das hachuras, de 0 a 90.";
        const string dTexto = "Altura do texto das cotas e das etiquetas de junta das placas, em metros do desenho (0,30 = 2 mm em 1:150).\nVale a partir do próximo Redesenhar hachuras.";

        WF.ComboBox alignment = Combo(alignments, atual.Alignment, dAlignment);
        // varios Corridors do mesmo viario: lista com caixa de marcar (os marcados primeiro)
        List<string> usados = atual.ListaCorridors();
        var corridor = d.Dica(new WF.CheckedListBox { CheckOnClick = true, IntegralHeight = true, Width = 260, BorderStyle = WF.BorderStyle.Fixed3D }, dCorridor);
        foreach (string c in corridors.OrderBy(c => usados.Contains(c, StringComparer.CurrentCultureIgnoreCase) ? 0 : 1))
            corridor.Items.Add(c, usados.Contains(c, StringComparer.CurrentCultureIgnoreCase));
        corridor.Height = corridor.ItemHeight * Math.Clamp(corridor.Items.Count, 2, 6) + 6;
        WF.TextBox link = Caixa(Juntar(atual.CodesPavimento), dLink, 260), guia = Caixa(Juntar(atual.CodesGuia), dGuia, 260);
        WF.TextBox divisa = Caixa(Juntar(atual.LayersDivisa), dDivisa, 260), ignorar = Caixa(Juntar(atual.LayersIgnorar), dIgnorar, 260),
            bordo = Caixa(Juntar(atual.LayersBordo), dBordo, 260), existente = Caixa(Juntar(atual.LayersExistente), dExistente, 260), sarjeta = Caixa(Juntar(atual.LayersSarjeta), dSarjeta, 260);
        WF.TextBox vao = Caixa(atual.ToleranciaVao.ToString("0.##", Br), dVao, 60), largura = Caixa(atual.LarguraMinFaixa.ToString("0.##", Br), dLargura, 60),
            divisaMin = Caixa(atual.DivisaMin.ToString("0.##", Br), dDivisaMin, 60), largSarjeta = Caixa(atual.LarguraSarjeta.ToString("0.##", Br), dLargSarjeta, 60);
        WF.TextBox layer = Caixa(atual.LayerHachura, dLayer, 110), transp = Caixa(atual.Transparencia.ToString(Br), dTransp, 60),
            texto = Caixa(atual.TextoPlacas.ToString("0.###", Br), dTexto, 60);

        string? alvo = null;
        WF.TableLayoutPanel Layers(WF.TextBox caixa, string nomeAlvo, string titulo)
        {
            var t = new WF.TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
            t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 100f));
            t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
            t.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.AutoSize));
            caixa.Anchor = WF.AnchorStyles.Left | WF.AnchorStyles.Right;
            WF.Button lista = d.Botao("Lista...", "Marca os layers numa lista com os layers dos XREFs.");
            WF.Button pick = d.Botao("Selecionar", "Clique numa linha do desenho ou do XREF para usar o layer dela. Grava o que está na janela; ela volta ao terminar.");
            lista.Enabled = layers.Count > 0;
            lista.Click += (_, _) =>
            {
                try
                {
                    var (janela, escolha) = CriarLayers(titulo, Separar(caixa.Text), layers);
                    using (janela)
                        if (janela.ShowDialog(d.Form) == WF.DialogResult.OK && escolha() is { } nova) caixa.Text = Juntar(nova);
                }
                catch (System.Exception ex)
                {
                    DialogoNativo.Registrar("PAVIMENTO", "Janela de configuração: lista de layers", ex);
                    d.Aviso("A lista não foi aplicada. Log: Ctrl+Shift+L.");
                }
            };
            pick.Click += (_, _) => { alvo = nomeAlvo; d.Acao.PerformClick(); alvo = null; };
            t.Controls.Add(caixa, 0, 0); t.Controls.Add(lista, 1, 0); t.Controls.Add(pick, 2, 0);
            return t;
        }

        d.Adicionar(Grupo("Corridor", ("Corridors", corridor, dCorridor), ("Alignment", alignment, dAlignment), ("Link code", link, dLink), ("Feature line code", guia, dGuia)));
        d.Adicionar(Grupo("Layers dos XREFs", ("Divisa de faixa", Layers(divisa, "Divisa", "Divisa de faixa"), dDivisa), ("Ignorados", Layers(ignorar, "Ignorar", "Ignorados"), dIgnorar),
            ("Bordo do pavimento", Layers(bordo, "Bordo", "Bordo do pavimento"), dBordo),
            ("Bordo existente", Layers(existente, "Existente", "Bordo existente"), dExistente), ("Sarjeta existente", Layers(sarjeta, "Sarjeta", "Sarjeta existente"), dSarjeta)));
        WF.GroupBox faixas = Grupo("Faixas", ("Gap tolerance (m)", vao, dVao), ("Largura mínima (m)", largura, dLargura), ("Divisa mínima (m)", divisaMin, dDivisaMin),
            ("Sarjeta existente (m)", largSarjeta, dLargSarjeta));
        WF.GroupBox hatch = Grupo("Hachuras", ("Layer", layer, dLayer), ("Transparency (%)", transp, dTransp), ("Text height (m)", texto, dTexto));
        foreach (WF.TextBox c in new[] { vao, largura, divisaMin, largSarjeta, transp, texto }) c.Anchor = WF.AnchorStyles.Left;
        var par = new WF.TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Margin = new WF.Padding(0) };
        par.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        par.ColumnStyles.Add(new WF.ColumnStyle(WF.SizeType.Percent, 50f));
        faixas.Dock = hatch.Dock = WF.DockStyle.Fill;
        faixas.Margin = new WF.Padding(0, 0, 4, 0); hatch.Margin = new WF.Padding(4, 0, 0, 0);
        par.Controls.Add(faixas, 0, 0); par.Controls.Add(hatch, 1, 0);
        d.Adicionar(par);
        d.LarguraMinima = 520;

        ConfigEditada? resultado = null;
        d.Validar = () =>
        {
            bool Entre(WF.TextBox c, string nome, double min, double max, out double v)
            {
                if (Num(c.Text, out v) && v >= min && v <= max) return true;
                d.Aviso($"{nome}: de {min.ToString("0.##", Br)} a {max.ToString("0.##", Br)}.");
                c.Focus(); c.SelectAll();
                return false;
            }
            if (Separar(link.Text).Count == 0) { d.Aviso("Informe o Link code."); link.Focus(); return false; }
            if (Separar(guia.Text).Count == 0) { d.Aviso("Informe o Feature line code."); guia.Focus(); return false; }
            if (!Entre(vao, "Gap tolerance (m)", 0, 50, out double v1)) return false;
            if (!Entre(largura, "Largura mínima (m)", 0.5, 6, out double v2)) return false;
            if (!Entre(divisaMin, "Divisa mínima (m)", 0, 500, out double v3)) return false;
            if (!Entre(largSarjeta, "Sarjeta existente (m)", 0, 1.5, out double v4)) return false;
            if (!Entre(transp, "Transparency (%)", 0, 90, out double v5)) return false;
            if (!Entre(texto, "Text height (m)", 0.05, 5, out double v6)) return false;
            resultado = new ConfigEditada(new PavConfig
            {
                Corridor = corridor.CheckedItems.Cast<string>().FirstOrDefault() ?? "", Corridors = corridor.CheckedItems.Cast<string>().ToList(),
                CorridorDispensado = corridor.CheckedItems.Count == 0,
                Alignment = alignment.SelectedItem as string ?? "",
                CodesPavimento = Separar(link.Text), CodesGuia = Separar(guia.Text),
                LayersDivisa = Separar(divisa.Text), LayersIgnorar = Separar(ignorar.Text), LayersBordo = Separar(bordo.Text), LayersExistente = Separar(existente.Text), LayersSarjeta = Separar(sarjeta.Text),
                ToleranciaVao = v1, LarguraMinFaixa = v2, DivisaMin = v3, LarguraSarjeta = v4, Transparencia = (int)Math.Round(v5), TextoPlacas = v6,
                LayerHachura = layer.Text.Trim().Length == 0 ? "PAV-SOL" : layer.Text.Trim(),
            }, alvo);
            return true;
        };
        return (d.Form, () => resultado);
    }

    /// <summary>
    /// Nomes depois de marcar e desmarcar layers: um curinga continua valendo enquanto todos os layers que ele pega estao
    /// marcados (ou quando nao pega nenhum neste desenho); se um deles foi desmarcado, o curinga vira os nomes que ficaram.
    /// </summary>
    internal static List<string> MarcarLayers(IReadOnlyList<string> padroes, IReadOnlyList<string> layers, ISet<string> marcados)
    {
        var r = new List<string>();
        foreach (string p in padroes)
        {
            var pega = layers.Where(l => PavConfig.Casa(l, new[] { p })).ToList();
            if (pega.All(marcados.Contains)) r.Add(p);
            else r.AddRange(pega.Where(l => marcados.Contains(l) && !PavConfig.Casa(l, r)));
        }
        foreach (string l in layers) if (marcados.Contains(l) && !PavConfig.Casa(l, r)) r.Add(l);
        return r;
    }

    /// <summary>Layers dos XREFs com caixa de marcar: marcado = usado.</summary>
    internal static (WF.Form Janela, Func<List<string>?> Resultado) CriarLayers(string titulo, IReadOnlyList<string> padroes, IReadOnlyList<string> layers)
    {
        var d = new DialogoNativo("Layers - " + titulo,
            "Layers dos XREFs do desenho, sem o prefixo do XREF. Marcado = usado.\n\n" +
            "Os nomes com * continuam valendo. Ao desmarcar um layer pego por um nome com *, esse nome é trocado pelos layers que ficaram marcados.\n" +
            "Espaço marca ou desmarca as linhas selecionadas.",
            "Aplicar", "Usa os layers marcados.");
        var marcados = new HashSet<string>(layers.Where(l => PavConfig.Casa(l, padroes)), StringComparer.OrdinalIgnoreCase);
        // os marcados primeiro
        var ordem = layers.OrderBy(l => marcados.Contains(l) ? 0 : 1).ThenBy(l => l, StringComparer.CurrentCultureIgnoreCase).ToList();
        const string dBusca = "Mostra só os layers com este texto no nome.";
        var busca = d.Dica(new WF.TextBox { Width = 220 }, dBusca);
        d.Adicionar(DialogoNativo.Campos((d.Rotulo("Localizar", dBusca), busca)));
        WF.ListView lista = d.ListaMarcar("Layer");
        bool enchendo = true;
        void Encher()
        {
            enchendo = true;
            lista.BeginUpdate();
            lista.Items.Clear();
            string t = busca.Text.Trim();
            foreach (string l in ordem)
                if (t.Length == 0 || l.Contains(t, StringComparison.CurrentCultureIgnoreCase))
                    lista.Items.Add(new WF.ListViewItem(l) { Tag = l, Checked = marcados.Contains(l) });
            lista.EndUpdate();
            enchendo = false;
        }
        Encher();
        DialogoNativo.AjustarLista(lista, 16, 8);
        enchendo = true; // ate o Shown o Windows dispara ItemChecked com a lista incompleta
        lista.ItemChecked += (_, e) =>
        {
            if (enchendo || e.Item?.Tag is not string l) return;
            if (e.Item.Checked) marcados.Add(l); else marcados.Remove(l);
        };
        busca.TextChanged += (_, _) => Encher();
        d.Dica(lista, "Marcado = usado.");
        d.Esticar(lista);
        d.LarguraMinima = 320;
        d.Form.Shown += (_, _) => { enchendo = false; busca.Focus(); };
        List<string>? resultado = null;
        d.Validar = () => { resultado = MarcarLayers(padroes, layers, marcados); return true; };
        return (d.Form, () => resultado);
    }

    /// <summary>
    /// Importar nota de servico: as linhas da planilha com caixa de marcar (marcada = vira trecho) e a situacao de cada
    /// uma. Linha que nao pode entrar (fora da via, faixa que nao existe, em cima de trecho ja lancado, nao entendida)
    /// fica cinza, sem marcar. Devolve as linhas marcadas.
    /// </summary>
    internal static (WF.Form Janela, Func<List<ItemImport>?> Resultado) CriarImportacao(string arquivo, IReadOnlyList<ItemImport> itens,
        IReadOnlyList<(int Linha, string Motivo)> recusadas, IReadOnlyCollection<string> solucoesNovas)
        => CriarImportacao(itens, recusadas, solucoesNovas, null, arquivo);

    /// <summary>Surfaces do topo do pavimento usadas nos solidos das camadas (lista de marcar).</summary>
    internal static (WF.Form Janela, Func<List<string>?> Resultado) CriarSurfaces(IReadOnlyList<string> nomes, IReadOnlyCollection<string> marcadas)
    {
        var d = new DialogoNativo("Surface do topo do pavimento",
            "TIN Surface do topo do pavimento: os sólidos das camadas ficam abaixo dela. Pode ser por data shortcut; é só lida.\n" +
            "Com um Corridor por trecho da via, marque a surface de cada um.",
            "OK", "Usa as surfaces marcadas nos sólidos das camadas. Fica gravado no DWG.");
        WF.ListView lista = d.ListaMarcar("Surface");
        foreach (string n in nomes)
            lista.Items.Add(new WF.ListViewItem(n) { Checked = marcadas.Contains(n, StringComparer.CurrentCultureIgnoreCase) });
        DialogoNativo.AjustarLista(lista, 12, 3);
        d.Dica(lista, "Marcada = usada como topo do pavimento.");
        d.Esticar(lista);
        d.LarguraMinima = 320;
        List<string>? resultado = null;
        d.Validar = () =>
        {
            var r = new List<string>();
            foreach (WF.ListViewItem li in lista.Items) if (li.Checked) r.Add(li.Text);
            if (r.Count == 0) { d.Aviso("Marque ao menos uma surface."); return false; }
            resultado = r;
            return true;
        };
        return (d.Form, () => resultado);
    }

    /// <summary>Janela de conferencia da Implantacao na via toda: a mesma lista de marcar, com os intervalos de pavimento novo.</summary>
    internal static (WF.Form Janela, Func<List<ItemImport>?> Resultado) CriarImplantacao(IReadOnlyList<ItemImport> itens, IReadOnlyCollection<string> solucoesNovas)
        => CriarImportacao(itens, Array.Empty<(int, string)>(), solucoesNovas, ("Implantação na via toda",
            "Onde há pavimento novo (fora do bordo existente), faixa por faixa e nas áreas fora das faixas. " +
            "Marcada = vira trecho de Alargamento com a solução mostrada.\n\n" +
            "Onde já existe trecho de Alargamento na faixa, nada é proposto. Intervalo com menos de 3 m² vem desmarcado.\n" +
            "O Alargamento prevalece sobre o trecho de faixa inteira no mesmo lugar: a hachura dele é descontada.\n\n" +
            "Espaço marca ou desmarca as linhas selecionadas. U desfaz tudo.",
            "Lançar", "Cria os trechos de Alargamento marcados e as hachuras deles. U desfaz.", "Nº", "Área (m²)"));

    private static (WF.Form Janela, Func<List<ItemImport>?> Resultado) CriarImportacao(IReadOnlyList<ItemImport> itens,
        IReadOnlyList<(int Linha, string Motivo)> recusadas, IReadOnlyCollection<string> solucoesNovas,
        (string Titulo, string Ajuda, string Acao, string Dica, string Coluna, string Situacao)? textos, string arquivo = "")
    {
        if (textos is { } tx)
            return MontarImportacao(new DialogoNativo(tx.Titulo, tx.Ajuda, tx.Acao, tx.Dica), tx.Coluna, itens, recusadas, solucoesNovas, tx.Situacao);
        return MontarImportacao(NotaDialogo(arquivo), "Linha", itens, recusadas, solucoesNovas);
    }

    private static DialogoNativo NotaDialogo(string arquivo)
        => new DialogoNativo("Importar nota de serviço - " + System.IO.Path.GetFileName(arquivo),
            "Linhas da planilha: Faixa, Estaca inicial, Estaca final e Solução. Marcada = vira trecho, com a hachura da solução.\n\n" +
            "As linhas que entram vêm primeiro. Linha cinza não entra. Situação diz o motivo: fora da via deste desenho, faixa que " +
            "não existe aqui, toda coberta por trecho do mesmo limite já lançado, ou linha não entendida.\n" +
            "Cortada: a linha passa do começo ou do fim da faixa neste desenho e entra só até lá.\n" +
            "Sobre o trecho N: parte da linha já está lançada com o mesmo limite; entra o que sobra. Pedaço pequeno vem desmarcado.\n" +
            "Solução nova: ainda não existe no desenho e é criada com a descrição da planilha.\n" +
            "Limite: Faixa inteira, ou Alargamento quando a planilha tem a coluna Limite.\n\n" +
            "Espaço marca ou desmarca as linhas selecionadas. U desfaz a importação inteira.",
            "Importar", "Cria os trechos marcados e as hachuras deles. U desfaz.");

    private static (WF.Form Janela, Func<List<ItemImport>?> Resultado) MontarImportacao(DialogoNativo d, string coluna, IReadOnlyList<ItemImport> itens,
        IReadOnlyList<(int Linha, string Motivo)> recusadas, IReadOnlyCollection<string> solucoesNovas, string colunaSituacao = "Situação")
    {
        bool soArea = colunaSituacao != "Situação";
        WF.ListView lista = d.ListaMarcar(coluna, "Faixa", "Início", "Fim", "Solução", "Limite", colunaSituacao);
        if (soArea) lista.Columns[lista.Columns.Count - 1].TextAlign = WF.HorizontalAlignment.Right;
        var novas = new HashSet<string>(solucoesNovas, StringComparer.CurrentCultureIgnoreCase);
        // as que entram primeiro; depois as cinzas
        var linhas = new List<(int Ordem, int Linha, WF.ListViewItem Item)>();
        foreach (ItemImport it in itens)
        {
            NotaLinhaLida o = it.Origem;
            string situacao = it.Situacao;
            if (!soArea && it.Pode && novas.Contains(o.Solucao)) situacao = situacao.Length == 0 ? "Solução nova" : situacao + "; solução nova";
            var li = new WF.ListViewItem(o.Linha.ToString(Br)) { Checked = it.Marcar, Tag = it };
            li.SubItems.Add(it.Area != null ? it.Area.Codigo : o.Alvo);
            li.SubItems.Add(Estaca.Texto(it.Pode ? it.Inicio : o.Inicio));
            li.SubItems.Add(Estaca.Texto(it.Pode ? it.Fim : o.Fim));
            li.SubItems.Add(o.Solucao);
            li.SubItems.Add(o.Modo == NotaImport.Fatia ? "Alargamento" : "Faixa inteira");
            li.SubItems.Add(situacao);
            if (!it.Pode) DialogoNativo.Bloquear(li);
            linhas.Add((it.Pode ? 0 : 1, o.Linha, li));
        }
        foreach ((int linha, string motivo) in recusadas)
        {
            var li = new WF.ListViewItem(linha.ToString(Br));
            for (int k = 0; k < 5; k++) li.SubItems.Add("");
            li.SubItems.Add(motivo);
            DialogoNativo.Bloquear(li);
            linhas.Add((1, linha, li));
        }
        lista.Items.AddRange(linhas.OrderBy(x => x.Ordem).ThenBy(x => x.Linha).Select(x => x.Item).ToArray());
        DialogoNativo.AjustarLista(lista, 22, 6);
        d.Dica(lista, "Marcada = vira trecho.");
        d.Esticar(lista);
        d.LarguraMinima = 420;
        d.Acao.Enabled = itens.Any(x => x.Pode);
        List<ItemImport>? resultado = null;
        d.Validar = () =>
        {
            var marcadas = new List<ItemImport>();
            foreach (WF.ListViewItem li in lista.Items)
                if (li.Checked && li.Tag is ItemImport it && it.Pode) marcadas.Add(it);
            if (marcadas.Count == 0) { d.Aviso("Marque ao menos uma linha."); return false; }
            resultado = marcadas;
            return true;
        };
        return (d.Form, () => resultado);
    }
}
