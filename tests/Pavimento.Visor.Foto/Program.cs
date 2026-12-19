using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using Civil3D2026Plugin.Modules.Pavimento;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento.Foto;

/// <summary>Grava PNGs do visor do painel de pavimentacao com os dados reais da Waldyr, sem abrir o Civil.</summary>
internal static class Program
{
    private static string? Procurar()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            foreach (string rel in new[] { Path.Combine("dados", "waldyr-km01-pavimento.json"), Path.Combine("tests", "Pavimento.Calc.Tests", "dados", "waldyr-km01-pavimento.json") })
            {
                string p = Path.Combine(dir.FullName, rel);
                if (File.Exists(p)) return p;
            }
            dir = dir.Parent;
        }
        return null;
    }

    private static List<IReadOnlyList<Pt>> Linhas(JsonElement lista, Func<JsonElement, bool>? filtro = null)
    {
        var r = new List<IReadOnlyList<Pt>>();
        foreach (JsonElement it in lista.EnumerateArray())
        {
            if (filtro != null && !filtro(it)) continue;
            var l = new List<Pt>();
            foreach (JsonElement p in it.GetProperty("p").EnumerateArray()) l.Add(new Pt(p[0].GetDouble(), p[1].GetDouble()));
            r.Add(l);
        }
        return r;
    }

    private static EntradaPavimento Carregar(string arquivo)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(arquivo));
        JsonElement raiz = doc.RootElement;
        var e = new EntradaPavimento();
        foreach (JsonElement p in raiz.GetProperty("eixo").GetProperty("pontos").EnumerateArray())
            e.Eixo.Add((p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble()));
        e.Quads = Linhas(raiz.GetProperty("quads"));
        e.Guias = Linhas(raiz.GetProperty("guia"));
        e.Divisas = Linhas(raiz.GetProperty("divisas"), d => !d.GetProperty("layer").GetString()!.Contains("_LCA", StringComparison.OrdinalIgnoreCase));
        e.Existente = Linhas(raiz.GetProperty("existente"));
        return e;
    }

    private static void Foto(PavimentoVisor visor, int w, int h, string arquivo)
    {
        visor.InvalidateVisual();
        visor.Measure(new System.Windows.Size(w, h));
        visor.Arrange(new Rect(0, 0, w, h));
        visor.UpdateLayout();
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visor);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using FileStream fs = File.Create(arquivo);
        enc.Save(fs);
        Console.WriteLine("  " + arquivo);
    }

    [STAThread]
    private static int Main(string[] args)
    {
        string? json = args.Length > 0 && args[0].Trim().Length > 0 ? args[0] : Procurar();
        if (json == null || !File.Exists(json)) { Console.Error.WriteLine("Arquivo de dados nao encontrado."); return 2; }
        string saida = args.Length > 1 ? args[1] : Path.Combine(Environment.CurrentDirectory, "fotos-visor");
        Directory.CreateDirectory(saida);

        EntradaPavimento e = Carregar(json);
        ModeloPavimento m = ModeloPavimento.Montar(e);
        Console.WriteLine($"Faixas {string.Join(", ", m.NumerosDeFaixa)}; {m.Areas.Count} areas; {m.Pendencias.Count} pendencias; pavimento {m.Pavimento.Area:0} m2");

        // cores das solucoes padrao (ACI 3, 4, 30, 40, 6, 5, 1) em RGB
        var cores = new Dictionary<string, System.Windows.Media.Color>
        {
            ["A"] = System.Windows.Media.Color.FromRgb(0, 255, 0), ["B"] = System.Windows.Media.Color.FromRgb(0, 255, 255), ["Tipo 1"] = System.Windows.Media.Color.FromRgb(255, 127, 0),
            ["Tipo 2"] = System.Windows.Media.Color.FromRgb(255, 191, 0), ["D"] = System.Windows.Media.Color.FromRgb(255, 0, 255), ["PED"] = System.Windows.Media.Color.FromRgb(0, 0, 255),
            ["Implantação"] = System.Windows.Media.Color.FromRgb(255, 0, 0),
        };
        // Hatch pattern de algumas solucoes, para ver o desenho do padrao no visor e na legenda
        var padroes = new Dictionary<string, string> { ["Tipo 2"] = "ANSI31", ["B"] = "ANSI37", ["D"] = "DOTS", ["PED"] = "NET" };
        var trechos = new List<PavTrecho>();
        var itens = VisorItens.Base(m);
        int id = 1;
        void Faixa(int n, double s1, double s2, string sol, bool fatia = false)
        {
            if (!m.NumerosDeFaixa.Contains(n)) return;
            Regiao r = fatia ? m.FatiaNovaFaixa(n, s1, s2) : m.RegiaoFaixa(n, s1, s2);
            if (r.Vazia) { Console.WriteLine($"  (sem area: faixa {n} {s1}-{s2} {sol})"); return; }
            var t = new PavTrecho { Id = id++, Solucao = sol, Faixa = n, Inicio = s1, Fim = s2, Modo = fatia ? PavTrecho.Fatia : PavTrecho.Inteira, Area = r.Area };
            trechos.Add(t);
            itens.Add(VisorItens.Trecho(t, r, cores[sol], padroes.GetValueOrDefault(sol, "SOLID")));
        }
        Faixa(1, 80, 300, "A");
        Faixa(2, 150, 420, "B");
        Faixa(3, 300, 520, "Tipo 1");
        Faixa(4, 555.4, 604, "Implantação");
        Faixa(1, 555.4, 584, "Implantação", fatia: true);
        Faixa(4, 100, 260, "Tipo 2");
        if (m.Areas.Count > 2)
        {
            AreaAParte a = m.Areas[2];
            var t = new PavTrecho { Id = id++, Solucao = "D", Faixa = 0, AreaCodigo = a.Codigo, Inicio = a.De, Fim = a.Ate, Area = a.Area.Area };
            trechos.Add(t);
            itens.Add(VisorItens.Trecho(t, a.Area, cores["D"], padroes["D"]));
        }
        var legenda = PavDados.SolucoesPadrao().Select(x =>
        {
            var ts = trechos.Where(t => t.Solucao == x.Nome).ToList();
            return new VisorLegenda(x.Nome, x.Descricao, cores[x.Nome], ts.Sum(t => t.Area), ts.Count, padroes.GetValueOrDefault(x.Nome, "SOLID"));
        }).ToList();

        // como no painel: a planta e o diagrama linear sao dois visores sobre os mesmos objetos
        const int w = 880, h = 320;
        PavimentoVisor Novo(bool linear, int altura, bool comLegenda)
        {
            var v = new PavimentoVisor { SolucaoAtual = "A", Retificada = linear, VerLegenda = comLegenda };
            v.Measure(new System.Windows.Size(w, altura));
            v.Arrange(new Rect(0, 0, w, altura));
            v.UpdateLayout();
            v.Definir(m, itens, legenda, e.Existente);
            v.Enquadrar();
            return v;
        }
        var planta = Novo(false, h, true);
        Foto(planta, w, h, Path.Combine(saida, "1-planta-inteira.png"));
        planta.Selecionados.Add("T4");
        planta.Mostrar(new[] { "T4" });
        Foto(planta, w, h, Path.Combine(saida, "2-planta-trecho-marcado.png"));
        planta.Selecionados.Clear();
        planta.Selecionados.Add("T1");
        planta.Mostrar(new[] { "T1" });
        Foto(planta, w, h, Path.Combine(saida, "3-planta-trecho-longo-marcado.png"));
        planta.Selecionados.Clear();
        planta.Mostrar(new[] { "T6" });
        Foto(planta, w, h, Path.Combine(saida, "4-planta-trecho-hachura-ansi31.png"));

        var linear = Novo(true, 150, false);
        Foto(linear, w, 150, Path.Combine(saida, "5-diagrama-inteiro.png"));
        linear.Realce.Add("F2");
        linear.Selecionados.Add("T3");
        linear.Mostrar(new[] { "T3" });
        Foto(linear, w, 150, Path.Combine(saida, "6-diagrama-trecho-marcado-faixa-realcada.png"));
        Foto(Novo(true, 100, false), w, 100, Path.Combine(saida, "7-diagrama-baixo.png"));
        Foto(Novo(true, 260, true), w, 260, Path.Combine(saida, "8-diagrama-sozinho-com-legenda.png"));
        Foto(Novo(false, 200, true), w, 200, Path.Combine(saida, "9-planta-visor-baixo.png"));
        return 0;
    }
}
