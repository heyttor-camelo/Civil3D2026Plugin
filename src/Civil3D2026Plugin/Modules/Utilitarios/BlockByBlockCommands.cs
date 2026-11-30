using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcColor = Autodesk.AutoCAD.Colors.Color;
using SW = System.Windows;
using WC = System.Windows.Controls;

namespace Civil3D2026Plugin.Modules.Utilitarios;

/// <summary>
/// C3DBYBLOCK: converte o conteudo de blocos para ByBlock. Tipico de objetos colados de outro DWG
/// como bloco, com varios blocos dentro de blocos. Mexe na definicao do bloco (todas as insercoes
/// mudam juntas): as propriedades escolhidas (cor, tipo de linha, espessura, transparencia, estilo
/// de plotagem) passam a ByBlock em todos os niveis, a layer de cada objeto fica ou vai para uma
/// layer unica, e os blocos aninhados podem ser explodidos dentro da definicao.
/// </summary>
public sealed class BlockByBlockCommands
{
    private const string Modulo = "C3DBYBLOCK";

    internal enum LayerModo { Manter, Zero, Outra }

    internal sealed class Opcoes
    {
        public bool Cor = true;
        public bool CorMText = true;
        public bool TipoLinha = true;
        public bool Espessura = true;
        public bool Transparencia = true;
        public bool EstiloPlotagem;
        public LayerModo Layer = LayerModo.Manter;
        public string LayerNome = "0";
        public bool Aninhados = true;
        public bool Explodir;
        public bool AtributosInsercoes = true;

        public Opcoes Copia() => (Opcoes)MemberwiseClone();
    }

    private sealed class Contagem
    {
        public int Objetos;
        public int Definicoes;
        public int Explodidos;
        public int NaoExplodidos;
        public int Atributos;
        public int TextosLimpos;
        public int Falhas;
    }

    /// <summary>Ultimas opcoes usadas na sessao.</summary>
    private static Opcoes _ultimas = new();

    // \C1; e \c16711680; dentro do MTEXT (cor escrita no texto).
    private static readonly Regex CorNoTexto = new(@"(?<!\\)\\[Cc]\d+;", RegexOptions.Compiled);

    [CommandMethod(C3DCommands.Utilitarios.ByBlock, CommandFlags.Modal | CommandFlags.UsePickSet)]
    public void Converter()
    {
        Document? doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc is null)
            return;
        Editor ed = doc.Editor;

        ObjectId[] ids;
        PromptSelectionResult implicita = ed.SelectImplied();
        var filtro = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
        if (implicita.Status == PromptStatus.OK)
        {
            ids = implicita.Value.GetObjectIds();
            ed.SetImpliedSelection(Array.Empty<ObjectId>());
        }
        else
        {
            var pso = new PromptSelectionOptions { MessageForAdding = "\nSelecione os blocos: " };
            PromptSelectionResult psr = ed.GetSelection(pso, filtro);
            if (psr.Status != PromptStatus.OK)
                return;
            ids = psr.Value.GetObjectIds();
        }

