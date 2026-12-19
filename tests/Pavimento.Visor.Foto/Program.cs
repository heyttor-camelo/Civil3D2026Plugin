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
        string? json = args.Length > 0 ? args[0] : Procurar();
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
            itens.Add(VisorItens.Trecho(t, r, cores[sol]));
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
            itens.Add(VisorItens.Trecho(t, a.Area, cores["D"]));
        }
        var legenda = PavDados.SolucoesPadrao().Select(x =>
        {
            var ts = trechos.Where(t => t.Solucao == x.Nome).ToList();
            return new VisorLegenda(x.Nome, x.Descricao, cores[x.Nome], ts.Sum(t => t.Area), ts.Count);
        }).ToList();

        const int w = 880, h = 320;
        var visor = new PavimentoVisor { SolucaoAtual = "A" };
        visor.Measure(new System.Windows.Size(w, h));
        visor.Arrange(new Rect(0, 0, w, h));
        visor.UpdateLayout();
        visor.Definir(m, itens, legenda, e.Existente);

        visor.Enquadrar();
        Foto(visor, w, h, Path.Combine(saida, "1-planta-inteira.png"));
        visor.Selecionados.Add("T4");
        visor.Mostrar(new[] { "T4" });
        Foto(visor, w, h, Path.Combine(saida, "2-planta-trecho-marcado.png"));
        visor.Selecionados.Clear();
        visor.Retificada = true;
        Foto(visor, w, h, Path.Combine(saida, "3-retificada-inteira.png"));
        visor.Realce.Add("F2");
        visor.Mostrar(new[] { "T3" });
        Foto(visor, w, h, Path.Combine(saida, "4-retificada-trecho-faixa-realcada.png"));
        visor.Realce.Clear();
        visor.Retificada = false;
        Foto(visor, w, 200, Path.Combine(saida, "5-planta-visor-baixo.png"));
        return 0;
    }
}
