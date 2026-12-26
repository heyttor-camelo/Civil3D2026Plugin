using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Civil;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Superelevation nativa dos alinhamentos dos eixos: as estacas criticas e o caimento de cada lado, que as subassemblies de
/// pista leem no Corridor e que aparecem no Superelevation Tabular Editor.
///
/// Medido no Civil 2026 (tests/viario/civil, SondaSuper e SondaCorredor): o caimento e uma fracao negativa quando desce do
/// eixo para o bordo; entre duas estacas ele varia em linha reta; o Civil cria sozinho uma curva por arco e as estacas das
/// pontas (Begin e End alignment), com zero; refazer a geometria apaga as outras.
/// </summary>
internal static class ViarioCivilSuper
{
    private static readonly SuperelevationCrossSegmentType[] Esquerda =
    {
        SuperelevationCrossSegmentType.LeftOutLaneCrossSlope, SuperelevationCrossSegmentType.LeftInLaneCrossSlope,
        SuperelevationCrossSegmentType.LeftOutShoulderCrossSlope, SuperelevationCrossSegmentType.LeftInShoulderCrossSlope
    };

    private static readonly SuperelevationCrossSegmentType[] Direita =
    {
        SuperelevationCrossSegmentType.RightOutLaneCrossSlope, SuperelevationCrossSegmentType.RightInLaneCrossSlope,
        SuperelevationCrossSegmentType.RightOutShoulderCrossSlope, SuperelevationCrossSegmentType.RightInShoulderCrossSlope
    };

    /// <summary>Impressao digital do que o alinhamento tem de guardar (vazia = nada).</summary>
    public static string Marca(SuperDoEixo super, double normal)
    {
        if (super.Estacas.Count == 0)
            return string.Empty;
        Impressao m = new Impressao().Junta(100.0 * normal);
        foreach (EstacaSuper e in super.Estacas)
            m.Junta(e.S).Junta((long)e.Tipo).Junta(100.0 * e.Esquerda).Junta(100.0 * e.Direita);
        return "SUPER" + m;
    }

    /// <summary>Troca as estacas criticas pelas da rede. Sem superelevacao, o alinhamento volta a ficar como o Civil cria.</summary>
    public static void Gravar(CivilDb.Alignment al, SuperDoEixo super)
    {
        CivilDb.SuperelevationCriticalStationCollection estacas = Estacas(al);
        for (int i = estacas.Count - 1; i >= 0; i--)
        {
            if (!NaPonta(estacas[i]))
                estacas.RemoveAt(i);
        }

        bool tem = super.Estacas.Count > 0;
        double inicio = al.StartingStation, fim = al.EndingStation;
        for (int i = 0; i < estacas.Count; i++)
        {
            if (NaPonta(estacas[i]))
                Caimentos(estacas[i], tem ? super.Caimento(1, estacas[i].Station - inicio) : 0, tem ? super.Caimento(-1, estacas[i].Station - inicio) : 0);
        }

        foreach (EstacaSuper e in super.Estacas)
        {
            // Nas pontas ja existe a do Civil.
            double s = inicio + e.S;
            if (s - inicio < 0.01 || fim - s < 0.01)
                continue;
            estacas.Add(s, Tipo(e.Tipo), Entrando(super, e)
                ? SuperelevationAttainmentRegionType.BeginingAttainmentRegion : SuperelevationAttainmentRegionType.EndingAttainmentRegion);
            Caimentos(estacas.GetCriticalStationAt(s, 0.005) ?? throw new InvalidOperationException($"estaca {s:0.00} nao gravada"), e.Esquerda, e.Direita);
        }

        // Olha as curvas de novo, com as estacas ja no lugar. Depois da primeira superelevacao de um alinhamento, a
        // primeira leitura delas fora daqui faz a API do Civil travar o desenho por conta propria (no construtor de
        // SuperelevationCurveCollection) e deixa um passo a mais no Undo: quem so conferisse o alinhamento logo depois
        // fazia a mudanca pedir dois U. Visto no teste com tela de 26/12/2026.
        _ = al.SuperelevationCurves.Count;
    }

    /// <summary>
    /// Maior diferenca de caimento (em pontos percentuais) entre o alinhamento e a rede, nas estacas em que ele muda e de 5
    /// em 5 m.
    /// </summary>
    public static double Diferenca(CivilDb.Alignment al, SuperDoEixo super)
    {
        _ = Estacas(al).Count;
        double maior = 0, inicio = al.StartingStation, comprimento = al.EndingStation - inicio;
        IEnumerable<double> onde = Enumerable.Range(0, (int)(comprimento / 5.0) + 1).Select(i => i * 5.0).Concat(super.Estacas.Select(e => e.S)).Append(comprimento);
        foreach (double s in onde.Select(s => Math.Clamp(s, 0.0, comprimento)))
        {
            maior = Math.Max(maior, Math.Abs(al.GetCrossSlopeAtStation(inicio + s, Esquerda[0], false) + super.Caimento(1, s)));
            maior = Math.Max(maior, Math.Abs(al.GetCrossSlopeAtStation(inicio + s, Direita[0], false) + super.Caimento(-1, s)));
        }

        return 100.0 * maior;
    }

    /// <summary>
    /// Estacas criticas do alinhamento. Logo depois de refazer a geometria a colecao vem vazia ate alguem olhar as curvas.
    /// </summary>
    private static CivilDb.SuperelevationCriticalStationCollection Estacas(CivilDb.Alignment al)
    {
        _ = al.SuperelevationCurves.Count;
        return al.SuperelevationCriticalStations;
    }

    private static bool NaPonta(CivilDb.SuperelevationCriticalStation c) =>
        c.StationType is SuperelevationCriticalStationType.BeginAlignment or SuperelevationCriticalStationType.EndAlignment;

    /// <summary>Level crown e Reverse crown existem nos dois sentidos: na saida da curva vem depois da taxa cheia.</summary>
    private static bool Entrando(SuperDoEixo super, EstacaSuper e) => e.Tipo switch
    {
        EstacaCritica.EndNormalCrown or EstacaCritica.BeginFullSuper => true,
        EstacaCritica.EndFullSuper or EstacaCritica.BeginNormalCrown => false,
        _ => !super.Curvas.Any(c => e.S > c.CheiaAte - 0.01 && e.S < c.Fim + 0.01)
    };

    private static void Caimentos(CivilDb.SuperelevationCriticalStation c, double esquerda, double direita)
    {
        // Sem o zero negativo, que o Civil mostraria como -0%.
        foreach (SuperelevationCrossSegmentType faixa in Esquerda)
            c.SetSlope(faixa, 0.0 - esquerda);
        foreach (SuperelevationCrossSegmentType faixa in Direita)
            c.SetSlope(faixa, 0.0 - direita);
    }

    private static SuperelevationCriticalStationType Tipo(EstacaCritica tipo) => tipo switch
    {
        EstacaCritica.EndNormalCrown => SuperelevationCriticalStationType.EndNormalCrown,
        EstacaCritica.LevelCrown => SuperelevationCriticalStationType.LevelCrown,
        EstacaCritica.ReverseCrown => SuperelevationCriticalStationType.ReverseCrown,
        EstacaCritica.BeginFullSuper => SuperelevationCriticalStationType.BeginFullSuper,
        EstacaCritica.EndFullSuper => SuperelevationCriticalStationType.EndFullSuper,
        _ => SuperelevationCriticalStationType.BeginNormalCrown
    };
}
