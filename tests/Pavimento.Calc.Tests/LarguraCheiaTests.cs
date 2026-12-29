using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// Largura cheia (pedido de 29/12/2026): o trecho fica com a faixa inteira e os outros trechos no mesmo lugar perdem so o que
/// ele cobre. A regra fica no PavSessao (RegiaoDoTrecho); aqui, as contas do modelo que ela usa.
/// </summary>
public class LarguraCheiaTests
{
    private static readonly Lazy<ModeloPavimento?> Modelo = new(() =>
    {
        var e = WaldyrTests.Carregar();
        return e == null ? null : ModeloPavimento.Montar(e, new OpcoesModelo());
    });

    [Fact]
    public void FaixaInteiraPorCimaDoAlargamentoSomaIgual()
    {
        var m = Modelo.Value;
        if (m == null) return;
        foreach (int n in m.NumerosDeFaixa)
        {
            var (de, ate) = m.ExtensaoDaFaixa(n)!.Value;
            double s1 = de + 0.3 * (ate - de), s2 = Math.Min(ate, s1 + 60), c1 = s1 + 20, c2 = s1 + 40;
            Regiao alargamento = m.FatiaNovaFaixa(n, s1, s2);
            Regiao cheia = m.RegiaoFaixa(n, c1, c2);
            if (alargamento.Vazia || cheia.Vazia) continue;
            Regiao cortado = m.Menos(alargamento, new List<Regiao> { cheia });
            // o alargamento perde so o pedaco do trecho de largura cheia; fora dele, nada muda
            Assert.True(cortado.Area <= alargamento.Area + 1e-6);
            Assert.False(m.Sobrepoe(cortado, cheia));
            Regiao fora = m.Menos(m.FatiaNovaFaixa(n, s1, c1), new List<Regiao> { cheia });
            Assert.Equal(m.FatiaNovaFaixa(n, s1, c1).Area, fora.Area, 1);
            // somando os dois: o que o alargamento perdeu e o que a largura cheia cobria dele
            Regiao comum = m.FatiaNovaFaixa(n, c1, c2);
            Assert.Equal(alargamento.Area, cortado.Area + comum.Area, 0);
        }
    }

    [Fact]
    public void FaixaInteiraPorCimaDeFaixaInteiraNaoContaDuasVezes()
    {
        var m = Modelo.Value;
        if (m == null) return;
        int n = m.NumerosDeFaixa[0];
        var (de, ate) = m.ExtensaoDaFaixa(n)!.Value;
        double s1 = de + 0.2 * (ate - de);
        Regiao longo = m.RegiaoFaixa(n, s1, s1 + 100), curto = m.RegiaoFaixa(n, s1 + 40, s1 + 60);
        Regiao cortado = m.Menos(longo, new List<Regiao> { curto });
        Assert.Equal(longo.Area, cortado.Area + curto.Area, 1);
    }
}
