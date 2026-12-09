using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Geometry;

/// <summary>
/// C3DCOPIARPERFIL: copia um perfil de um alinhamento para outro como perfil de layout
/// (editavel), com os PVIs e as curvas verticais (parabola simetrica, assimetrica e circular).
/// Ao contrario do perfil sobreposto nativo, a copia nao fica presa a origem.
///
/// Correspondencia de estacas:
/// - Projecao (padrao): cada PVI vai para a estaca do destino mais proxima do ponto da origem em
///   planta (alinhamentos paralelos, bordos, offsets);
/// - Estaca: mesma estaca, com deslocamento opcional (destino = origem + diferenca);
/// - Proporcional: o comprimento do alinhamento de origem e esticado no do destino.
/// O perfil e cortado no inicio/fim do alinhamento de destino (PVI de borda com a elevacao da
/// origem naquele ponto). Curvas que ficariam cortadas no limite viram PVI simples (aviso).
/// Tudo numa transacao: U desfaz.
/// </summary>
public sealed class ProfileCopyCommands
{
    private const string Modulo = "C3DCOPIARPERFIL";
    private const double Tol = 1e-4;

    private static string _modo = "Projecao";
    private static double _difEstaca;
    private static double _difElevacao;

    private enum CurveKind { None, Sym, Asym, Circ }

    private sealed class SourcePvi
    {
        public double S, Z;
        public CurveKind Kind;
        public double L1, L2, Radius;
    }

    private sealed class TargetPvi
    {
        public double T, Z;
        public CurveKind Kind;
        public double L1, L2, Radius;
        public bool Border;
    }

    [CommandMethod(C3DCommands.Geometria.CopiarPerfil, CommandFlags.Modal)]
    public void CopiarPerfil()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;

