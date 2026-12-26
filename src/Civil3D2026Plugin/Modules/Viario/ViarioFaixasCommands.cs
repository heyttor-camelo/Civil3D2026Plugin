using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>C3DVIARIOFAIXAS: escolhe a via no desenho, monta a secao faixa a faixa na janela e refaz a rede.</summary>
internal static class ViarioFaixasCommands
{
    public static void Command(Document doc)
    {
        Editor ed = doc.Editor;
        AcadDb.Database db = doc.Database;
        List<RoadSection> sections = ViarioStore.LoadSections(db);
        ViarioStore.Settings settings = ViarioStore.LoadSettings(db);
        RoadSection corrente = sections.FirstOrDefault(s => s.Id == settings.CurrentSectionId) ?? sections[0];
        List<AxisInput> axes = ViarioSync.CurrentAxesOnly(db);

        AxisInput? eixo = null;
        while (axes.Count > 0 && eixo is null)
        {
            PromptPointOptions options = new("\nClique na via ou [Corrente] <secao corrente: " + corrente.Name + ">: ")
            {
                AllowNone = true,
                AppendKeywordsToMessage = false
            };
            options.Keywords.Add("Corrente");
            PromptPointResult r = SemOsnap.GetPoint(ed, options);
            if (r.Status is PromptStatus.None or PromptStatus.Keyword)
                break;
            if (r.Status != PromptStatus.OK)
                return;

            Point3d w = r.Value.TransformBy(ed.CurrentUserCoordinateSystem);
            eixo = ViarioCorte.NoPonto(axes, new V2(w.X, w.Y), null)?.Eixo;
            if (eixo is null)
                ed.WriteMessage("\n  Nenhuma via da rede nesse ponto.");
        }

        RoadSection secao = eixo is null ? corrente : sections.FirstOrDefault(s => s.Id == eixo.Section.Id) ?? eixo.Section;
        if (Perguntar(db, secao, eixo, axes, sections) is not { } resultado)
            return;

        ed.WriteMessage("\n  " + Gravar(db, resultado, eixo, sections));
        ViarioSync.Regenerate(doc, quiet: false);
    }

    /// <summary>
    /// Janela de faixas da secao (null = cancelada). Com a via escolhida e a secao usada por outras, a
    /// janela oferece mudar so ela.
    /// </summary>
    public static ViarioFaixasJanela.Resultado? Perguntar(
        AcadDb.Database db, RoadSection secao, AxisInput? eixo, IReadOnlyList<AxisInput> axes, IReadOnlyList<RoadSection> sections)
    {
        int usos = axes.Count(a => a.Section.Id == secao.Id);
        string? soEste = eixo is null ? null : NomeSoEste(db, secao, eixo, sections);
        (WF.Form janela, Func<ViarioFaixasJanela.Resultado?> resultado) = ViarioFaixasJanela.Criar(secao, usos, soEste);
        using (janela)
            return AcApp.ShowModalDialog(janela) == WF.DialogResult.OK ? resultado() : null;
    }

    /// <summary>Nome livre para a secao de uma via so: "Coletora (RUA 01)" ou "Coletora (2)".</summary>
    private static string NomeSoEste(AcadDb.Database db, RoadSection secao, AxisInput eixo, IReadOnlyList<RoadSection> sections)
    {
        bool Livre(string nome) => sections.All(s => !s.Name.Equals(nome, StringComparison.OrdinalIgnoreCase));
        if (ViarioSync.AxisNames(db, new[] { eixo.Key }).TryGetValue(eixo.Key, out string? via) && Livre($"{secao.Name} ({via})"))
            return $"{secao.Name} ({via})";
        int n = 2;
        while (!Livre($"{secao.Name} ({n.ToString(CultureInfo.InvariantCulture)})"))
            n++;
        return $"{secao.Name} ({n.ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>Grava a secao (nova, quando vale so para a via) e devolve o que foi feito.</summary>
    public static string Gravar(AcadDb.Database db, ViarioFaixasJanela.Resultado resultado, AxisInput? eixo, IReadOnlyList<RoadSection> sections)
    {
        RoadSection s = resultado.Secao;
        bool nova = resultado.SoEsteEixo && eixo is not null;
        if (nova)
            s.Id = ViarioStore.NextSectionId(sections);

        using AcadDb.Transaction tr = db.TransactionManager.StartTransaction();
        ViarioStore.EnsureRegApp(tr, db);
        foreach (RoadSection outra in sections.Where(o => o.Id != s.Id))
            ViarioStore.SaveSection(tr, db, outra);
        ViarioStore.SaveSection(tr, db, s);
        if (nova && Entidade(tr, db, eixo!.Key) is AcadDb.Entity e)
            ViarioStore.UpdateAxis(e, sectionId: s.Id);
        tr.Commit();
        return (nova ? "Secao criada para esta via: " : "Secao gravada: ") + s.Name + " (" + s.FaixasTexto() + ").";
    }

    private static AcadDb.Entity? Entidade(AcadDb.Transaction tr, AcadDb.Database db, string key)
    {
        if (!long.TryParse(key, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long handle) ||
            !db.TryGetObjectId(new AcadDb.Handle(handle), out AcadDb.ObjectId id) || id.IsErased)
        {
            return null;
        }

        return tr.GetObject(id, AcadDb.OpenMode.ForWrite, false) as AcadDb.Entity;
    }
}
