using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Civil.ApplicationServices;
using static Civil3D2026Plugin.Modules.Viario.Teste3D;
using static Civil3D2026Plugin.Modules.Viario.TesteSurface;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Teste sem tela dos pontos de alargamento no meio-fio: o C3DVIARIOPONTO com as respostas digitadas, e o que muda nos
/// objetos do Civil (alinhamento do bordo com a linha dos pontos, refeito no mesmo objeto; Profile dele; curb returns;
/// Surface), com Undo e copia para outro desenho. NAO faz parte do plugin (ver README desta pasta).
/// </summary>
public sealed class TestePontos
{
    private static AcadDb.Database Db => Doc.Database;

    /// <summary>Os alinhamentos de bordo no passo anterior.</summary>
    private static Dictionary<string, Bordo> _bordos = new();

    private sealed record Bordo(string Handle, string Perfil, string Metodo, string Resumo);

    // ------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------

    /// <summary>Como o comando faz: pega o meio-fio da rua na estaca e leva o ponto ate a outra, com a largura pedida.</summary>
    internal static void Arrastar(string rua, int lado, double estaca, double paraEstaca, double largura)
    {
        (_, ViarioResult rede) = ViarioSync.Current(Db);
        AxisInput eixo = Rua(rua);
        V2 p = eixo.Path.PointAt(estaca) + (eixo.Path.TangentAt(estaca).Left * rede.Offsets[(eixo.Key, lado, EdgeLevel.FaceMF)](estaca));
        PontoPego pego = ViarioPontos.Pegar(rede, p, 0.3, 1.0) ?? throw new InvalidOperationException($"nada para pegar em {rua}, estaca {estaca}");
        (double u, double w) = ViarioPontos.Medir(pego, ViarioPontos.LugarDe(pego, new PontoBordo(paraEstaca - pego.Ancora, largura, 0)));
        if (!ViarioPontosCommands.Gravar(Doc, eixo.Key, pego.Gravado, ViarioPontos.OuNada(ViarioPontos.Mover(pego, u, w))))
            throw new InvalidOperationException($"nao gravou em {rua}, estaca {estaca}");
    }

    private static void ApagarTodos()
    {
        foreach (ContornoInfo c in ViarioSync.Current(Db).Result.Contornos.ToList())
            ViarioPontosCommands.Gravar(Doc, c.AxisKey, c.Evento, null);
    }

