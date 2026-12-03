using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.CorridorTools.CorridorSplit;

/// <summary>
/// Overrides de secao por estaca (Section Editor / Corridor Properties):
/// - parametro: valor de um parametro de subassembly alterado numa estaca.
///   Copiado lendo o valor na origem e gravando o mesmo valor na mesma
///   estaca do corredor novo (AppliedSubassemblyParam&lt;T&gt;.Value).
/// - geometria: edicao grafica da secao. A API nao permite recriar; o
///   corredor novo usa a geometria calculada (o usuario confirma antes).
/// </summary>
internal static class CorridorSplitOverrides
{
    private const double StationTol = 1e-4;
    private const string Mod = "CORRSPLIT";

    internal sealed record ParamOverride(
        double Station, int SubassemblyIndex, AcadDb.ObjectId SubassemblyId,
        string KeyName, string DisplayName, Type ValueType, object? Value, string Comment);

    internal sealed record RegionOverrides(
        List<ParamOverride> Parameters, List<double> ParameterStations, List<double> GeometryStations)
    {
        public bool Any => Parameters.Count > 0 || GeometryStations.Count > 0;
    }

    /// <summary>Resumo rapido (so estacas), usado na janela.</summary>
    public static (int Parameter, int Geometry) Count(CivilDb.BaselineRegion region)
    {
        int p = 0, g = 0;
        foreach (var info in region.GetOverriddenStations())
        {
            if (info.IsParameterOverridden) p++;
            if (info.IsGeometryOverridden) g++;
        }
        return (p, g);
    }

    /// <summary>Le todos os parametros com override da regiao de origem.</summary>
    public static RegionOverrides Read(CivilDb.BaselineRegion region)
    {
        var result = new RegionOverrides(new List<ParamOverride>(), new List<double>(), new List<double>());
        foreach (var info in region.GetOverriddenStations())
        {
            if (info.IsGeometryOverridden) result.GeometryStations.Add(info.Station);
            if (!info.IsParameterOverridden) continue;
            result.ParameterStations.Add(info.Station);

            var applied = AppliedAt(region, info.Station)
                ?? throw new InvalidOperationException("Regiao '" + region.Name +
                    "': nao encontrei a secao calculada da estaca " + Sta(info.Station) +
                    " (override). Reconstrua o corredor de origem e tente de novo.");

            int index = 0;
            foreach (CivilDb.AppliedSubassembly sub in applied.GetAppliedSubassemblies())
            {
                foreach (var param in sub.Parameters)
                {
                    if (!param.IsOverriden) continue;
                    result.Parameters.Add(new ParamOverride(info.Station, index, sub.SubassemblyId,
                        param.KeyName, param.DisplayName, param.ValueType, param.ValueAsObject,
                        param.Comment ?? string.Empty));
                }
                index++;
            }
        }
        return result;
    }

    /// <summary>
    /// Garante que a estaca exista no corredor novo. Retorna true se precisou
    /// acrescentar alguma estaca (o chamador reconstrói antes de aplicar).
    /// </summary>
    public static bool EnsureStations(CivilDb.BaselineRegion region, RegionOverrides data)
    {
        bool added = false;
        var stations = region.AppliedAssemblies.Stations();
        foreach (double st in data.ParameterStations)
        {
            if (stations.Any(x => Math.Abs(x - st) <= StationTol)) continue;
            region.AddStation(st, "Override (CORRSPLIT)");
            PluginLog.Info(Mod, "Regiao '" + region.Name + "': estaca " + Sta(st) +
                " acrescentada no corredor novo para receber o override.");
            added = true;
        }
        return added;
    }

