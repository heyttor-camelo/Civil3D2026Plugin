using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Parte do C3DVIARIOTESTE que confere as elevacoes da rede contra os objetos do Civil: de onde saiu o greide de cada
/// eixo, o encontro das vias, a malha da vista 3D, a Surface da rede e os perfis amarrados. So leitura.
/// </summary>
internal static class ViarioRelevoTeste
{
    private const int MaxEixos = 40, MaxNos = 20;

    private static string T(double v, string formato = "0.000") => v.ToString(formato, CultureInfo.InvariantCulture);

    /// <summary>Devolve as elevacoes calculadas, para conferir tambem os perfis (nulo sem rede).</summary>
    public static (ViarioRelevo Relevo, ViarioRelevoFonte Fonte)? Conferir(AcadDb.Transaction tr, AcadDb.Database db, IReadOnlyList<AxisInput> axes, ViarioResult rede, List<string> linhas, ref int ok, ref int falha)
    {
        if (axes.Count == 0)
            return null;

        RelevoOpcoes op = ViarioStore.LoadRelevo(db);
        ViarioRelevoFonte fonte = new(db);
        Stopwatch relogio = Stopwatch.StartNew();
        fonte.Conferir(op.Superficie, axes);
        Dictionary<string, Greide> greides = new();
        foreach (AxisInput a in axes)
        {
            if (fonte.De(a) is Greide g)
                greides[a.Key] = g;
        }

        long leitura = relogio.ElapsedMilliseconds;
        Dictionary<string, string> proprios = ViarioSync.AxisNames(db, axes.Select(a => a.Key));
        string Nome(string chave) => proprios.TryGetValue(chave, out string? n) && n.Length > 0 ? n : "eixo " + chave;
        linhas.Add($"Elevacoes: Surface {(fonte.Surface.Length > 0 ? $"\"{fonte.Surface}\"" : "nenhuma")} ({(op.Superficie.Length == 0 ? "automatica" : "escolhida")}); " +
                   $"greide pelo Profile em {greides.Count(g => g.Value.Fonte == FonteGreide.Civil)}, pela Surface em {greides.Count(g => g.Value.Fonte == FonteGreide.Terreno)}, " +
                   $"de {axes.Count} eixo(s), em {leitura} ms; ligacao padrao {op.Ligacao}, {op.Nos.Count} intersecao(oes) com opcao propria.");

        CivilDb.Surface? surface = !fonte.SurfaceId.IsNull ? tr.GetObject(fonte.SurfaceId, AcadDb.OpenMode.ForRead, false) as CivilDb.Surface : null;
        foreach (AxisInput a in axes.Take(MaxEixos))
        {
            if (!greides.TryGetValue(a.Key, out Greide? g))
            {
                linhas.Add($"  {Nome(a.Key)}: sem Profile nem Surface.");
                continue;
            }

            // Em estacas que nao sao as lidas, contra o proprio objeto do Civil.
            (AcadDb.ObjectId Id, string Nome)? profile = fonte.ProfileDe(a);
            CivilDb.Profile? p = profile is { } x ? tr.GetObject(x.Id, AcadDb.OpenMode.ForRead, false) as CivilDb.Profile : null;
            double maior = 0;
            int n = 0;
            for (int i = 0; i < 23; i++)
            {
                double s = a.Path.Length * (i + 0.37) / 23.0;
                if ((p is not null ? NoProfile(tr, p, a.Path.PointAt(s)) : surface is not null ? NaSurface(surface, a.Path.PointAt(s)) : null) is not double z)
                    continue;
                maior = Math.Max(maior, Math.Abs(z - g.Em(s)));
                n++;
            }

            string faixa = $"de {T(g.Em(0))} a {T(g.Em(a.Path.Length))}, {n} estaca(s) comparada(s), maior diferenca {T(maior)} m";
            if (p is null)
            {
                linhas.Add($"  {Nome(a.Key)}: Surface suavizada, {faixa}.");
                continue;
            }

            bool confere = n > 0 && maior < 0.02;
            linhas.Add($"{(confere ? "OK   " : "FALHA")} {Nome(a.Key)}: Profile \"{profile!.Value.Nome}\", {faixa}.");
            if (confere) ok++; else falha++;
        }

        ViarioRelevo relevo = ViarioRelevo.Calcular(rede, greides, op);
        double degrau = 0;
        int encontros = 0;
        foreach (NoVertical no in relevo.Nos)
        {
            foreach (Amarracao a in no.Amarracoes)
            {
                double principal = a.NoBordo ? relevo.Linha(a.Principal, a.LadoPrincipal, EdgeLevel.Pista, a.EstacaPrincipal) : relevo.Eixo(a.Principal, a.EstacaPrincipal);
                degrau = Math.Max(degrau, Math.Abs(relevo.Eixo(a.Eixo, a.Estaca) - principal));
                encontros++;
            }
        }

        bool liso = degrau < 0.002;
        linhas.Add($"{(liso ? "OK   " : "FALHA")} Encontro das vias: {encontros} chegada(s) em {relevo.Nos.Count} intersecao(oes), maior degrau {T(degrau, "0.0000")} m.");
        if (liso) ok++; else falha++;
        foreach (NoVertical no in relevo.Nos.Take(MaxNos))
        {
            linhas.Add($"  {Nome(no.Principal)} passa direto ({(op.Nos.ContainsKey(no.Chave) ? "opcao gravada" : "automatica")}, ligacao {no.Ligacao}); " +
                       string.Join("; ", no.Amarracoes.Select(a => $"{Nome(a.Eixo)} chega em {T(a.Elevacao)}, rampa {T(relevo.RampaDeChegada(a) * 100.0, "0.0")}%, ajuste {T(a.Ajuste, "0.00")} m")) + ".");
        }

        // A malha da vista 3D: a rede toda ou, na grande, a regiao em volta da primeira intersecao.
        Box2? janela = rede.Nodes.Count > 60 ? Box2.Empty.Add(rede.Nodes[0].Point).Inflate(450.0) : null;
        relogio.Restart();
        Rede3D? montada = Rede3D.Montar(relevo, new OpcoesCena(), ViarioStore.LoadSignage(db), janela, Nome);
        if (montada is null)
        {
            linhas.Add("AVISO nenhuma via para a vista 3D.");
            return (relevo, fonte);
        }

        ViarioMalha malha = montada.Malha;
        double maisLonge = 0;
        int pontos = 0;
        foreach (AxisInput a in axes.Where(a => a.Section.Canteiro < 0.01 && (janela is not Box2 j || a.Path.Bounds().Intersects(j))))
        {
            for (double s = 12.5; s < a.Path.Length; s += 25.0)
            {
                V2 onde = a.Path.PointAt(s);
                if (rede.Nodes.Any(no => V2.Dist(no.Point, onde) < 40.0) || malha.Elevacao(onde) is not double z)
                    continue;
                maisLonge = Math.Max(maisLonge, Math.Abs(z - relevo.Eixo(a.Key, s)));
                pontos++;
            }
        }

        bool boa = malha.Abertas.Count == 0 && malha.Falhas == 0 && malha.Desencontros == 0 && maisLonge < 0.05;
        linhas.Add($"{(boa ? "OK   " : "FALHA")} Malha 3D{(janela is null ? "" : " (parte da rede)")}: {montada.Cena.Cores.Count} triangulos, {montada.Rotulos.Count} rotulos, " +
                   $"{malha.Abertas.Count} contorno(s) aberto(s), {malha.Falhas} breakline(s) perdida(s), {malha.Desencontros} desencontro(s); eixo x malha em {pontos} ponto(s): {T(maisLonge)} m; {relogio.ElapsedMilliseconds} ms.");
        if (boa) ok++; else falha++;
        ConferirSurface(tr, db, axes, relevo, linhas, ref ok, ref falha);
        return (relevo, fonte);
    }

    /// <summary>A Surface gravada no Civil contra a que a rede daria agora.</summary>
    private static void ConferirSurface(AcadDb.Transaction tr, AcadDb.Database db, IReadOnlyList<AxisInput> axes, ViarioRelevo relevo, List<string> linhas, ref int ok, ref int falha)
    {
        AcadDb.ObjectId id = ViarioCivilSurface.Achar(db);
        if (id.IsNull)
        {
            linhas.Add("Surface da rede: nao gerada (C3DVIARIOCIVIL > Surface).");
            return;
        }

        CivilDb.TinSurface s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForRead);
        if (ViarioCivilRelevo.Montar(relevo, axes, ViarioStore.LoadSurfaceScope(db), out int semElevacao) is not SuperficieDaRede certa)
        {
            linhas.Add($"AVISO Surface \"{s.Name}\": a rede nao tem elevacao agora; ficou a ultima gravada.");
            return;
        }

        // Dentro de cada triangulo da malha (ate 400) e no meio de cada quadra, contra o Civil.
        double maior = 0;
        int fora = 0, dentro = 0, pontos = 0;
        int salto = Math.Max(1, certa.Triangulos.Count / 400);
        for (int i = 0; i < certa.Triangulos.Count; i += salto)
        {
            (int a, int b, int c) = certa.Triangulos[i];
            V2 centro = (certa.Pontos[a].P + certa.Pontos[b].P + certa.Pontos[c].P) * (1.0 / 3.0);
            pontos++;
            if (NaSurface(s, centro) is double z)
                maior = Math.Max(maior, Math.Abs(z - ((certa.Pontos[a].Z + certa.Pontos[b].Z + certa.Pontos[c].Z) / 3.0)));
            else
                fora++;
        }

        List<ContornoDaRede> quadras = certa.Contornos.Where(c => c.Furo).ToList();
        foreach (ContornoDaRede quadra in quadras)
        {
            // Um ponto logo para dentro da quadra, no maior lado dela (a via fica a esquerda).
            int n = quadra.Pontos.Count, maiorLado = Enumerable.Range(0, n).MaxBy(k => V2.Dist(quadra.Pontos[k], quadra.Pontos[(k + 1) % n]));
            V2 p = quadra.Pontos[maiorLado], lado = quadra.Pontos[(maiorLado + 1) % n] - p;
            if (NaSurface(s, p + (lado * 0.5) - (lado.Unit().Left * Math.Min(0.05, quadra.Area / lado.Length / 4.0))) is not null)
                dentro++;
        }

        int triangulos = (int)s.GetTinProperties().NumberOfTriangles;
        List<string>? marca = ViarioStore.ReadValues(s);
        bool emDia = marca is { Count: >= 4 } && marca[3] == certa.Marca();
        bool minha = Enumerable.Range(0, s.Operations.Count).All(i => ViarioCivilSurface.Nossa(s.Operations[i]));
        bool confere = fora == 0 && dentro == 0 && maior < 0.005 && Math.Abs(triangulos - certa.Triangulos.Count) <= certa.Triangulos.Count / 200;
        string texto = $"Surface \"{s.Name}\": {triangulos} triangulos ({certa.Triangulos.Count} na malha), {pontos} ponto(s) comparado(s), maior diferenca {T(maior)} m, " +
                       $"{fora} fora dela, {dentro} de {quadras.Count} quadra(s) coberta(s)" + (semElevacao > 0 ? $"; {semElevacao} via(s) sem elevacao de fora" : "");
        if (!emDia)
            linhas.Add($"AVISO {texto}. Atrasada em relacao a rede (Atualizar rede).");
        else if (!minha)
            linhas.Add($"AVISO {texto}. Tem edicoes do usuario na Definition, que ficam por cima da rede.");
        else
            linhas.Add($"{(confere ? "OK   " : "FALHA")} {texto}.");
        if (!emDia || !minha)
            return;
        if (confere) ok++; else falha++;
    }

    private static double? NoProfile(AcadDb.Transaction tr, CivilDb.Profile p, V2 onde)
    {
        try
        {
            if (tr.GetObject(p.AlignmentId, AcadDb.OpenMode.ForRead, false) is not CivilDb.Alignment al)
                return null;
            double s = 0, afastamento = 0;
            al.StationOffset(onde.X, onde.Y, ref s, ref afastamento);
            return s > p.StartingStation && s < p.EndingStation && Math.Abs(afastamento) < 0.15 ? p.ElevationAt(s) : null;
        }
        catch
        {
            return null;
        }
    }

    private static double? NaSurface(CivilDb.Surface surface, V2 onde)
    {
        try
        {
            return surface.FindElevationAtXY(onde.X, onde.Y);
        }
        catch
        {
            return null;
        }
    }
}
