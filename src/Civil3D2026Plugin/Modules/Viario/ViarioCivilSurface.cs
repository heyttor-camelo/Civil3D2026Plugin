using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Geometry;
using Autodesk.Civil;
using Autodesk.Civil.ApplicationServices;
using Civil3D2026Plugin.Infrastructure;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Surface da rede no Civil (TinSurface), com os pontos, as breaklines e os contornos da mesma malha da vista 3D. O
/// plugin so troca as operacoes dele, sempre as primeiras da Definition: o que o usuario fizer por cima (Raise, Swap
/// Edge, Paste...) continua la quando a rede muda.
/// </summary>
internal static class ViarioCivilSurface
{
    public const string KindSurface = "SUPERFICIE";
    public const string LayerSurface = "VIARIO-C3D-SURFACE";
    public const string NomePadrao = "VIARIO - Projeto";

    /// <summary>Nomes das nossas operacoes. O apoio so existe enquanto as outras sao trocadas.</summary>
    private const string Pontos = "VIARIO - pontos e breaklines", Contorno = "VIARIO - contorno", Apoio = "VIARIO - apoio provisorio";

    /// <summary>
    /// Se e a Surface da rede. Uma copia dela leva a mesma marca com o handle da original: essa e do usuario, e o
    /// plugin nao mexe nela.
    /// </summary>
    public static bool EhDaRede(AcadDb.DBObject obj) =>
        obj is CivilDb.TinSurface && ViarioStore.ReadValues(obj) is { Count: >= 4 } v &&
        v[0] == ViarioCivil.Tag && v[1] == KindSurface && v[2] == obj.Handle.ToString();

    /// <summary>Operacao lancada pelo plugin (as outras sao do usuario).</summary>
    public static bool Nossa(CivilDb.SurfaceOperation op) =>
        (op is CivilDb.SurfaceOperationAddDrawingObject d && (d.Description == Pontos || d.Description == Apoio)) ||
        (op is CivilDb.SurfaceOperationAddBoundary b && b.Name.StartsWith(Contorno, StringComparison.Ordinal));

    /// <summary>A Surface da rede neste desenho (nulo = nao gravada).</summary>
    public static AcadDb.ObjectId Achar(AcadDb.Database db)
    {
        try
        {
            using LeituraCurta leitura = new(db);
            foreach (AcadDb.ObjectId id in CivilDocument.GetCivilDocument(db).GetSurfaceIds())
            {
                if (!id.IsNull && !id.IsErased && leitura.Tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.TinSurface s && EhDaRede(s))
                    return id;
            }
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag("Viario", "Surface da rede: " + ex.Message);
        }

        return AcadDb.ObjectId.Null;
    }

    /// <summary>Cria a Surface ou troca o conteudo da que existe. Sem mudanca na malha, nao mexe nela (a nao ser com refazer).</summary>
    public static AcadDb.ObjectId Gravar(AcadDb.Transaction tr, AcadDb.Database db, AcadDb.ObjectId id, SuperficieDaRede rede, bool refazer, ViarioCivilRelevo.Report r)
    {
        string marca = rede.Marca();
        CivilDb.TinSurface s;
        if (id.IsNull || id.IsErased)
        {
            CivilDocument cdoc = CivilDocument.GetCivilDocument(db);
            ViarioStore.EnsureRegApp(tr, db);
            ViarioStore.EnsureLayer(tr, db, LayerSurface, 8);
            id = CivilDb.TinSurface.Create(db, NomeLivre(tr, cdoc));
            s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite);
            s.Layer = LayerSurface;
            s.Description = "Elevacoes da rede viaria. Acompanha a rede (C3DVIARIOCIVIL > Surface).";
            if (Estilo(tr, cdoc) is { IsNull: false } estilo)
                s.StyleId = estilo;
            r.Criada = true;
        }
        else
        {
            s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForRead);
            r.Nome = s.Name;
            if (!refazer && ViarioStore.ReadValues(s) is { Count: >= 4 } v && v[3] == marca)
                return id;
            if (s.Lock)
            {
                r.Parada = true;
                r.Mensagens.Add($"Surface \"{s.Name}\" esta com Lock: nao atualizada.");
                return id;
            }

