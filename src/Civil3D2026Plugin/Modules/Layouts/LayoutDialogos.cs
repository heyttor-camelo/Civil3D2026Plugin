using System;
using System.Collections.Generic;
using System.Linq;
using Civil3D2026Plugin.UI.Common;

using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Janelas pequenas do painel C3DLAYOUT no padrao §8.1 (Windows Forms nativa): escolher de uma lista,
/// confirmar uma acao em lote e escolher o ponto de restauracao. Os Criar(...) nao tocam no AutoCAD
/// (podem ser fotografados fora do Civil); quem mostra e o painel, com AcApp.ShowModalDialog.
/// </summary>
internal static class LayoutDialogos
{
    /// <summary>Lista simples: devolve o item escolhido (duplo clique tambem escolhe).</summary>
    internal static (WF.Form Janela, Func<string?> Resultado) CriarLista(string titulo, string rotulo, IReadOnlyList<string> itens, string acao = "Escolher")
    {
        var d = new DialogoNativo(titulo, rotulo, acao, "Usa o item selecionado.");
        d.Adicionar(d.Rotulo(rotulo));
        var lista = d.Dica(new WF.ListBox { IntegralHeight = false, HorizontalScrollbar = true, Margin = new WF.Padding(3, 2, 3, 2) }, rotulo);
        lista.Items.AddRange(itens.Cast<object>().ToArray());
        if (lista.Items.Count > 0)
            lista.SelectedIndex = 0;
        int largura = itens.Count == 0 ? 0 : itens.Max(i => WF.TextRenderer.MeasureText(i, d.Form.Font).Width);
        lista.MinimumSize = new SD.Size(Math.Min(Math.Max(largura + 30, 300), 900), Math.Min(Math.Max(itens.Count, 4), 20) * lista.ItemHeight + 6);
        d.Adicionar(lista);
        lista.DoubleClick += (_, _) => d.Acao.PerformClick();

        string? resultado = null;
        d.Validar = () =>
        {
            resultado = lista.SelectedItem as string;
            return resultado is not null;
        };
        return (d.Form, () => resultado);
    }

    /// <summary>
    /// Confirmacao de acao em lote: o que vai mudar, como voltar (no "?"), "Nao perguntar de novo".
    /// Enter = Cancelar, de proposito (acao em lote so roda com clique em Executar).
    /// </summary>
    internal static (WF.Form Janela, Func<bool> NaoPerguntar) CriarConfirmacao(string acao, string texto)
    {
        var d = new DialogoNativo(acao,
            "Antes de executar, o plugin guarda um ponto de restauracao com a vista de todas as viewports e a ordem e o nome das abas.\n\n" +
            "Para voltar: botao Desfazer (seta para tras) na barra do painel. Ctrl+Z no Civil tambem desfaz, enquanto o desenho estiver aberto.",
            "Executar", "Executa a acao. Desfazer (seta para tras) no painel volta as vistas e as abas.");
        var titulo = d.Rotulo("O que vai acontecer");
        titulo.Font = new SD.Font(d.Form.Font, SD.FontStyle.Bold);
        d.Adicionar(titulo);
        var corpo = new WF.Label { Text = texto, AutoSize = true, MaximumSize = new SD.Size(520, 0), Margin = new WF.Padding(3, 2, 3, 2) };
        d.Adicionar(corpo);
        var naoPerguntar = d.NoRodape(d.Caixa("Nao perguntar de novo", false, $"Ate fechar o Civil, \"{acao}\" roda sem esta confirmacao."));
        d.Form.AcceptButton = d.Cancelar;
        d.Form.Shown += (_, _) => d.Cancelar.Focus();
        return (d.Form, () => naoPerguntar.Checked);
    }

    internal enum AcaoFiltro { Filtrar, Limpar, AZ, ZA }

    /// <summary>Resultado do filtro de coluna: o que fazer e os valores marcados.</summary>
    internal sealed record EscolhaFiltro(AcaoFiltro Acao, HashSet<string> Marcados, int Total);

    /// <summary>
    /// Filtro de coluna da lista do painel (como o autofiltro do Excel): valores com quantidade,
    /// busca, Todos/Nenhum, ordenar A-Z/Z-A e Limpar filtro. <paramref name="atual"/> null = sem filtro.
    /// </summary>
    internal static (WF.Form Janela, Func<EscolhaFiltro?> Resultado) CriarFiltro(string titulo, IReadOnlyList<(string Valor, int N)> valores,
        HashSet<string>? atual, SD.Point? posicao)
    {
        var d = new DialogoNativo("Filtro: " + titulo,
            $"Marque os valores de {titulo} que ficam na lista (como o autofiltro do Excel). A busca so filtra os valores desta janela.\n\n" +
            "A → Z / Z → A ordenam a lista por esta coluna. Limpar filtro mostra todas as linhas de novo.",
            "Filtrar", "Mostra so as linhas com os valores marcados.") { Posicao = posicao, LarguraMinima = 260 };

        AcaoFiltro acao = AcaoFiltro.Filtrar;
        var az = d.Botao("A → Z", $"Ordena a lista por {titulo}, crescente.");
        var za = d.Botao("Z → A", $"Ordena a lista por {titulo}, decrescente.");
        d.Adicionar(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, az, za));
        var busca = d.Adicionar(d.Dica(new WF.TextBox { Margin = new WF.Padding(3, 4, 3, 2) }, "Filtra a lista de valores abaixo."));
        busca.PlaceholderText = "Localizar";