    /// <summary>Grava os valores na regiao nova. Devolve quantos foram gravados.</summary>
    public static int Apply(CivilDb.BaselineRegion region, RegionOverrides data, List<string> failures)
    {
        int applied = 0;
        foreach (var group in data.Parameters.GroupBy(x => x.Station))
        {
            var assembly = AppliedAt(region, group.Key);
            if (assembly == null)
            {
                foreach (var o in group) failures.Add(Describe(region, o) + ": estaca nao existe no corredor novo");
                continue;
            }
            var subs = Subs(assembly);
            foreach (var o in group)
            {
                var sub = FindSub(subs, o);
                if (sub == null)
                {
                    failures.Add(Describe(region, o) + ": subassembly nao encontrada na secao nova");
                    continue;
                }
                try
                {
                    var method = typeof(CivilDb.AppliedSubassembly).GetMethods()
                        .First(m => m.Name == "GetParameter" && m.IsGenericMethodDefinition &&
                            m.GetParameters().Length == 1)
                        .MakeGenericMethod(o.ValueType);
                    object param = method.Invoke(sub, new object[] { o.KeyName })
                        ?? throw new InvalidOperationException("parametro nao encontrado");
                    var prop = param.GetType().GetProperty("Value")
                        ?? throw new InvalidOperationException("propriedade Value ausente");
                    prop.SetValue(param, o.Value);
                    if (o.Comment.Length > 0 && param is CivilDb.IAppliedSubassemblyParam ip)
                    {
                        try { ip.Comment = o.Comment; } catch (System.Exception) { }
                    }
                    applied++;
                }
                catch (System.Exception ex)
                {
                    var inner = ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex;
                    failures.Add(Describe(region, o) + ": " + inner.Message);
                }
            }
        }
        return applied;
    }

    /// <summary>Confere, depois do Rebuild, se cada override ficou gravado.</summary>
    public static void Verify(CivilDb.BaselineRegion region, RegionOverrides data, List<string> failures)
    {
        foreach (var group in data.Parameters.GroupBy(x => x.Station))
        {
            var assembly = AppliedAt(region, group.Key);
            var subs = assembly == null ? null : Subs(assembly);
            foreach (var o in group)
            {
                var sub = subs == null ? null : FindSub(subs, o);
                var param = sub?.Parameters.FirstOrDefault(p => p.KeyName == o.KeyName);
                if (param == null)
                    failures.Add(Describe(region, o) + ": nao encontrado apos reconstruir");
                else if (!param.IsOverriden || !SameValue(param.ValueAsObject, o.Value))
                    failures.Add(Describe(region, o) + ": valor " + Fmt(param.ValueAsObject) +
                        " no corredor novo (origem " + Fmt(o.Value) + ")");
            }
        }
    }

    private static List<CivilDb.AppliedSubassembly> Subs(CivilDb.AppliedAssembly assembly)
    {
        var list = new List<CivilDb.AppliedSubassembly>();
        foreach (CivilDb.AppliedSubassembly sub in assembly.GetAppliedSubassemblies()) list.Add(sub);
        return list;
    }

    private static CivilDb.AppliedSubassembly? FindSub(List<CivilDb.AppliedSubassembly> subs, ParamOverride o)
    {
        if (o.SubassemblyIndex < subs.Count && subs[o.SubassemblyIndex].SubassemblyId == o.SubassemblyId)
            return subs[o.SubassemblyIndex];
        return subs.FirstOrDefault(s => s.SubassemblyId == o.SubassemblyId);
    }

    private static CivilDb.AppliedAssembly? AppliedAt(CivilDb.BaselineRegion region, double station)
    {
        var col = region.AppliedAssemblies;
        try
        {
            if (col.IsValidStation(station)) return col.GetItemAt(station);
        }
        catch (System.Exception) { }
        var stations = col.Stations();
        for (int i = 0; i < stations.Length; i++)
            if (Math.Abs(stations[i] - station) <= StationTol)
                return col[i];
        return null;
    }

    private static bool SameValue(object? a, object? b)
    {
        if (a is double x && b is double y) return Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(x));
        return Equals(a, b);
    }

    private static string Describe(CivilDb.BaselineRegion region, ParamOverride o) =>
        "Regiao '" + region.Name + "', estaca " + Sta(o.Station) + ", " + o.DisplayName +
        " (" + o.KeyName + ") = " + Fmt(o.Value);

    internal static string Sta(double v) => v.ToString("F3", CultureInfo.InvariantCulture);

    private static string Fmt(object? v) => v switch
    {
        null => "(vazio)",
        double d => d.ToString("G6", CultureInfo.InvariantCulture),
        _ => v.ToString() ?? ""
    };
}
