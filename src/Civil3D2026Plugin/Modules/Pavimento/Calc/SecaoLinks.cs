namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>Liga os links de topo do pavimento de uma secao do Corridor aos da secao seguinte.</summary>
public static class SecaoLinks
{
    private static double Dist(Pt a, Pt b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>
    /// Pares de links de topo de duas secoes vizinhas (mesmo subassembly). A ordem dos links pode trocar de uma secao para a
    /// outra (visto na primeira secao de uma Region, 19/12/2026): cada link da anterior casa com o mais proximo ainda livre
    /// da seguinte. Ligar pelo indice cruzava os quadros e deixava um dente sem pavimento no bordo.
    /// </summary>
    public static List<((Pt A, Pt B) De, (Pt A, Pt B) Para)> Casar(IReadOnlyList<(Pt A, Pt B)> anterior, IReadOnlyList<(Pt A, Pt B)> secao)
    {
        var pares = new List<((Pt A, Pt B), (Pt A, Pt B))>();
        var livres = Enumerable.Range(0, secao.Count).ToList();
        foreach (var a in anterior)
        {
            if (livres.Count == 0) break;
            int melhor = 0; double menor = double.MaxValue;
            for (int i = 0; i < livres.Count; i++)
            {
                var l = secao[livres[i]];
                // o link pode vir com as pontas trocadas: vale o sentido que fica mais perto
                double d = Math.Min(Dist(a.A, l.A) + Dist(a.B, l.B), Dist(a.A, l.B) + Dist(a.B, l.A));
                if (d < menor) { menor = d; melhor = i; }
            }
            var para = secao[livres[melhor]];
            livres.RemoveAt(melhor);
            if (Dist(a.A, para.B) + Dist(a.B, para.A) < Dist(a.A, para.A) + Dist(a.B, para.B)) para = (para.B, para.A);
            pares.Add((a, para));
        }
        return pares;
    }
}