        WF.ListView lista = d.Dica(d.ListaMarcar(titulo, "Qtd"), "Marcado: as linhas com este valor ficam na lista.");
        var itens = new List<WF.ListViewItem>();
        foreach ((string valor, int n) in valores)
        {
            var it = new WF.ListViewItem(valor.Length == 0 ? "(vazio)" : valor) { Checked = atual is null || atual.Contains(valor), Name = valor };
            it.SubItems.Add(n.ToString());
            itens.Add(it);
        }
        lista.Items.AddRange(itens.ToArray());
        DialogoNativo.AjustarLista(lista, 14);
        d.Adicionar(lista);

        var todos = d.Botao("Todos", "Marca todos os valores visiveis.");
        var nenhum = d.Botao("Nenhum", "Desmarca todos os valores visiveis.");
        d.Adicionar(DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, todos, nenhum));
        todos.Click += (_, _) => { foreach (WF.ListViewItem it in lista.Items) it.Checked = true; };
        nenhum.Click += (_, _) => { foreach (WF.ListViewItem it in lista.Items) it.Checked = false; };

        // Busca: esconde da lista os valores que nao batem (a marcacao de cada um e guardada).
        busca.TextChanged += (_, _) =>
        {
            string t = busca.Text.Trim();
            lista.BeginUpdate();
            lista.Items.Clear();
            lista.Items.AddRange(itens.Where(it => t.Length == 0 || it.Text.Contains(t, StringComparison.OrdinalIgnoreCase)).ToArray());
            lista.EndUpdate();
        };

        var limpar = d.NoRodape(d.Botao("Limpar filtro", "Tira o filtro desta coluna (e a ordenacao por ela)."));
        void Fechar(AcaoFiltro a)
        {
            acao = a;
            d.Form.DialogResult = WF.DialogResult.OK;
            d.Form.Close();
        }
        az.Click += (_, _) => Fechar(AcaoFiltro.AZ);
        za.Click += (_, _) => Fechar(AcaoFiltro.ZA);
        limpar.Click += (_, _) => Fechar(AcaoFiltro.Limpar);
        d.Form.Shown += (_, _) => busca.Focus();

        return (d.Form, () => new EscolhaFiltro(acao, itens.Where(i => i.Checked).Select(i => i.Name).ToHashSet(), itens.Count));
    }

    /// <summary>Resultado da escolha do ponto de restauracao.</summary>
    internal sealed record EscolhaPonto(int Indice, bool ExcluirNovos);

    /// <summary>
    /// Pontos de restauracao: lista, resumo do que volta (calculado pelo painel ao selecionar) e,
    /// se houver layouts criados depois, a caixa para exclui-los.
    /// <paramref name="comparar"/> devolve (resumo, texto da caixa de excluir ou null, pode restaurar).
    /// </summary>
    internal static (WF.Form Janela, Func<EscolhaPonto?> Resultado) CriarRestauracao(IReadOnlyList<string> pontos,
        Func<int, (string Resumo, string? ExcluirNovos, bool Pode)> comparar)
    {
        var d = new DialogoNativo("Desfazer: pontos de restauracao",
            "Antes de cada acao do painel que mexe no desenho (e antes da atualizacao automatica das pranchas do eixo) o plugin guarda a vista de " +
            "todas as viewports (centro, escala, giro, posicao e tamanho no papel, travada, ligada) e o nome e a ordem das abas.\n\n" +
            "Restaurar devolve so isso; textos, blocos e layers nao voltam (para eles use Ctrl+Z do Civil enquanto o desenho estiver aberto).\n\n" +
            "Ficam os ultimos 30 pontos de cada arquivo, mesmo depois de fechar o Civil.",
            "Restaurar", "Volta as vistas e as abas para o ponto selecionado.", "Fechar");
        var lista = d.Dica(new WF.ListBox { IntegralHeight = false, Margin = new WF.Padding(3, 2, 3, 2) }, "Pontos guardados, do mais novo ao mais antigo.");
        lista.Items.AddRange(pontos.Cast<object>().ToArray());
        int largura = pontos.Count == 0 ? 0 : pontos.Max(i => WF.TextRenderer.MeasureText(i, d.Form.Font).Width);
        lista.MinimumSize = new SD.Size(Math.Min(Math.Max(largura + 30, 420), 900), Math.Min(Math.Max(pontos.Count, 4), 12) * lista.ItemHeight + 6);
        d.Adicionar(lista);
        var resumo = d.Adicionar(new WF.Label { AutoSize = true, MaximumSize = new SD.Size(600, 0), Margin = new WF.Padding(3, 6, 3, 2) });
        var excluir = d.Adicionar(d.Caixa("", false, "Exclui os layouts que nao existiam naquele momento."));
        excluir.MaximumSize = new SD.Size(600, 0);
        excluir.Visible = false;

        lista.SelectedIndexChanged += (_, _) =>
        {
            if (lista.SelectedIndex < 0)
                return;
            (string r, string? novos, bool pode) = comparar(lista.SelectedIndex);
            resumo.Text = r;
            excluir.Visible = novos is not null;
            excluir.Checked = false;
            excluir.Text = novos ?? "";
            d.Acao.Enabled = pode;
        };
        if (lista.Items.Count > 0)
            lista.SelectedIndex = 0;

        EscolhaPonto? resultado = null;
        d.Validar = () =>
        {
            if (lista.SelectedIndex < 0)
                return false;
            resultado = new EscolhaPonto(lista.SelectedIndex, excluir.Visible && excluir.Checked);
            return true;
        };
        return (d.Form, () => resultado);
    }
}