        try
        {
            Executar(doc, ids);
        }
        catch (System.Exception ex)
        {
            ed.WriteMessage($"\nNao foi possivel converter os blocos: {ex.Message}");
            PluginLog.Erro(Modulo, "Falha no C3DBYBLOCK", ex);
        }
    }

    private static void Executar(Document doc, ObjectId[] ids)
    {
        Editor ed = doc.Editor;
        Database db = doc.Database;

        // 1) Definicoes de bloco das insercoes selecionadas (dinamicos: a definicao e as copias anonimas).
        var topo = new List<ObjectId>();
        var nomes = new List<string>();
        int ignoradas = 0;
        Resumo r1, r2;
        List<string> layers;
        using (Transaction tr = db.TransactionManager.StartOpenCloseTransaction())
        {
            foreach (ObjectId id in ids)
            {
                if (tr.GetObject(id, OpenMode.ForRead) is not BlockReference br)
                    continue;
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (!Editavel(btr))
                {
                    ignoradas++;
                    continue;
                }
                ObjectId principal = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                var bp = (BlockTableRecord)tr.GetObject(principal, OpenMode.ForRead);
                if (!nomes.Contains(bp.Name, StringComparer.OrdinalIgnoreCase))
                    nomes.Add(bp.Name);
                foreach (ObjectId d in DefinicoesDoBloco(tr, principal))
                    if (!topo.Contains(d))
                        topo.Add(d);
                if (!topo.Contains(br.BlockTableRecord))
                    topo.Add(br.BlockTableRecord);
            }

            if (topo.Count == 0)
            {
                ed.WriteMessage(ignoradas > 0
                    ? "\nSo foram selecionados xrefs ou blocos externos; nada a converter."
                    : "\nNenhum bloco selecionado.");
                tr.Commit();
                return;
            }

            r1 = Resumir(tr, topo, aninhados: false);
            r2 = Resumir(tr, topo, aninhados: true);

            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            layers = new List<string>();
            foreach (ObjectId lid in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                if (!l.IsDependent)
                    layers.Add(l.Name);
            }
            layers.Sort(StringComparer.OrdinalIgnoreCase);
            tr.Commit();
        }

        if (ignoradas > 0)
            ed.WriteMessage($"\n{ignoradas} xref(s) ou bloco(s) externo(s) ignorado(s).");

        // 2) Janela de opcoes (com o resumo do que vai mudar).
        bool ctb = db.PlotStyleMode;
        Opcoes? op = Janela(nomes, r1, r2, layers, ctb, _ultimas.Copia());
        if (op is null)
            return;
        if (ctb)
            op.EstiloPlotagem = false;
        _ultimas = op;

        // 3) Aplica numa transacao so (um UNDO desfaz tudo).
        var c = new Contagem();
        using (doc.LockDocument())
        using (Transaction tr = db.TransactionManager.StartTransaction())
        {
            ObjectId layerId = ObjectId.Null;
            if (op.Layer == LayerModo.Zero)
                layerId = db.LayerZero;
            else if (op.Layer == LayerModo.Outra)
                layerId = LayerPorNome(tr, db, op.LayerNome);

            if (op.Explodir)
                foreach (ObjectId d in topo)
                    ExplodirAninhados(tr, db, d, c);

            HashSet<ObjectId> defs = Coletar(tr, topo, op.Aninhados);
            foreach (ObjectId d in defs)
            {
                var btr = (BlockTableRecord)tr.GetObject(d, OpenMode.ForRead);
                c.Definicoes++;
                foreach (ObjectId eid in btr)
                {
                    if (tr.GetObject(eid, OpenMode.ForWrite, false, true) is not Entity e)
                        continue;
                    Aplicar(e, op, layerId, db, c);
                    c.Objetos++;
                    if (e is BlockReference nb)
                        foreach (ObjectId aid in nb.AttributeCollection)
                            AplicarAtributo(tr, aid, op, layerId, db, c);
                }
            }

            // Atributos das insercoes que ja existem no desenho (os de dentro dos blocos ja foram acima).
            if (op.AtributosInsercoes)
            {
                foreach (ObjectId d in defs)
                {
                    var btr = (BlockTableRecord)tr.GetObject(d, OpenMode.ForRead);
                    foreach (ObjectId rid in btr.GetBlockReferenceIds(true, false))
                    {
                        var br = (BlockReference)tr.GetObject(rid, OpenMode.ForRead);
                        if (defs.Contains(br.OwnerId))
                            continue;
                        foreach (ObjectId aid in br.AttributeCollection)
                            AplicarAtributo(tr, aid, op, layerId, db, c);
                    }
                }
            }

            tr.Commit();
        }

        ed.Regen();

        var partes = new List<string> { $"{c.Definicoes} definicao(oes) de bloco", $"{c.Objetos} objeto(s)" };
        if (c.Explodidos > 0)
            partes.Add($"{c.Explodidos} bloco(s) aninhado(s) explodido(s)");
        if (c.Atributos > 0)
            partes.Add($"{c.Atributos} atributo(s)");
        if (c.TextosLimpos > 0)
            partes.Add($"cor tirada de {c.TextosLimpos} MTEXT");
        string resumo = $"C3DBYBLOCK: {string.Join(", ", partes)}. UNDO desfaz.";
        ed.WriteMessage($"\n{resumo}");
        if (c.NaoExplodidos > 0)
            ed.WriteMessage($"\n  {c.NaoExplodidos} bloco(s) aninhado(s) nao explodido(s) (dinamicos ou que o AutoCAD nao explode); foram convertidos como blocos.");
        if (c.Falhas > 0)
            ed.WriteMessage($"\n  {c.Falhas} objeto(s) nao aceitaram alguma propriedade (detalhes no C3DLOG).");
        PluginLog.Info(Modulo, $"{string.Join(", ", nomes)}: {resumo} Layer={op.Layer} {op.LayerNome}; nao explodidos={c.NaoExplodidos}; falhas={c.Falhas}");
    }

    // ---------------------------------------------------------------- coleta

    private static bool Editavel(BlockTableRecord btr) =>
        !btr.IsLayout && !btr.IsFromExternalReference && !btr.IsFromOverlayReference && !btr.IsDependent;

    /// <summary>A definicao e, se for dinamico, as copias anonimas (*U) dela.</summary>
    private static IEnumerable<ObjectId> DefinicoesDoBloco(Transaction tr, ObjectId defId)
    {
        yield return defId;
        var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
        if (!btr.IsDynamicBlock)
            yield break;
        foreach (ObjectId a in btr.GetAnonymousBlockIds())
            if (!a.IsErased)
                yield return a;
    }

    /// <summary>Definicoes a converter: as de topo e, se pedido, todas as aninhadas (em qualquer nivel).</summary>
    private static HashSet<ObjectId> Coletar(Transaction tr, IEnumerable<ObjectId> topo, bool aninhados)
    {
        var defs = new HashSet<ObjectId>();
        var fila = new Queue<ObjectId>(topo);
        while (fila.Count > 0)
        {
            ObjectId d = fila.Dequeue();
            if (!defs.Add(d))
                continue;
            if (!aninhados)
                continue;
            var btr = (BlockTableRecord)tr.GetObject(d, OpenMode.ForRead);
            foreach (ObjectId eid in btr)
            {
                if (tr.GetObject(eid, OpenMode.ForRead) is not BlockReference br)
                    continue;
                var filho = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (!Editavel(filho))
                    continue;
                foreach (ObjectId x in DefinicoesDoBloco(tr, br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord))
                    fila.Enqueue(x);
                fila.Enqueue(br.BlockTableRecord);
            }
        }
        return defs;
    }

    internal sealed record Resumo(int Definicoes, int Objetos, int Insercoes, int Aninhados, int Compartilhados);

    private static Resumo Resumir(Transaction tr, List<ObjectId> topo, bool aninhados)
    {
        HashSet<ObjectId> defs = Coletar(tr, topo, aninhados);
        int objetos = 0, insercoes = 0, aninh = 0, compart = 0;
        foreach (ObjectId d in defs)
        {
            var btr = (BlockTableRecord)tr.GetObject(d, OpenMode.ForRead);
            foreach (ObjectId eid in btr)
            {
                objetos++;
                if (eid.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(BlockReference))))
                    aninh++;
            }
            bool ehTopo = topo.Contains(d);
            foreach (ObjectId rid in btr.GetBlockReferenceIds(true, false))
            {
                var br = (BlockReference)tr.GetObject(rid, OpenMode.ForRead);
                if (ehTopo && !defs.Contains(br.OwnerId))
                    insercoes++;
            }
            // Bloco interno inserido tambem fora dos blocos selecionados: muda la tambem.
            if (!ehTopo && aninhados)
            {
                foreach (ObjectId rid in btr.GetBlockReferenceIds(true, false))
                {
                    var br = (BlockReference)tr.GetObject(rid, OpenMode.ForRead);
                    if (!defs.Contains(br.OwnerId))
                    {
                        compart++;
                        break;
                    }
                }
            }
        }
        return new Resumo(defs.Count, objetos, insercoes, aninh, compart);
    }

    // ---------------------------------------------------------------- aplicacao

    private static void Aplicar(Entity e, Opcoes op, ObjectId layerId, Database db, Contagem c)
    {
        void Tentar(string nome, Action a)
        {
            try
            {
                a();
            }
            catch (System.Exception ex)
            {
                c.Falhas++;
                PluginLog.Aviso(Modulo, $"{e.GetType().Name} {e.Handle}: {nome}: {ex.Message}");
            }
        }

        if (op.Cor)
        {
            Tentar("cor", () => e.Color = AcColor.FromColorMethod(ColorMethod.ByBlock, 0));
            if (op.CorMText && e is MText mt)
            {
                string atual = mt.Contents ?? string.Empty;
                string novo = CorNoTexto.Replace(atual, string.Empty);
                if (!string.Equals(atual, novo, StringComparison.Ordinal))
                {
                    Tentar("cor do texto", () => mt.Contents = novo);
                    c.TextosLimpos++;
                }
            }
        }
        if (op.TipoLinha)
            Tentar("tipo de linha", () => e.LinetypeId = db.ByBlockLinetype);
        if (op.Espessura)
            Tentar("espessura", () => e.LineWeight = LineWeight.ByBlock);
        if (op.Transparencia)
            Tentar("transparencia", () => e.Transparency = new Transparency(TransparencyMethod.ByBlock));
        if (op.EstiloPlotagem)
            Tentar("estilo de plotagem", () => e.PlotStyleName = "ByBlock");
        if (!layerId.IsNull && e.LayerId != layerId)
            Tentar("layer", () => e.LayerId = layerId);
    }

    private static void AplicarAtributo(Transaction tr, ObjectId aid, Opcoes op, ObjectId layerId, Database db, Contagem c)
    {
        if (aid.IsErased || tr.GetObject(aid, OpenMode.ForWrite, false, true) is not AttributeReference ar)
            return;
        Aplicar(ar, op, layerId, db, c);
        c.Atributos++;
    }

    private static ObjectId LayerPorNome(Transaction tr, Database db, string nome)
    {
        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
        if (lt.Has(nome))
            return lt[nome];
        lt.UpgradeOpen();
        var nova = new LayerTableRecord { Name = nome };
        ObjectId id = lt.Add(nova);
        tr.AddNewlyCreatedDBObject(nova, true);
        PluginLog.Info(Modulo, $"Layer criada: {nome}");
        return id;
    }

    // ---------------------------------------------------------------- explodir aninhados

    /// <summary>
    /// Explode, dentro da definicao, os blocos aninhados (todos os niveis). O que vinha ByBlock ou
    /// na layer 0 do bloco de dentro recebe o valor da insercao dele, para o desenho nao mudar.
    /// Atributos visiveis viram texto. Definicoes dinamicas nao sao mexidas (acoes e parametros
    /// apontam para os objetos), nem os blocos dinamicos de dentro.
    /// </summary>
    private static void ExplodirAninhados(Transaction tr, Database db, ObjectId defId, Contagem c)
    {
        var btr = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
        if (btr.IsDynamicBlock || btr.IsAnonymous)
            return;

        var tentados = new HashSet<ObjectId>();
        for (int volta = 0; volta < 50; volta++)
        {
            var refs = new List<ObjectId>();
            foreach (ObjectId eid in btr)
                if (!tentados.Contains(eid) && eid.ObjectClass.IsDerivedFrom(RXObject.GetClass(typeof(BlockReference))))
                    refs.Add(eid);
            if (refs.Count == 0)
                return;

            foreach (ObjectId rid in refs)
            {
                tentados.Add(rid);
                var br = (BlockReference)tr.GetObject(rid, OpenMode.ForRead);
                var filho = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (br.IsDynamicBlock || !Editavel(filho))
                {
                    c.NaoExplodidos++;
                    continue;
                }

                var pecas = new DBObjectCollection();
                try
                {
                    br.Explode(pecas);
                }
                catch (System.Exception ex)
                {
                    c.NaoExplodidos++;
                    PluginLog.Aviso(Modulo, $"Bloco {filho.Name} ({br.Handle}) nao explode: {ex.Message}");
                    foreach (DBObject o in pecas)
                        o.Dispose();
                    continue;
                }

                if (!btr.IsWriteEnabled)
                    btr.UpgradeOpen();

                var novos = new List<Entity>();
                foreach (DBObject o in pecas)
                {
                    if (o is AttributeDefinition ad)
                    {
                        // Atributo constante visivel aparece no desenho: vira texto. Os demais sairiam como pergunta.
                        if (ad.Constant && !ad.Invisible && ad.Visible)
                            novos.Add(TextoDeAtributo(ad));
                        ad.Dispose();
                        continue;
                    }
                    if (o is not Entity pe || !pe.Visible)
                    {
                        o.Dispose();
                        continue;
                    }
                    Herdar(pe, br, db);
                    novos.Add(pe);
                }

                foreach (ObjectId aid in br.AttributeCollection)
                {
                    if (aid.IsErased || tr.GetObject(aid, OpenMode.ForRead) is not AttributeReference ar || ar.Invisible || !ar.Visible)
                        continue;
                    Entity t = ar.IsMTextAttribute ? (Entity)ar.MTextAttribute : TextoDeAtributo(ar);
                    Herdar(t, br, db);
                    novos.Add(t);
                }

                foreach (Entity n in novos)
                {
                    btr.AppendEntity(n);
                    tr.AddNewlyCreatedDBObject(n, true);
                    if (n is DBText dt && !(dt.HorizontalMode == TextHorizontalMode.TextLeft && dt.VerticalMode == TextVerticalMode.TextBase))
                    {
                        try { dt.AdjustAlignment(db); } catch { /* fica na posicao lida */ }
                    }
                }

                br.UpgradeOpen();
                br.Erase();
                c.Explodidos++;
            }
        }
    }

    /// <summary>Resolve ByBlock e layer 0 da peca pelo valor da insercao de onde ela saiu.</summary>
    private static void Herdar(Entity pe, BlockReference br, Database db)
    {
        try
        {
            if (pe.Color.IsByBlock)
                pe.Color = br.Color;
            if (pe.LinetypeId == db.ByBlockLinetype)
                pe.LinetypeId = br.LinetypeId;
            if (pe.LineWeight == LineWeight.ByBlock)
                pe.LineWeight = br.LineWeight;
            if (pe.Transparency.IsByBlock)
                pe.Transparency = br.Transparency;
            if (pe.LayerId == db.LayerZero)
                pe.LayerId = br.LayerId;
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag(Modulo, $"Herdar {pe.GetType().Name}: {ex.Message}");
        }
    }

    private static DBText TextoDeAtributo(DBText a)
    {
        var t = new DBText();
        t.SetPropertiesFrom(a);
        t.TextStyleId = a.TextStyleId;
        t.Height = a.Height;
        t.WidthFactor = a.WidthFactor;
        t.Oblique = a.Oblique;
        t.Rotation = a.Rotation;
        t.Normal = a.Normal;
        t.Thickness = a.Thickness;
        t.IsMirroredInX = a.IsMirroredInX;
        t.IsMirroredInY = a.IsMirroredInY;
        t.TextString = a.TextString;
        t.Position = a.Position;
        t.HorizontalMode = a.HorizontalMode;
        t.VerticalMode = a.VerticalMode;
        if (!(a.HorizontalMode == TextHorizontalMode.TextLeft && a.VerticalMode == TextVerticalMode.TextBase))
            t.AlignmentPoint = a.AlignmentPoint;
        return t;
    }

    // ---------------------------------------------------------------- janela

    private static Opcoes? Janela(List<string> nomes, Resumo r1, Resumo r2, List<string> layers, bool ctb, Opcoes op)
    {
        ToolTheme t = ToolTheme.Current;
        var w = new SW.Window
        {
            Title = "Conteudo do bloco em ByBlock",
            Width = 470,
            SizeToContent = SW.SizeToContent.Height,
            ResizeMode = SW.ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = t.Back,
            Foreground = t.Text,
            WindowStartupLocation = SW.WindowStartupLocation.CenterScreen
        };
        ToolStyles.Aplicar(w.Resources, t);

        var raiz = new WC.StackPanel { Margin = new SW.Thickness(12) };
        string lista = nomes.Count <= 3 ? string.Join(", ", nomes) : $"{string.Join(", ", nomes.Take(3))} e mais {nomes.Count - 3}";
        raiz.Children.Add(new WC.TextBlock { Text = $"Bloco: {lista}", TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Text, FontWeight = SW.FontWeights.SemiBold, Margin = new SW.Thickness(0, 0, 0, 8) });

        WC.TextBlock Titulo(string s) => new() { Text = s, Foreground = t.Muted, FontWeight = SW.FontWeights.SemiBold, Margin = new SW.Thickness(0, 8, 0, 4) };
        WC.CheckBox Caixa(string s, bool v, string dica, double esq = 0) =>
            new() { Content = s, IsChecked = v, Foreground = t.Text, ToolTip = dica, Margin = new SW.Thickness(esq, 2, 0, 2) };

        // Propriedades
        var cabProp = new WC.DockPanel { LastChildFill = true };
        var bTodas = new WC.Button { Content = "Todas", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(4, 6, 0, 2), ToolTip = "Marca todas as propriedades." };
        var bNenhuma = new WC.Button { Content = "Nenhuma", Padding = new SW.Thickness(8, 1, 8, 1), Margin = new SW.Thickness(4, 6, 0, 2), ToolTip = "Desmarca todas as propriedades (so a layer muda)." };
        WC.DockPanel.SetDock(bNenhuma, WC.Dock.Right);
        WC.DockPanel.SetDock(bTodas, WC.Dock.Right);
        cabProp.Children.Add(bNenhuma);
        cabProp.Children.Add(bTodas);
        cabProp.Children.Add(Titulo("Propriedades em ByBlock"));
        raiz.Children.Add(cabProp);

        var cCor = Caixa("Cor", op.Cor, "Os objetos passam a ter a cor da insercao do bloco.");
        var cCorTexto = Caixa("Tirar cor escrita no MTEXT", op.CorMText, "Remove as cores aplicadas dentro do texto (editor de MTEXT), que nao obedecem ao ByBlock.", 20);
        var cTipo = Caixa("Tipo de linha", op.TipoLinha, "Os objetos passam a ter o tipo de linha da insercao do bloco.");
        var cEsp = Caixa("Espessura de linha", op.Espessura, "Os objetos passam a ter a espessura (lineweight) da insercao do bloco.");
        var cTransp = Caixa("Transparencia", op.Transparencia, "Os objetos passam a ter a transparencia da insercao do bloco.");
        var cPlot = Caixa("Estilo de plotagem", op.EstiloPlotagem && !ctb,
            ctb ? "Este desenho usa estilos de plotagem por cor (CTB): o estilo segue a cor." : "Os objetos passam a ter o estilo de plotagem (STB) da insercao do bloco.");
        if (ctb)
        {
            cPlot.IsEnabled = false;
            cPlot.Content = "Estilo de plotagem (desenho CTB)";
        }
        var props = new[] { cCor, cTipo, cEsp, cTransp, cPlot };
        foreach (WC.CheckBox cb in new[] { cCor, cCorTexto, cTipo, cEsp, cTransp, cPlot })
            raiz.Children.Add(cb);
        cCor.Checked += (_, _) => cCorTexto.IsEnabled = true;
        cCor.Unchecked += (_, _) => cCorTexto.IsEnabled = false;
        cCorTexto.IsEnabled = cCor.IsChecked == true;
        bTodas.Click += (_, _) => { foreach (WC.CheckBox cb in props) if (cb.IsEnabled) cb.IsChecked = true; };
        bNenhuma.Click += (_, _) => { foreach (WC.CheckBox cb in props) cb.IsChecked = false; };

        // Layer
        raiz.Children.Add(Titulo("Layer dos objetos"));
        var rManter = new WC.RadioButton { Content = "Manter a layer de cada objeto", GroupName = "layer", IsChecked = op.Layer == LayerModo.Manter, Foreground = t.Text, Margin = new SW.Thickness(0, 2, 0, 2) };
        var rZero = new WC.RadioButton { Content = "Layer 0", GroupName = "layer", IsChecked = op.Layer == LayerModo.Zero, Foreground = t.Text, Margin = new SW.Thickness(0, 2, 0, 2),
            ToolTip = "Dentro de bloco, a layer 0 segue a layer da insercao (inclusive ligar/desligar e congelar)." };
        var linhaOutra = new WC.DockPanel { LastChildFill = true, Margin = new SW.Thickness(0, 2, 0, 2) };
        var rOutra = new WC.RadioButton { Content = "Outra:", GroupName = "layer", IsChecked = op.Layer == LayerModo.Outra, Foreground = t.Text, VerticalAlignment = SW.VerticalAlignment.Center, Margin = new SW.Thickness(0, 0, 8, 0),
            ToolTip = "Todos os objetos vao para esta layer. Digite um nome novo para criar a layer." };
        var combo = new WC.ComboBox { IsEditable = true, MaxDropDownHeight = 320, ItemsSource = layers, Text = op.LayerNome };
        combo.GotFocus += (_, _) => rOutra.IsChecked = true;
        WC.DockPanel.SetDock(rOutra, WC.Dock.Left);
        linhaOutra.Children.Add(rOutra);
        linhaOutra.Children.Add(combo);
        raiz.Children.Add(rManter);
        raiz.Children.Add(rZero);
        raiz.Children.Add(linhaOutra);

        // Abrangencia
        raiz.Children.Add(Titulo("Abrangencia"));
        var cAninh = Caixa("Incluir blocos aninhados (todos os niveis)", op.Aninhados, "Converte tambem os blocos que estao dentro do bloco, e os que estao dentro deles.");
        var cExpl = Caixa("Explodir blocos aninhados", op.Explodir,
            "Desfaz os blocos de dentro, deixando so objetos simples na definicao. Atributos visiveis viram texto. Blocos dinamicos nao sao explodidos.");
        var cAtrib = Caixa("Atributos das insercoes existentes", op.AtributosInsercoes, "Aplica as mesmas propriedades aos atributos das insercoes que ja estao no desenho.");
        raiz.Children.Add(cAninh);
        raiz.Children.Add(cExpl);
        raiz.Children.Add(cAtrib);

        // Resumo do que muda
        var resumo = new WC.TextBlock { TextWrapping = SW.TextWrapping.Wrap, Foreground = t.Muted, Margin = new SW.Thickness(0, 10, 0, 0) };
        raiz.Children.Add(resumo);
        void AtualizarResumo()
        {
            Resumo r = cAninh.IsChecked == true ? r2 : r1;
            string s = $"Muda a definicao: {r.Definicoes} bloco(s), {r.Objetos} objeto(s). Todas as {r.Insercoes} insercao(oes) no desenho mudam juntas.";
            if (cAninh.IsChecked == true && r.Compartilhados > 0)
                s += $" {r.Compartilhados} bloco(s) de dentro tambem estao inseridos fora deste e mudam la tambem.";
            if (cExpl.IsChecked == true && r2.Aninhados > 0)
                s += " Os blocos de dentro deixam de existir nesta definicao.";
            s += " Ctrl+Z desfaz.";
            resumo.Text = s;
        }
        cAninh.Checked += (_, _) => AtualizarResumo();
        cAninh.Unchecked += (_, _) => AtualizarResumo();
        cExpl.Checked += (_, _) => AtualizarResumo();
        cExpl.Unchecked += (_, _) => AtualizarResumo();
        AtualizarResumo();

        var erro = new WC.TextBlock { Foreground = t.Accent, TextWrapping = SW.TextWrapping.Wrap, Margin = new SW.Thickness(0, 6, 0, 0) };
        raiz.Children.Add(erro);
        var botoes = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, HorizontalAlignment = SW.HorizontalAlignment.Right, Margin = new SW.Thickness(0, 8, 0, 0) };
        var ok = new WC.Button { Content = "Converter", Padding = new SW.Thickness(14, 4, 14, 4), Margin = new SW.Thickness(0, 0, 6, 0), IsDefault = true };
        var cancelar = new WC.Button { Content = "Cancelar", Padding = new SW.Thickness(14, 4, 14, 4), IsCancel = true };
        botoes.Children.Add(ok);
        botoes.Children.Add(cancelar);
        raiz.Children.Add(botoes);
        w.Content = raiz;

        Opcoes? resultado = null;
        ok.Click += (_, _) =>
        {
            var o = new Opcoes
            {
                Cor = cCor.IsChecked == true,
                CorMText = cCorTexto.IsChecked == true,
                TipoLinha = cTipo.IsChecked == true,
                Espessura = cEsp.IsChecked == true,
                Transparencia = cTransp.IsChecked == true,
                EstiloPlotagem = cPlot.IsChecked == true,
                Layer = rZero.IsChecked == true ? LayerModo.Zero : rOutra.IsChecked == true ? LayerModo.Outra : LayerModo.Manter,
                LayerNome = (combo.Text ?? string.Empty).Trim(),
                Aninhados = cAninh.IsChecked == true,
                Explodir = cExpl.IsChecked == true,
                AtributosInsercoes = cAtrib.IsChecked == true
            };
            if (o.Layer == LayerModo.Outra)
            {
                if (o.LayerNome.Length == 0)
                {
                    erro.Text = "Informe a layer.";
                    return;
                }
                try
                {
                    SymbolUtilityServices.ValidateSymbolName(o.LayerNome, false);
                }
                catch
                {
                    erro.Text = "Nome de layer invalido.";
                    return;
                }
            }
            bool algumaProp = o.Cor || o.TipoLinha || o.Espessura || o.Transparencia || o.EstiloPlotagem;
            if (!algumaProp && o.Layer == LayerModo.Manter && !o.Explodir)
            {
                erro.Text = "Nada a fazer: marque uma propriedade, troque a layer ou explodir.";
                return;
            }
            resultado = o;
            w.DialogResult = true;
        };

        return AcApp.ShowModalWindow(w) == true ? resultado : null;
    }
}
