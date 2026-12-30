using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>
/// KM 01 + KM 02 da Av. Waldyr Soeiro lidos juntos. Os dados do KM 02 nao vao para o git:
/// PAVIMENTO_KM02=caminho do waldyr-km01-km02-reduzido.json dotnet test --filter VariosCorridors
/// (sem a variavel, passa sem fazer nada).
/// </summary>
public sealed class VariosCorridorsTests
{
    /// <summary>
    /// O bordo direito que acaba em 271,73 era ligado a um bordo do KM 02 que comeca em 1219,99. A linha desse vao de 948 m
    /// tirava da faixa do canteiro o pedaco de 395 a 401 e alargava a faixa da direita na boca de rua de 1155 a 1204.
    /// </summary>
    [Fact]
    public void BordoQueAcabaNaoELigadoAOutroDistante()
    {
        string? arq = Environment.GetEnvironmentVariable("PAVIMENTO_KM02");
        if (string.IsNullOrWhiteSpace(arq) || !File.Exists(arq)) return;
        ModeloPavimento m = ModeloPavimento.Montar(WaldyrTests.Carregar(arq)!);
        Assert.DoesNotContain(m.Cadeias, c => c.Vaos.Any(v => v.Ate - v.De > 400));
        // vao verdadeiro, sem outro bordo no meio: continua ligado
        Assert.Contains(m.Cadeias, c => c.Tipo == Cadeia.Guia && c.Vaos.Any(v => Math.Abs(v.De - 1443.03) < 0.1 && Math.Abs(v.Ate - 1615.34) < 0.1));
        // faixa adicional da 18+02 a 20+01
        Tira adicional = m.FaixaEm(390, 11)!;
        Assert.Equal(401.13, adicional.Ate, 1); // ponto exato em que a divisa chega perto do bordo (2.236.0; antes 401,00, de metro em metro)
        Assert.Same(adicional, m.FaixaEm(399, 11));
        // faixa da direita na boca da rua: a borda corre no bordo do pavimento
        Tira direita = m.FaixaEm(1180, 5.5)!;
        foreach (double s in new[] { 1150.0, 1160, 1170, 1180, 1190, 1200, 1210 })
        {
            Assert.Same(direita, m.FaixaEm(s, 5.5));
            Assert.InRange(direita.AfastDir(s), 7.0, 7.5);
        }
        Assert.Single(m.RegiaoFaixa(direita.Numero, 1085.8, 1280).Partes());
    }
}