        try
        {
            AcadDb.ObjectId srcId = PedirPerfilOrigem(ed, db);
            if (srcId.IsNull)
                return;

            AcadDb.ObjectId dstAlId = PedirAlinhamentoDestino(ed, db);
            if (dstAlId.IsNull)
                return;

            var pk = new PromptKeywordOptions(
                $"\nCorrespondencia das estacas [Projecao/Estaca/Proporcional] <{_modo}>: ", "Projecao Estaca Proporcional") { AllowNone = true };
            PromptResult rk = ed.GetKeywords(pk);
            if (rk.Status == PromptStatus.OK)
                _modo = rk.StringResult;
            else if (rk.Status != PromptStatus.None)
                return;

            if (_modo == "Estaca")
            {
                var pd = new PromptDoubleOptions($"\nDiferenca de estaca (destino - origem) <{_difEstaca.ToString("0.###", CultureInfo.InvariantCulture)}>: ")
                { AllowNone = true, DefaultValue = _difEstaca, UseDefaultValue = true };
                PromptDoubleResult rd = ed.GetDouble(pd);
                if (rd.Status == PromptStatus.OK)
                    _difEstaca = rd.Value;
                else if (rd.Status != PromptStatus.None)
                    return;
            }

            var pz = new PromptDoubleOptions($"\nDiferenca de elevacao a somar <{_difElevacao.ToString("0.###", CultureInfo.InvariantCulture)}>: ")
            { AllowNone = true, DefaultValue = _difElevacao, UseDefaultValue = true };
            PromptDoubleResult rz = ed.GetDouble(pz);
            if (rz.Status == PromptStatus.OK)
                _difElevacao = rz.Value;
            else if (rz.Status != PromptStatus.None)
                return;

            using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
            CivilDb.Profile src = (CivilDb.Profile)tr.GetObject(srcId, AcadDb.OpenMode.ForRead);
            CivilDb.Alignment srcAl = (CivilDb.Alignment)tr.GetObject(src.AlignmentId, AcadDb.OpenMode.ForRead);
            CivilDb.Alignment dstAl = (CivilDb.Alignment)tr.GetObject(dstAlId, AcadDb.OpenMode.ForRead);

            string nomePadrao = Unico(tr, dstAl, $"{src.Name} - copia");
            var ps = new PromptStringOptions($"\nNome do novo perfil <{nomePadrao}>: ") { AllowSpaces = true };
            PromptResult rn = ed.GetString(ps);
            if (rn.Status != PromptStatus.OK)
                return;
            string nome = string.IsNullOrWhiteSpace(rn.StringResult) ? nomePadrao : rn.StringResult.Trim();
            if (nome != nomePadrao && Existe(tr, dstAl, nome))
            {
                nome = Unico(tr, dstAl, nome);
                ed.WriteMessage($"\nJa existe um perfil com esse nome no destino: o novo se chama \"{nome}\".");
            }

            List<SourcePvi> origem = LerPvis(src);
            if (origem.Count < 2)
            {
                ed.WriteMessage("\nO perfil de origem nao tem pontos suficientes para copiar.");
                return;
            }

            var avisos = new List<string>();
            Func<double, double?> ida = Mapeamento(srcAl, dstAl, _modo, _difEstaca);
            Func<double, double?> volta = MapeamentoInverso(srcAl, dstAl, _modo, _difEstaca);
            List<TargetPvi> destino = Transferir(src, origem, dstAl, ida, volta, _difElevacao, avisos, out bool invertido);
            if (destino.Count < 2)
            {
                ed.WriteMessage("\nO perfil nao cai dentro do alinhamento de destino com essa correspondencia de estacas. Tente outro modo (Estaca/Proporcional).");
                return;
            }

            AcadDb.ObjectId labelId = EscolherLabelSet(tr);
            AcadDb.ObjectId newId = CivilDb.Profile.CreateByLayout(nome, dstAlId, src.LayerId, src.StyleId, labelId);
            CivilDb.Profile dst = (CivilDb.Profile)tr.GetObject(newId, AcadDb.OpenMode.ForWrite);

            foreach (TargetPvi p in destino)
                dst.PVIs.AddPVI(p.T, p.Z);

            int curvas = 0, curvasFalhas = 0;
            foreach (TargetPvi p in destino.Where(p => p.Kind != CurveKind.None))
            {
                try
                {
                    CivilDb.ProfilePVI pvi = dst.PVIs.GetPVIAt(p.T, p.Z);
                    switch (p.Kind)
                    {
                        case CurveKind.Sym:
                            dst.Entities.AddFreeSymmetricParabolaByPVIAndCurveLength(pvi, p.L1 + p.L2);
                            break;
                        case CurveKind.Asym:
                            dst.Entities.AddFreeAsymmetricParabolaByPVIAndLengths(pvi, p.L1, p.L2);
                            break;
                        case CurveKind.Circ:
                            if (p.Radius > 0)
                                dst.Entities.AddFreeCircularCurveByPVIAndRadius(pvi, p.Radius);
                            else
                                dst.Entities.AddFreeCircularCurveByPVIAndLength(pvi, p.L1 + p.L2);
                            break;
                    }
                    curvas++;
                }
                catch (System.Exception ex)
                {
                    curvasFalhas++;
                    avisos.Add($"Curva no PVI da estaca {Est(p.T)} nao coube ({ex.Message}); ficou PVI simples.");
                }
            }

            tr.Commit();

            int curvasOrigem = origem.Count(p => p.Kind != CurveKind.None);
            string resumo =
                $"Perfil \"{nome}\" criado em \"{dstAl.Name}\" ({_modo.ToLowerInvariant()}): {destino.Count} PVIs, {curvas} de {curvasOrigem} curvas verticais, " +
                $"estacas {Est(destino[0].T)} a {Est(destino[^1].T)}" +
                (Math.Abs(_difElevacao) > 1e-9 ? $", elevacao {(_difElevacao > 0 ? "+" : "")}{_difElevacao:0.###} m" : "") +
                (invertido ? ", sentido invertido em relacao a origem" : "") + ".";
            ed.WriteMessage("\n" + resumo);
            foreach (string a in avisos)
                ed.WriteMessage("\n  " + a);
            ed.WriteMessage("\nE um perfil de layout comum: edite com as ferramentas de perfil do Civil. U desfaz.");
            PluginLog.Info(Modulo, resumo + (avisos.Count > 0 ? " Avisos: " + string.Join(" | ", avisos) : ""));
        }
        catch (System.Exception ex)
        {
            ed.WriteMessage($"\nNao foi possivel copiar o perfil: {ex.Message}");
            PluginLog.Erro(Modulo, "Falha ao copiar perfil", ex);
        }
    }

    // ------------------------------------------------------------------
    // Selecao
    // ------------------------------------------------------------------

    private static AcadDb.ObjectId PedirPerfilOrigem(Editor ed, AcadDb.Database db)
    {
        var peo = new PromptEntityOptions("\nSelecione o perfil de origem (ou a vista de perfil / o alinhamento): ");
        peo.SetRejectMessage("\nSelecione um perfil, uma vista de perfil ou um alinhamento.");
        peo.AddAllowedClass(typeof(CivilDb.Profile), false);
        peo.AddAllowedClass(typeof(CivilDb.ProfileView), false);
        peo.AddAllowedClass(typeof(CivilDb.Alignment), false);
        PromptEntityResult r = ed.GetEntity(peo);
        if (r.Status != PromptStatus.OK)
            return AcadDb.ObjectId.Null;

        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        AcadDb.DBObject obj = tr.GetObject(r.ObjectId, AcadDb.OpenMode.ForRead);
        if (obj is CivilDb.Profile)
            return r.ObjectId;

        AcadDb.ObjectId alId = obj switch
        {
            CivilDb.ProfileView pv => pv.AlignmentId,
            CivilDb.Alignment => r.ObjectId,
            _ => AcadDb.ObjectId.Null
        };
        if (alId.IsNull)
            return AcadDb.ObjectId.Null;

        CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(alId, AcadDb.OpenMode.ForRead);
        var perfis = new List<(AcadDb.ObjectId Id, string Nome, string Tipo)>();
        foreach (AcadDb.ObjectId id in al.GetProfileIds())
        {
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Profile p)
                perfis.Add((id, p.Name, TipoPerfil(p)));
        }

        if (perfis.Count == 0)
        {
            ed.WriteMessage($"\nO alinhamento \"{al.Name}\" nao tem perfis.");
            return AcadDb.ObjectId.Null;
        }
        if (perfis.Count == 1)
            return perfis[0].Id;

        ed.WriteMessage($"\nPerfis de \"{al.Name}\":");
        for (int i = 0; i < perfis.Count; i++)
            ed.WriteMessage($"\n  {i + 1}. {perfis[i].Nome} ({perfis[i].Tipo})");
        int padrao = Math.Max(0, perfis.FindIndex(p => p.Tipo == "layout")) + 1;
        var pio = new PromptIntegerOptions($"\nNumero do perfil de origem <{padrao}>: ")
        { AllowNone = true, LowerLimit = 1, UpperLimit = perfis.Count, DefaultValue = padrao, UseDefaultValue = true };
        PromptIntegerResult ri = ed.GetInteger(pio);
        if (ri.Status == PromptStatus.None)
            return perfis[padrao - 1].Id;
        return ri.Status == PromptStatus.OK ? perfis[ri.Value - 1].Id : AcadDb.ObjectId.Null;
    }