    private static string Pontos(ViarioResult rede) => string.Join(" | ", rede.Contornos.Select(c =>
        $"lado {c.Side}, ancora {T(c.Ancora)}{(c.Evento.Preso ? " preso" : "")}: " +
        string.Join(" ", c.Evento.Pontos.Select(p => $"({(c.Ancora + p.U).ToString("0.00", CultureInfo.InvariantCulture)}; {p.Largura.ToString("0.00", CultureInfo.InvariantCulture)}; R{p.Raio.ToString("0.##", CultureInfo.InvariantCulture)})"))));

    private static Dictionary<string, Bordo> Bordos()
    {
        using AcadDb.Transaction tr = Db.TransactionManager.StartOpenCloseTransaction();
        ILookup<AcadDb.ObjectId, CivilDb.Profile> perfis = Perfis(tr).Where(x => x.Papel == ViarioCivilProfiles.RolePavement).ToLookup(x => x.Al.ObjectId, x => x.P);
        Dictionary<string, Bordo> r = new();
        foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(Db).GetAlignmentIds())
        {
            CivilDb.Alignment al = (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            if (ViarioStore.ReadValues(al) is not { Count: >= 9 } v || v[0] != ViarioCivil.Tag || v[1] is not (ViarioCivil.KindEdge or ViarioCivil.KindPav))
                continue;
            CivilDb.Profile? p = perfis[id].FirstOrDefault();
            r[al.Name] = new Bordo(al.Handle.ToString(), p?.Handle.ToString() ?? "", v[8],
                $"{al.AlignmentType}, {al.Entities.Count} entidades, estacas {T(al.StartingStation)} a {T(al.EndingStation)}" + (p is null ? "" : $", profile {p.ProfileType} com {p.PVIs.Count} PVIs"));
        }

        return r;
    }

    /// <summary>O que mudou nos bordos desde a ultima vez: os que continuam no mesmo objeto e os recriados.</summary>
    private static (List<string> Mesmos, List<string> Novos) Mudancas(bool mostrar = true)
    {
        Dictionary<string, Bordo> agora = Bordos();
        List<string> mesmos = new(), novos = new();
        foreach ((string nome, Bordo b) in agora.OrderBy(x => x.Key))
        {
            bool havia = _bordos.TryGetValue(nome, out Bordo? antes), igual = havia && antes == b;
            if (igual)
                continue;
            bool mesmo = havia && antes!.Handle == b.Handle && antes.Perfil == b.Perfil;
            (mesmo ? mesmos : novos).Add(nome);
            if (mostrar)
                Diz($"      {(mesmo ? "mudou " : "novo  ")} {nome} [{b.Metodo}] {b.Resumo}");
        }

        foreach (string nome in _bordos.Keys.Except(agora.Keys))
            Diz($"      saiu   {nome}");
        _bordos = agora;
        return (mesmos, novos);
    }

    /// <summary>Profile do pavimento nos lados com pontos contra a Surface, no pedaco do bordo que a rede desenha.</summary>
    private static void ContraSurface(string nome)
    {
        (_, ViarioResult rede) = ViarioSync.Current(Db);
        double pior = 0;
        string onde = "";
        int pontos = 0;
        NaSurface((tr, s) =>
        {
            foreach ((CivilDb.Alignment al, CivilDb.Profile p, string papel) in Perfis(tr))
            {
                if (papel != ViarioCivilProfiles.RolePavement || ViarioStore.ReadValues(al) is not { Count: >= 9 } v || v[8] != "LINHA")
                    continue;
                int lado = -int.Parse(v[3], CultureInfo.InvariantCulture);
                List<Seg> desenhada = rede.Pieces.Where(x => x.AxisKey == v[2] && x.Side == lado && x.Level == EdgeLevel.Pista).SelectMany(x => x.Segs).ToList();
                for (double est = al.StartingStation + 0.1; est < al.EndingStation; est += 0.5)
                {
                    double e = 0, n = 0;
                    al.PointLocation(est, 0, ref e, ref n);
                    if (!desenhada.Any(g => g.Closest(new V2(e, n)).Dist < 1e-3))
                        continue;
                    pontos++;
                    double d = Math.Abs(p.ElevationAt(est) - s.FindElevationAtXY(e, n));
                    if (d > pior)
                        (pior, onde) = (d, $"{al.Name} na estaca {T(est)}");
                }
            }

            return 0;
        });
        Passo(nome + ": Profile do pavimento na elevacao da Surface", pontos > 0 && pior < 0.01, $"{pontos} pontos, maior diferenca {T(pior)} m, {onde}");
    }

    private static void Tudo(string nome, bool comPontos = true)
    {
        Diz("      " + Pontos(ViarioSync.Current(Db).Result));
        Conferencia(nome);
        if (comPontos)
            ContraSurface(nome);
    }

    // ------------------------------------------------------------------
    // Comandos
    // ------------------------------------------------------------------

    /// <summary>Depois do ZZV3DMONTAR: alinhamentos, perfis e Surface, sem ponto nenhum.</summary>
    [CommandMethod("ZZV3PPREPARAR")]
    public void Preparar()
    {
        ViarioSync.Initialize();
        Parte("Preparar", () =>
        {
            Em(Db, tr => ViarioStore.SaveCivilProfiles(tr, Db, new ViarioStore.CivilProfiles { Enabled = true, Tied = true, Surface = "TN_TESTE" }));
            Diz("      " + ViarioCivil.Sync(Doc, create: true, religar: true));
            Falou(GravarSurface());
            Tudo("Antes dos pontos", comPontos: false);
            Mudancas();
            Guardar(_volta = "sem pontos");
        });
        Teste3D.Gravar("PONTOS PREPARAR");
    }

    /// <summary>Depois do C3DVIARIOPONTO digitado (ou do U): os pontos que ficaram, e se tudo acompanhou.</summary>
    [CommandMethod("ZZV3PVIU", CommandFlags.NoUndoMarker)]
    public void Viu()
    {
        Parte("Viu", () =>
        {
            Tudo("Depois do comando", ViarioSync.Current(Db).Result.Contornos.Count > 0);
            Mudancas();
        });
        Teste3D.Gravar("PONTOS VIU");
    }

    /// <summary>Os pontos com largura que o roteiro espera, como "60 3.50 R1.5" (varios separados por " + "), ou "nada".</summary>
    [CommandMethod("ZZV3PDEVE", CommandFlags.NoUndoMarker)]
    public void Deve()
    {
        string esperado = Doc.Editor.GetString(new PromptStringOptions("\nPontos esperados: ") { AllowSpaces = true }).StringResult.Trim();
        Parte("Deve", () =>
        {
            string ha = string.Join(" + ", ViarioSync.Current(Db).Result.Contornos.SelectMany(c => c.Evento.Pontos.Where(p => p.Largura > 0)
                .Select(p => string.Create(CultureInfo.InvariantCulture, $"{c.Ancora + p.U:0.##} {p.Largura:0.00} R{p.Raio:0.##}"))));
            ha = ha.Length == 0 ? "nada" : ha;
            Passo("Ficou o que foi digitado", ha == esperado, $"{ha} (esperado: {esperado})");
        });
        Teste3D.Gravar("PONTOS DEVE");
    }

    /// <summary>Um ponto e depois outro no mesmo alargamento, na RUA A, longe das intersecoes.</summary>
    [CommandMethod("ZZV3PCRIAR")]
    public void Criar()
    {
        Parte("Primeiro ponto", () =>
        {
            Arrastar("RUA A", 1, 60, 60, 2.2);
            Tudo("Um ponto");
            (_, List<string> novos) = Mudancas();
            Passo("So os dois bordos do lado do ponto foram refeitos", novos.Count == 2, string.Join(", ", novos));
        });
        Parte("Segundo ponto", () =>
        {
            Arrastar("RUA A", 1, 65, 68, 2.2);
            Tudo("Dois pontos");
            (List<string> mesmos, List<string> novos) = Mudancas();
            Passo("Bordos mudaram no mesmo objeto, com o mesmo Profile", mesmos.Count == 2 && novos.Count == 0, string.Join(", ", mesmos.Concat(novos)));
            Guardar(_volta = "pontos");
        });
        Teste3D.Gravar("PONTOS CRIAR");
    }

    /// <summary>Um ponto arrastado, sozinho no comando: o U seguinte tem de voltar tudo (ZZV3SVOLTOU).</summary>
    [CommandMethod("ZZV3PMOVER")]
    public void Mover()
    {
        Parte("Mover", () =>
        {
            Arrastar("RUA A", 1, 60, 55, 3.1);
            Tudo("Ponto arrastado");
            (List<string> mesmos, List<string> novos) = Mudancas();
            Passo("No mesmo objeto", mesmos.Count == 2 && novos.Count == 0, string.Join(", ", mesmos.Concat(novos)));
        });
        Teste3D.Gravar("PONTOS MOVER");
        _bordos = Bordos();
    }

    /// <summary>Sem ponto nenhum, os bordos voltam a ser offset do eixo e tudo fica como antes.</summary>
    [CommandMethod("ZZV3PTIRAR")]
    public void Tirar()
    {
        Parte("Tirar", () =>
        {
            _bordos = Bordos();
            ApagarTodos();
            Tudo("Sem pontos de novo", comPontos: false);
            Mudancas();
            Passo("Nenhum bordo ficou com a linha dos pontos", _bordos.Values.All(b => b.Metodo != "LINHA"));
            string agora = Retrato();
            Passo("Igual ao que era antes dos pontos", agora == Retratos["sem pontos"], $"{agora} / {Retratos["sem pontos"]}");
        });
        Teste3D.Gravar("PONTOS TIRAR");
    }

    /// <summary>So muda o greide da RUA A: o Profile do bordo e a Surface acompanham no fim do comando (ZZV3SSEGUIU).</summary>
    [CommandMethod("ZZV3PGREIDE")]
    public void Greide()
    {
        Retratos["antes"] = T(Elevacao(60, 1));
        EditarGreide("RUA A", (pvis, l) =>
        {
            CivilDb.ProfilePVI p = pvis.AddPVISymParabola(l * 0.2, 0, 30);
            p.Elevation = pvis[0].Elevation + 1.5;
        });
    }

    /// <summary>Alargamento que passa pela esquina, nos dois lados da RUA A e na chegada da RUA C.</summary>
    [CommandMethod("ZZV3PESQUINA")]
    public void Esquina()
    {
        _bordos = Bordos();
        foreach ((string nome, string rua, int lado, double de, double para, double largura) in new[]
                 {
                     ("Perto da esquina com a RUA C", "RUA A", -1, 204.0, 206.0, 2.5), ("Passando pela boca da RUA B", "RUA A", -1, 100.0, 104.0, 1.8),
                     ("Do outro lado, na RUA B", "RUA A", 1, 138.0, 136.0, 2.0), ("Na chegada da RUA C", "RUA C", 1, 20.0, 18.0, 3.0), ("No canto da RUA B", "RUA B", -1, 74.0, 76.0, 2.4)
                 })
        {
            Parte(nome, () =>
            {
                Arrastar(rua, lado, de, para, largura);
                Tudo(nome);
                Mudancas();
            });
        }

        Parte("Raio da esquina com pontos", () =>
        {
            MudarRaio(9.0);
            Tudo("Raio da esquina com pontos");
            Mudancas();
        });
        Teste3D.Gravar("PONTOS ESQUINA");
    }

    /// <summary>Alinhamento da RUA A comecando na estaca 1000: o bordo com pontos continua certo.</summary>
    [CommandMethod("ZZV3PESTACA")]
    public void Estaca()
    {
        Parte("Estaca inicial", () =>
        {
            _bordos = Bordos();
            Em(Db, tr =>
            {
                CivilDb.Alignment al = CivilDocument.GetCivilDocument(Db).GetAlignmentIds().Cast<AcadDb.ObjectId>()
                    .Select(id => (CivilDb.Alignment)tr.GetObject(id, AcadDb.OpenMode.ForRead)).First(a => a.Name == "RUA A");
                al.UpgradeOpen();
                al.ReferencePointStation = 1000.0;
                Diz($"      RUA A: estacas {T(al.StartingStation)} a {T(al.EndingStation)}");
            });
            ViarioSync.Regenerate(Doc, quiet: true, force: true);
            Tudo("Eixo comecando na estaca 1000", comPontos: ViarioSync.Current(Db).Result.Contornos.Count > 0);
            Mudancas();
            Arrastar("RUA A", 1, 80, 84, 1.7);
            Tudo("Outro ponto, com o eixo na estaca 1000");
            Mudancas();
        });
        Teste3D.Gravar("PONTOS ESTACA");
    }

    /// <summary>A rede com pontos copiada para um desenho vazio, como faz o C3DVIARIOCOPIAR.</summary>
    [CommandMethod("ZZV3PCOPIAR")]
    public void Copiar()
    {
        Parte("Copiar", () =>
        {
            (List<AxisInput> eixos, ViarioResult rede) = ViarioSync.Current(Db);
            AcadDb.ObjectIdCollection ids = new();
            Dictionary<AcadDb.ObjectId, string> secaoDe = new();
            foreach (AxisInput e in eixos)
            {
                AcadDb.ObjectId id = Db.GetObjectId(false, new AcadDb.Handle(Convert.ToInt64(e.Key, 16)), 0);
                ids.Add(id);
                secaoDe[id] = e.Section.Id;
            }

            using AcadDb.Database vazio = new(true, true);
            vazio.DisableUndoRecording(false);
            List<string> relatorio = new();
            ViarioTransfer.CopyNetwork(Db, vazio, ids, secaoDe, "vazio.dwg", relatorio);
            (_, ViarioResult la, _) = ViarioSync.ComputeCurrent(vazio);
            Passo("Pontos iguais no outro desenho", la.Contornos.Count == rede.Contornos.Count && Pontos(la) == Pontos(rede), Pontos(la));
        });
        Teste3D.Gravar("PONTOS COPIAR");
    }
}