            // Tambem com a layer travada.
            s = (CivilDb.TinSurface)tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true);
            r.Atualizada = true;
        }

        if (!Lancar(s, rede))
            r.Mensagens.Add($"Surface \"{s.Name}\": o Civil montou uma malha diferente da vista 3D; confira os contornos dela.");
        ViarioStore.SetTag(s, ViarioCivil.Tag, KindSurface, s.Handle.ToString(), marca);
        (r.Nome, r.Pontos, r.Triangulos) = (s.Name, rede.Pontos.Count, rede.Triangulos.Count);
        return id;
    }

    // ------------------------------------------------------------------
    // Operacoes
    // ------------------------------------------------------------------

    /// <summary>
    /// Troca as nossas operacoes. O Civil recorta a Surface a cada contorno lancado, e em rede grande isso custa muito
    /// mais do que os pontos: por isso os contornos entram antes, sobre um apoio provisorio (um triangulo pequeno
    /// dentro de cada um), e os pontos por ultimo, passando para a frente deles antes de o apoio sair.
    ///
    /// Em nenhum passo, nem na volta do U, um contorno fica numa Surface sem triangulo dentro dele: o Civil registraria
    /// "No triangles are enclosed by boundary" no Event Viewer e abriria o Panorama por cima do desenho a cada mudanca
    /// da rede. Vale para a ordem de tudo aqui: contorno so entra depois do que ele cerca e so sai antes.
    ///
    /// Se esse caminho falhar, vai pelo direto. Devolve se ela saiu como a malha.
    /// </summary>
    private static bool Lancar(CivilDb.TinSurface s, SuperficieDaRede rede)
    {
        List<(V2 P, double Z)[]>? sementes = rede.Sementes();
        if (sementes is null)
            PluginLog.Diag("Viario", "Surface da rede: um contorno nao tem lugar para o apoio; vai pelo caminho direto.");
        foreach (bool comApoio in new[] { true, false })
        {
            if (comApoio && sementes is null)
                continue;
            Tirar(s);
            List<Guid> doUsuario = Enumerable.Range(0, s.Operations.Count).Select(i => s.Operations[i].Guid).ToList();
            try
            {
                if (comApoio)
                {
                    Guid apoio = LancarApoio(s, sementes!);
                    LancarContornos(s, rede);
                    s.Operations[LancarPontos(s, rede)].MoveToTop();
                    s.Operations.Remove(apoio);
                }
                else
                {
                    LancarPontos(s, rede);
                    LancarContornos(s, rede);
                }

                // O que e do usuario fica depois das nossas, na ordem em que estava.
                foreach (Guid op in doUsuario)
                    s.Operations[op].MoveToBottom();
                if (s.HasSnapshot)
                    s.RebuildSnapshot();
                s.Rebuild();
                if (doUsuario.Count > 0)
                    return true;

                int n = s.GetTinProperties().NumberOfTriangles;
                if (n != rede.Triangulos.Count)
                    PluginLog.Diag("Viario", $"Surface da rede: {n} triangulos no Civil, {rede.Triangulos.Count} na malha{(comApoio ? "" : " (caminho direto)")}.");
                if (Math.Abs(n - rede.Triangulos.Count) <= rede.Triangulos.Count / 20)
                    return true;
            }
            catch (System.Exception ex) when (comApoio)
            {
                // O que ficou pela metade sai na volta seguinte (Tirar), os contornos antes do apoio.
                PluginLog.Aviso("Viario", "Surface da rede, caminho rapido: " + ex.Message);
            }
        }

        return false;
    }

    /// <summary>
    /// Tira as nossas operacoes, da ultima para a primeira (os contornos antes dos pontos que eles cercam), e deixa a
    /// Surface so com o que e do usuario.
    /// </summary>
    private static void Tirar(CivilDb.TinSurface s)
    {
        bool tirou = false;
        for (int i = s.Operations.Count - 1; i >= 0; i--)
        {
            if (Nossa(s.Operations[i]))
            {
                s.Operations.RemoveAt(i);
                tirou = true;
            }
        }

        if (tirou)
            s.Rebuild();
    }

    /// <summary>O apoio provisorio dos contornos: os tres cantos e os tres lados da semente de cada um.</summary>
    private static Guid LancarApoio(CivilDb.TinSurface s, List<(V2 P, double Z)[]> sementes)
    {
        Point3dCollection pontos = new();
        List<KeyValuePair<int, int>> lados = new();
        foreach ((V2 P, double Z)[] semente in sementes)
        {
            int i = pontos.Count;
            foreach ((V2 p, double z) in semente)
                pontos.Add(new Point3d(p.X, p.Y, z));
            lados.Add(new KeyValuePair<int, int>(i, i + 1));
            lados.Add(new KeyValuePair<int, int>(i + 1, i + 2));
            lados.Add(new KeyValuePair<int, int>(i + 2, i));
        }

        return s.DrawingObjectsDefinition.AddFrom3DFaces(pontos, lados, Apoio).Guid;
    }

    private static Guid LancarPontos(CivilDb.TinSurface s, SuperficieDaRede rede)
    {
        Point3dCollection pontos = new();
        foreach ((V2 p, double z) in rede.Pontos)
            pontos.Add(new Point3d(p.X, p.Y, z));
        return s.DrawingObjectsDefinition.AddFrom3DFaces(pontos, rede.Breaklines.Select(b => new KeyValuePair<int, int>(b.A, b.B)).ToList(), Pontos).Guid;
    }

    /// <summary>A borda de fora da maior parte da rede e a Outer; outra so apagaria a primeira, e as partes soltas entram como Show.</summary>
    private static List<Guid> LancarContornos(CivilDb.TinSurface s, SuperficieDaRede rede)
    {
        List<Guid> operacoes = new();
        foreach (ContornoDaRede c in rede.Contornos)
        {
            Point2dCollection pontos = new();
            foreach (V2 p in c.Pontos.Append(c.Pontos[0]))
                pontos.Add(new Point2d(p.X, p.Y));
            CivilDb.SurfaceOperationAddBoundary op = s.BoundariesDefinition.AddBoundaries(pontos, 1.0,
                c.Furo ? SurfaceBoundaryType.Hide : operacoes.Count == 0 ? SurfaceBoundaryType.Outer : SurfaceBoundaryType.Show, false);
            op.Name = $"{Contorno} {operacoes.Count + 1}";
            operacoes.Add(op.Guid);
        }

        return operacoes;
    }

    // ------------------------------------------------------------------
    // Nome e estilo
    // ------------------------------------------------------------------

    private static string NomeLivre(AcadDb.Transaction tr, CivilDocument cdoc)
    {
        HashSet<string> usados = new(StringComparer.OrdinalIgnoreCase);
        foreach (AcadDb.ObjectId id in cdoc.GetSurfaceIds())
        {
            if (!id.IsErased && tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Surface s)
                usados.Add(s.Name);
        }

        string nome = NomePadrao;
        for (int i = 2; usados.Contains(nome); i++)
            nome = $"{NomePadrao} ({i})";
        return nome;
    }

    /// <summary>Estilo de projeto do template, se houver (senao fica o que o Civil deu).</summary>
    private static AcadDb.ObjectId Estilo(AcadDb.Transaction tr, CivilDocument cdoc)
    {
        List<(AcadDb.ObjectId Id, string Nome)> estilos = new();
        foreach (AcadDb.ObjectId id in cdoc.Styles.SurfaceStyles)
        {
            if (tr.GetObject(id, AcadDb.OpenMode.ForRead, false) is CivilDb.Styles.StyleBase estilo)
                estilos.Add((id, estilo.Name));
        }

        foreach (string termo in new[] { "Design", "Projeto", "Proposed", "Proposto" })
        {
            foreach ((AcadDb.ObjectId id, string nome) in estilos)
            {
                if (nome.Contains(termo, StringComparison.OrdinalIgnoreCase))
                    return id;
            }
        }

        return AcadDb.ObjectId.Null;
    }
}