    private static AcadDb.ObjectId PedirAlinhamentoDestino(Editor ed, AcadDb.Database db)
    {
        var peo = new PromptEntityOptions("\nSelecione o alinhamento de destino (ou uma vista de perfil dele): ");
        peo.SetRejectMessage("\nSelecione um alinhamento ou uma vista de perfil.");
        peo.AddAllowedClass(typeof(CivilDb.Alignment), false);
        peo.AddAllowedClass(typeof(CivilDb.ProfileView), false);
        PromptEntityResult r = ed.GetEntity(peo);
        if (r.Status != PromptStatus.OK)
            return AcadDb.ObjectId.Null;

        using AcadDb.Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
        return tr.GetObject(r.ObjectId, AcadDb.OpenMode.ForRead) is CivilDb.ProfileView pv ? pv.AlignmentId : r.ObjectId;
    }

    private static string TipoPerfil(CivilDb.Profile p)
    {
        try
        {
            return p.ProfileType switch
            {
                CivilDb.ProfileType.FG => "layout",
                CivilDb.ProfileType.EG => "superficie",
                CivilDb.ProfileType.Superimposed => "sobreposto",
                CivilDb.ProfileType.OffsetProfile => "offset",
                CivilDb.ProfileType.CorridorFeature => "corredor",
                CivilDb.ProfileType.CurbReturnProfile => "esquina",
                CivilDb.ProfileType.File => "arquivo",
                _ => p.ProfileType.ToString()
            };
        }
        catch
        {
            return "?";
        }
    }

