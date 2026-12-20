using System.Text.Json;
using Civil3D2026Plugin.Modules.Pavimento.Calc;
using Xunit;
using Xunit.Abstractions;

namespace Civil3D2026Plugin.Modules.Pavimento.Tests;

/// <summary>Confere a logica com a geometria real do KM 01 da Av. Waldyr Soeiro (dados/waldyr-km01-pavimento.json).</summary>
public class WaldyrTests
{
    private readonly ITestOutputHelper _out;
    public WaldyrTests(ITestOutputHelper o) => _out = o;

    private static string? Arquivo()
    {
        string? env = Environment.GetEnvironmentVariable("PAVIMENTO_DUMP");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string p = Path.Combine(dir.FullName, "dados", "waldyr-km01-pavimento.json");
            if (File.Exists(p)) return p;
            dir = dir.Parent;
        }
        return null;
    }

    private static List<IReadOnlyList<Pt>> Linhas(JsonElement lista, Func<JsonElement, bool>? filtro = null)
    {
        var r = new List<IReadOnlyList<Pt>>();
        foreach (var it in lista.EnumerateArray())
        {
            if (filtro != null && !filtro(it)) continue;
            var l = new List<Pt>();
            foreach (var p in it.GetProperty("p").EnumerateArray()) l.Add(new Pt(p[0].GetDouble(), p[1].GetDouble()));
            r.Add(l);
        }
        return r;
    }

    internal static EntradaPavimento? Carregar() => Carregar(Arquivo());

    internal static EntradaPavimento? Carregar(string? arq)
    {
        if (arq == null) return null;
        using var doc = JsonDocument.Parse(File.ReadAllText(arq));
        var raiz = doc.RootElement;
        var e = new EntradaPavimento();
        foreach (var p in raiz.GetProperty("eixo").GetProperty("pontos").EnumerateArray())
            e.Eixo.Add((p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble()));
        e.Quads = Linhas(raiz.GetProperty("quads"));
        e.Guias = Linhas(raiz.GetProperty("guia"));
        // LCA (linha de canalizacao) nao divide faixa
        e.Divisas = Linhas(raiz.GetProperty("divisas"), d => !d.GetProperty("layer").GetString()!.Contains("_LCA", StringComparison.OrdinalIgnoreCase));
        e.Existente = Linhas(raiz.GetProperty("existente"));
        return e;
    }

    private static readonly Lazy<ModeloPavimento?> Modelo = new(() =>
    {
        var e = Carregar();
        return e == null ? null : ModeloPavimento.Montar(e);
    });

    [Fact]
    public void Diagnostico()
    {
        var m = Modelo.Value;
        if (m == null) return;
        _out.WriteLine($"Pavimento {m.Pavimento.Area:0} m2, {m.Pavimento.Partes().Count} partes");
        _out.WriteLine($"Cadeias {m.Cadeias.Count}");
        foreach (var c in m.Cadeias)
            _out.WriteLine($"  #{c.Id} {c.Tipo} {c.Inicio:0.0}-{c.Fim:0.0} afast {c.AfastMedio():0.00} ini {c.Pontos[0].Afast:0.00} fim {c.Pontos[^1].Afast:0.00} vaos [{string.Join("; ", c.Vaos.Select(v => $"{v.De:0}-{v.Ate:0}"))}]");
        _out.WriteLine($"Tiras {m.Tiras.Count}, faixas {m.Faixas.Count()}");
        foreach (var t in m.Tiras.Where(t => t.Ate - t.De > 1 && (t.EhFaixa || t.Esq != null && t.Dir != null)).OrderBy(t => t.De))
            _out.WriteLine($"  {(t.EhFaixa ? "F" + t.Numero + "/s" + t.Sequencia : "--")} {t.De:0.0}-{t.Ate:0.0} esq#{t.Esq?.Id} dir#{t.Dir?.Id} larg {t.LarguraMedia:0.00} cob {t.Cobertura:0.00} area {t.Area.Area:0.0}");
        _out.WriteLine($"Areas a parte {m.Areas.Count}");
        foreach (var a in m.Areas)
            _out.WriteLine($"  {a.Codigo} {a.De:0.0}-{a.Ate:0.0} afast {a.AfastMin:0.0}..{a.AfastMax:0.0} area {a.Area.Area:0.0} viz F{a.FaixaVizinha}");
        _out.WriteLine($"Pendencias {m.Pendencias.Count}");
        foreach (var p in m.Pendencias) _out.WriteLine($"  {p.Tipo} {p.De:0.0}-{p.Ate:0.0} af {p.Afast:0.0}: {p.Texto}");
        for (double s = 20; s <= 800; s += 20)
        {
            var fs = m.Faixas.Where(t => t.Cobre(s)).OrderBy(t => t.AfastEsq(s)).ToList();
            _out.WriteLine($"  est {s:0}: " + string.Join(" | ", fs.Select(t => $"F{t.Numero} {t.AfastEsq(s):0.00}..{t.AfastDir(s):0.00}")));
        }
        double soma = m.Faixas.Sum(t => t.Area.Area) + m.Areas.Sum(a => a.Area.Area);
        _out.WriteLine($"Faixas + areas {soma:0.0} x pavimento {m.Pavimento.Area:0.0}");
    }

    [Fact]
    public void QuatroFaixasContinuasNaViaToda()
    {
        var m = Modelo.Value;
        if (m == null) return;
        for (double s = 80; s <= 700; s += 20)
        {
            var fs = m.Faixas.Where(t => t.Cobre(s) && t.Numero <= 4).OrderBy(t => t.AfastEsq(s)).ToList();
            Assert.Equal(new[] { 1, 2, 3, 4 }, fs.Select(t => t.Numero).ToArray());
            foreach (var t in fs) Assert.InRange(t.AfastDir(s) - t.AfastEsq(s), 2.5, 6.5);
        }
        // faixas adicionais (conversao, baia) ficam com numero acima de 4
        Assert.All(m.Faixas.Where(t => t.Numero > 4), t => Assert.True(t.Ate - t.De < 120));
    }

    [Fact]
    public void FaixasMaisAreasFechamOPavimento()
    {
        var m = Modelo.Value;
        if (m == null) return;
        double soma = m.Faixas.Sum(t => t.Area.Area) + m.Areas.Sum(a => a.Area.Area);
        Assert.InRange(soma / m.Pavimento.Area, 0.998, 1.0005);
        Assert.InRange(m.Areas.Count, 5, 10);
    }

    [Fact]
    public void TrechoDaNotaDeServico()
    {
        // nota: implantacao na faixa 4, estaca 27+15,40 a 30+4,00 (boca de rua do lado direito no meio do trecho)
        var m = Modelo.Value;
        if (m == null) return;
        var r = m.RegiaoFaixa(4, 555.4, 604.0);
        Assert.InRange(r.Area, 48.6 * 2.7, 48.6 * 3.4);
        Assert.Single(r.Partes());
    }

    [Fact]
    public void AlargamentoContaASarjetaExistente()
    {
        // faixa 1, estaca 27+15,40 a 29+4,00: 22,8 m2 ate o bordo existente (TOP_SARJETA); com a sarjeta existente
        // (0,35 m: o arquivo de teste nao tem o contorno TOP_BORDO) fica perto dos 33,1 m2 medidos no cadastro
        var e = Carregar();
        if (e == null) return;
        var sem = ModeloPavimento.Montar(e, new OpcoesModelo { LarguraSarjetaExistente = 0 });
        var com = Modelo.Value!;
        double a0 = sem.FatiaNovaFaixa(1, 555.4, 584.0).Area, a1 = com.FatiaNovaFaixa(1, 555.4, 584.0).Area;
        _out.WriteLine($"sem sarjeta {a0:0.00} m2, com sarjeta {a1:0.00} m2, partes {com.FatiaNovaFaixa(1, 555.4, 584.0).Partes().Count}");
        Assert.InRange(a0, 22.0, 23.6);
        Assert.InRange(a1, 30.5, 35.0);
        // a sarjeta nunca passa da faixa inteira
        Assert.True(a1 < com.RegiaoFaixa(1, 555.4, 584.0).Area);
    }
}
