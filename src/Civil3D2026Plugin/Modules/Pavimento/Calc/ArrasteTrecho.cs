namespace Civil3D2026Plugin.Modules.Pavimento.Calc;

/// <summary>
/// Regra do arraste de um trecho pela ponta ou inteiro (contas puras, sem Civil): o trecho so para na ponta da faixa e
/// toma o lugar dos outros trechos da mesma faixa e limite (pedido do Heyvid em 21/12/2026: com a via toda preenchida o
/// arraste nao servia para nada).
/// </summary>
public static class ArrasteTrecho
{
    /// <summary>Folga para dois trechos contarem como encostados.</summary>
    public const double Colado = 0.02;

    /// <summary>Menor comprimento de trecho; vizinho que ficaria menor sai.</summary>
    public const double Minimo = 0.10;

    /// <summary>
    /// Estacas novas. grip: 0 = inicio, 1 = fim, 2 = mover. de/ate = pontas da faixa. outros = trechos da mesma faixa e
    /// limite. Devolve o proprio trecho (Id = id) e os outros que mudam; outro coberto inteiro vem com Inicio = Fim (sai).
    /// Quem estava a frente encolhe quando o trecho avanca sobre ele, quem estava atras idem; ao mover, o que estava
    /// encostado atras do movimento estica e continua encostado. Quem ja se sobrepunha ao trecho fica como esta.
    /// </summary>
    public static List<(int Id, double Inicio, double Fim)> Calcular(
        int id, double inicio, double fim, double de, double ate, int grip, double ds,
        IEnumerable<(int Id, double Inicio, double Fim)> outros)
    {
        var r = new List<(int, double, double)>();
        if (grip is < 0 or > 2) return r;
        double lo = Math.Min(inicio, de), hi = Math.Max(fim, ate);
        double ini = inicio, f = fim;
        switch (grip)
        {
            case 0: ini = Math.Clamp(ini + ds, lo, Math.Max(lo, f - Minimo)); break;
            case 1: f = Math.Clamp(f + ds, Math.Min(hi, ini + Minimo), hi); break;
            default:
                ds = Math.Clamp(ds, lo - ini, hi - f);
                ini += ds; f += ds;
                break;
        }
        ini = Math.Round(ini, 2); f = Math.Round(f, 2);
        r.Add((id, ini, f));
        foreach ((int oid, double oIni, double oFim) in outros)
        {
            if (oid == id) continue;
            double oi = oIni, of = oFim;
            if (oIni >= fim - Colado)
            {
                if (f > oi) oi = f;
                else if (grip == 2 && Math.Abs(oIni - fim) <= Colado) oi = f;
            }
            else if (oFim <= inicio + Colado)
            {
                if (ini < of) of = ini;
                else if (grip == 2 && Math.Abs(oFim - inicio) <= Colado) of = ini;
            }
            else continue;
            if (Math.Abs(oi - oIni) < 0.005 && Math.Abs(of - oFim) < 0.005) continue;
            r.Add(of - oi < Minimo ? (oid, oIni, oIni) : (oid, oi, of));
        }
        return r;
    }
}