    // ------------------------------------------------------------------
    // Leitura da origem
    // ------------------------------------------------------------------

    private static List<SourcePvi> LerPvis(CivilDb.Profile src)
    {
        var lista = new List<SourcePvi>();
        try
        {
            foreach (CivilDb.ProfilePVI pvi in src.PVIs)
                lista.Add(new SourcePvi { S = pvi.RawStation, Z = pvi.Elevation });
        }
        catch
        {
            lista.Clear();
        }

        // Perfis sem PVIs (superficie, alguns sobrepostos): pontas das entidades.
        var curvas = new List<SourcePvi>();
        var pontas = new List<SourcePvi>();
        foreach (CivilDb.ProfileEntity e in src.Entities)
        {
            pontas.Add(new SourcePvi { S = e.StartStation, Z = e.StartElevation });
            pontas.Add(new SourcePvi { S = e.EndStation, Z = e.EndElevation });
            switch (e)
            {
                case CivilDb.ProfileParabolaSymmetric ps:
                    curvas.Add(new SourcePvi { S = ps.PVIStation, Z = ps.PVIElevation, Kind = CurveKind.Sym, L1 = e.Length / 2, L2 = e.Length / 2 });
                    break;
                case CivilDb.ProfileParabolaAsymmetric pa:
                    curvas.Add(new SourcePvi { S = pa.PVIStation, Z = pa.PVIElevation, Kind = CurveKind.Asym, L1 = pa.AsymmetricLength1, L2 = pa.AsymmetricLength2 });
                    break;
                case CivilDb.ProfileCircular pc:
                    curvas.Add(new SourcePvi { S = pc.PVIStation, Z = pc.PVIElevation, Kind = CurveKind.Circ, L1 = e.Length / 2, L2 = e.Length / 2, Radius = pc.Radius });
                    break;
            }
        }

        if (lista.Count < 2)
        {
            // Pontas de curva nao sao PVIs: tira as que caem dentro de uma curva e poe o PVI dela.
            lista = pontas.Where(p => !curvas.Any(c => p.S > c.S - c.L1 - Tol && p.S < c.S + c.L2 + Tol)).ToList();
            lista.AddRange(curvas.Select(c => new SourcePvi { S = c.S, Z = c.Z }));
        }

        lista = lista.OrderBy(p => p.S).ToList();
        var unicos = new List<SourcePvi>();
        foreach (SourcePvi p in lista)
        {
            if (unicos.Count == 0 || Math.Abs(unicos[^1].S - p.S) > 1e-3)
                unicos.Add(p);
        }

        foreach (SourcePvi c in curvas)
        {
            SourcePvi? alvo = unicos.FirstOrDefault(p => Math.Abs(p.S - c.S) < 1e-3);
            if (alvo is null)
                continue;
            alvo.Kind = c.Kind;
            alvo.L1 = c.L1;
            alvo.L2 = c.L2;
            alvo.Radius = c.Radius;
        }

        if (unicos.Count > 0)
        {
            unicos[0].Kind = CurveKind.None;
            unicos[^1].Kind = CurveKind.None;
        }
        return unicos;
    }

    // ------------------------------------------------------------------
    // Correspondencia de estacas
    // ------------------------------------------------------------------

