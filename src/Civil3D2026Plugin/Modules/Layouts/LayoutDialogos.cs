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