    private static Func<double, double?> Mapeamento(CivilDb.Alignment srcAl, CivilDb.Alignment dstAl, string modo, double dif)
    {
        double s0 = srcAl.StartingStation, s1 = srcAl.EndingStation;
        double t0 = dstAl.StartingStation, t1 = dstAl.EndingStation;
        return modo switch
        {
            "Estaca" => s => s + dif,
            "Proporcional" => s => s1 - s0 < Tol ? null : t0 + (s - s0) * (t1 - t0) / (s1 - s0),
            _ => s => Projetar(srcAl, dstAl, s),
        };
    }

    private static Func<double, double?> MapeamentoInverso(CivilDb.Alignment srcAl, CivilDb.Alignment dstAl, string modo, double dif)
    {
        double s0 = srcAl.StartingStation, s1 = srcAl.EndingStation;
        double t0 = dstAl.StartingStation, t1 = dstAl.EndingStation;
        return modo switch
        {
            "Estaca" => t => t - dif,
            "Proporcional" => t => t1 - t0 < Tol ? null : s0 + (t - t0) * (s1 - s0) / (t1 - t0),
            _ => t => Projetar(dstAl, srcAl, t),
        };
    }

    /// <summary>Estaca do alinhamento "para" no ponto (em planta) da estaca s do alinhamento "de".</summary>
    private static double? Projetar(CivilDb.Alignment de, CivilDb.Alignment para, double s)
    {
        try
        {
            if (s < de.StartingStation - Tol || s > de.EndingStation + Tol)
                return null;
            double e = 0, n = 0;
            de.PointLocation(Math.Min(Math.Max(s, de.StartingStation), de.EndingStation), 0.0, ref e, ref n);
            double t = 0, off = 0;
            para.StationOffset(e, n, ref t, ref off);
            return t;
        }
        catch
        {
            return null;
        }
    }

    private static List<TargetPvi> Transferir(CivilDb.Profile src, List<SourcePvi> origem, CivilDb.Alignment dstAl,
        Func<double, double?> ida, Func<double, double?> volta, double dz, List<string> avisos, out bool invertido)
    {
        double tIni = dstAl.StartingStation, tFim = dstAl.EndingStation;
        double sIni = origem[0].S, sFim = origem[^1].S;

        var mapeados = new List<(SourcePvi P, double T)>();
        foreach (SourcePvi p in origem)
        {
            double? t = ida(p.S);
            if (t.HasValue)
                mapeados.Add((p, t.Value));
        }

        invertido = mapeados.Count >= 2 && mapeados[^1].T < mapeados[0].T;

        var saida = new List<TargetPvi>();
        int fora = 0;
        foreach ((SourcePvi p, double t) in mapeados)
        {
            if (t < tIni - Tol || t > tFim + Tol)
            {
                fora++;
                continue;
            }

            var q = new TargetPvi { T = Math.Min(Math.Max(t, tIni), tFim), Z = p.Z + dz, Kind = p.Kind };
            if (p.Kind != CurveKind.None)
            {
                // Comprimento da curva medido no destino (projecao/proporcional mudam a escala).
                double esc1 = Escala(ida, p.S, -p.L1, t), esc2 = Escala(ida, p.S, p.L2, t);
                double l1 = p.L1 * esc1, l2 = p.L2 * esc2;
                if (invertido)
                    (l1, l2) = (l2, l1);
                q.L1 = l1;
                q.L2 = l2;
                q.Radius = Math.Abs(esc1 - 1) < 1e-3 && Math.Abs(esc2 - 1) < 1e-3 ? p.Radius : 0;
            }
            saida.Add(q);
        }
        fora += origem.Count - mapeados.Count;

        saida = saida.OrderBy(p => p.T).ToList();

        // Bordas: se a origem passa do alinhamento de destino, PVI no limite com a elevacao da origem.
        if (fora > 0)
        {
            foreach (double tb in new[] { tIni, tFim })
            {
                if (saida.Any(p => Math.Abs(p.T - tb) < 1e-3))
                    continue;
                double? sb = volta(tb);
                if (!sb.HasValue || sb.Value < Math.Min(sIni, sFim) - Tol || sb.Value > Math.Max(sIni, sFim) + Tol)
                    continue;
                double z;
                try
                {
                    z = src.ElevationAt(sb.Value);
                }
                catch
                {
                    continue;
                }
                saida.Add(new TargetPvi { T = tb, Z = z + dz, Border = true });
            }
            saida = saida.OrderBy(p => p.T).ToList();
            avisos.Add($"{fora} PVI(s) da origem ficaram fora do alinhamento de destino; o perfil foi cortado no limite.");
        }

        // Tira duplicados (1 mm) e confere se as curvas cabem entre os vizinhos.
        var limpos = new List<TargetPvi>();
        foreach (TargetPvi p in saida)
        {
            if (limpos.Count > 0 && Math.Abs(limpos[^1].T - p.T) < 1e-3)
                continue;
            limpos.Add(p);
        }

        if (limpos.Count > 0)
        {
            Simples(limpos[0], avisos, "inicio");
            Simples(limpos[^1], avisos, "fim");
        }

        for (int i = 1; i < limpos.Count - 1; i++)
        {
            TargetPvi p = limpos[i];
            if (p.Kind == CurveKind.None)
                continue;
            bool bordaPerto = (limpos[i - 1].Border && p.T - p.L1 < limpos[i - 1].T + Tol)
                              || (limpos[i + 1].Border && p.T + p.L2 > limpos[i + 1].T - Tol);
            if (bordaPerto)
            {
                avisos.Add($"Curva no PVI da estaca {Est(p.T)} foi cortada pelo limite do alinhamento; ficou PVI simples.");
                p.Kind = CurveKind.None;
            }
        }
        return limpos;
    }

    private static void Simples(TargetPvi p, List<string> avisos, string onde)
    {
        if (p.Kind == CurveKind.None)
            return;
        avisos.Add($"Curva no PVI da estaca {Est(p.T)} ficou no {onde} do perfil copiado; ficou PVI simples.");
        p.Kind = CurveKind.None;
    }

    /// <summary>Quanto um trecho de comprimento d (a partir de s) mede no destino; 1 se nao der para medir.</summary>
    private static double Escala(Func<double, double?> ida, double s, double d, double t)
    {
        if (Math.Abs(d) < Tol)
            return 1.0;
        double? t2 = ida(s + d);
        if (!t2.HasValue)
            return 1.0;
        double e = Math.Abs(t2.Value - t) / Math.Abs(d);
        return e > 0.05 && e < 20 ? e : 1.0;
    }

    // ------------------------------------------------------------------
    // Auxiliares
    // ------------------------------------------------------------------

    private static AcadDb.ObjectId EscolherLabelSet(AcadDb.Transaction tr)
    {
        CivilDocument cdoc = CivilApplication.ActiveDocument;
        var sets = cdoc.Styles.LabelSetStyles.ProfileLabelSetStyles;
        AcadDb.ObjectId primeiro = AcadDb.ObjectId.Null;
        foreach (string preferido in new[] { "Complete Label Set", "Standard", "Completo", "Padrao" })
        {
            foreach (AcadDb.ObjectId id in sets)
            {
                if (primeiro.IsNull)
                    primeiro = id;
                if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is Autodesk.Civil.DatabaseServices.Styles.StyleBase st
                    && string.Equals(st.Name, preferido, StringComparison.OrdinalIgnoreCase))
                    return id;
            }
        }
        return primeiro;
    }

    private static bool Existe(AcadDb.Transaction tr, CivilDb.Alignment al, string nome)
    {
        foreach (AcadDb.ObjectId id in al.GetProfileIds())
        {
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead) is CivilDb.Profile p && string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string Unico(AcadDb.Transaction tr, CivilDb.Alignment al, string nome)
    {
        if (!Existe(tr, al, nome))
            return nome;
        for (int i = 2; ; i++)
        {
            string n = $"{nome} ({i})";
            if (!Existe(tr, al, n))
                return n;
        }
    }

    private static string Est(double s) => s.ToString("0.000", CultureInfo.InvariantCulture);
}
