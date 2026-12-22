using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Civil3D2026Plugin.Infrastructure;
using Civil3D2026Plugin.Modules.Pavimento.Calc;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>Estaca sob o cursor e o ponto de uma estaca no mesmo espaco do cursor (planta ou barra do diagrama).</summary>
internal readonly record struct LugarEstaca(double Estaca, Func<double, Point3d> PontoDe);

/// <summary>
/// Pedido de estaca com o campo Extensao do Dynamic Input: clique, digite a extensao no campo (a partir da estaca fixa) ou
/// a estaca na linha de comando (33+18,87, 555,40m, soma 33+18,87+20). Usado no fim do trecho novo, na edicao (estaca
/// inicial/final, dividir) e no arraste dos grips da planta e do diagrama. Com DYNMODE desligado tudo vale pela linha de
/// comando: numero puro = extensao, texto de estaca = estaca.
/// </summary>
internal sealed class EntradaEstaca
{
    public string Mensagem { get; init; } = "";
    public double De { get; init; } = double.MinValue;
    public double Ate { get; init; } = double.MaxValue;
    /// <summary>Estaca fixa de onde a extensao e medida; nulo = sem campo (so estaca).</summary>
    public double? Base { get; init; }
    /// <summary>Sentido da extensao digitada antes de mexer o cursor (+1 = estaca crescente).</summary>
    public int Sinal { get; init; } = 1;
    /// <summary>Rotulo do campo no prompt: "Extensão" ou "Deslocamento".</summary>
    public string Campo { get; init; } = "Extensão";
    /// <summary>Cursor (WCS) para estaca e geometria; nulo = cursor fora (fica a ultima).</summary>
    public Func<Point3d, LugarEstaca?> Ler { get; init; } = _ => null;
    /// <summary>Previa a cada estaca nova (a previa da planta/barra ja existente).</summary>
    public Action<double>? Previa { get; init; }
    /// <summary>Estaca antes do primeiro movimento do cursor (arraste de grip: a do grip).</summary>
    public double? Inicial { get; init; }
    /// <summary>
    /// Ponto (WCS) de onde vale a distancia digitada com o Dynamic Input desligado: vira o LASTPOINT, e o numero digitado
    /// (que o AutoCAD trata como distancia direta a partir dele) volta como extensao/deslocamento.
    /// </summary>
    public Point3d? PontoBase { get; init; }
    /// <summary>Pontas da faixa para as palavras "inicio"/"start" e "fim"/"end"/"final"; nulas = De e Ate.</summary>
    public double? PontaInicio { get; init; }
    public double? PontaFim { get; init; }
    /// <summary>Nome do campo da estaca junto ao cursor ("Estaca inicial", "Estaca final").</summary>
    public string NomeEstaca { get; init; } = "Estaca";

    private double Prender(double s) => Math.Round(Math.Clamp(s, De, Ate), 2);

    /// <summary>Estaca escolhida; nulo = cancelou.</summary>
    public double? Pedir(Editor ed)
    {
        if (PontoBase is Point3d pb)
        {
            try { Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("LASTPOINT", pb.TransformBy(ed.CurrentUserCoordinateSystem.Inverse())); }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "LASTPOINT: " + ex.Message); }
        }
        while (true)
        {
            var jig = new Jig(this);
            PromptResult r;
            // campos proprios junto ao cursor (Estaca, Extensao, Delta) com o Dynamic Input ligado; as coordenadas X | Y do
            // Pointer input saem enquanto isso (DYNMODE volta no fim)
            PavimentoCamposDyn? campos = null;
            object? dynAntes = null;
            if (PavimentoCamposDyn.DynLigado())
            {
                campos = new PavimentoCamposDyn(NomeEstaca, Base, Inicial, Campo == "Extensão", Sinal) { Prender = Prender };
                campos.Mudou = v => jig.Digitar(v);
                campos.Palavra = Palavra;
                jig.Campos = campos;
                try
                {
                    dynAntes = Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("DYNMODE");
                    int d = Convert.ToInt32(dynAntes, System.Globalization.CultureInfo.InvariantCulture);
                    if ((d & 1) != 0) Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("DYNMODE", d & ~1);
                    else dynAntes = null;
                }
                catch (System.Exception ex) { dynAntes = null; PluginLog.Diag("PAVIMENTO", "DYNMODE: " + ex.Message); }
                campos.Ligar(Inicial ?? Base ?? De);
            }
            try { r = ed.Drag(jig); GC.KeepAlive(jig); }
            finally
            {
                jig.Limpar();
                campos?.Dispose();
                if (dynAntes != null)
                    try { Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("DYNMODE", dynAntes); }
                    catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "DYNMODE: " + ex.Message); }
            }
            PluginLog.Diag("PAVIMENTO", $"Entrada de estaca: {r.Status} '{r.StringResult}' cursor {(jig.Atual is double ca ? Estaca.Texto(ca) : "-")} campo {(campos?.Valor is double cv ? Estaca.Texto(cv) : "-")}");
            if (campos?.Valor is double vc && r.Status is PromptStatus.None or PromptStatus.OK) return Fim(ed, vc);
            bool opEstaca = campos?.PediuOpcaoEstaca == true && r.Status is PromptStatus.None or PromptStatus.OK;
            if (jig.Texto is string tx && !string.IsNullOrWhiteSpace(tx))
            {
                if (Texto(tx, jig.Sentido) is double vt) return Fim(ed, vt);
                ed.WriteMessage("\n  Não entendi: digite a " + Campo.ToLowerInvariant() + " (número) ou a estaca (27+15,40).");
                continue;
            }
            // distancia direta (numero digitado sem o campo): ponto a uma distancia redonda do ponto base
            if (!opEstaca && r.Status == PromptStatus.OK && Base is double bd && PontoBase is Point3d pb2 && jig.Cursor is Point3d pc)
            {
                double d = new Point2d(pc.X, pc.Y).GetDistanceTo(new Point2d(pb2.X, pb2.Y));
                if (d > 0.001 && Math.Abs(d * 100 - Math.Round(d * 100)) < 1e-6)
                    return Fim(ed, bd + (jig.Atual is double ad && ad < bd ? -1 : 1) * d);
            }
            if (!opEstaca && r.Status == PromptStatus.OK && jig.Atual is double a) return Fim(ed, a);
            if (opEstaca || r.Status == PromptStatus.Keyword && r.StringResult == "Estaca")
            {
                var os = new PromptStringOptions($"\nEstaca (27+15,40; 555,40m; 27+15,40+20), entre {Estaca.Texto(De)} e {Estaca.Texto(Ate)}: ") { AllowSpaces = false };
                PromptResult rs = ed.GetString(os);
                if (rs.Status != PromptStatus.OK) continue;
                if (!Estaca.Ler(rs.StringResult, out double v)) { ed.WriteMessage("\n  Não entendi a estaca."); continue; }
                return Fim(ed, v);
            }
            if (r.Status == PromptStatus.Other && string.IsNullOrWhiteSpace(r.StringResult))
            {
                // texto que o Drag nao entregou: pede de novo na linha de comando
                var o2 = new PromptStringOptions($"\n{Campo} (número) ou estaca (27+15,40; 555,40m): ") { AllowSpaces = false };
                PromptResult r2 = ed.GetString(o2);
                if (r2.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(r2.StringResult)) continue;
                if (Texto(r2.StringResult, jig.Sentido) is double v2) return Fim(ed, v2);
                ed.WriteMessage("\n  Não entendi.");
                continue;
            }
            if (r.Status is PromptStatus.Other or PromptStatus.Keyword && !string.IsNullOrWhiteSpace(r.StringResult))
            {
                if (Texto(r.StringResult, jig.Sentido) is double v) return Fim(ed, v);
                ed.WriteMessage("\n  Não entendi: digite a " + Campo.ToLowerInvariant() + " (número) ou a estaca (27+15,40).");
                continue;
            }
            return null;
        }
    }

    private double Fim(Editor ed, double s)
    {
        double v = Prender(s);
        if (Math.Abs(v - s) > 0.005) ed.WriteMessage("\n  Fora do limite: ajustada.");
        ed.WriteMessage("\n  Estaca " + Estaca.Texto(v) + (Base is double b ? $" ({Campo.ToLowerInvariant()} {Estaca.N(Math.Abs(v - b), "0.00")} m)" : ""));
        return v;
    }

    /// <summary>Texto digitado na linha de comando: numero puro = extensao a partir da Base; senao estaca.</summary>
    internal double? Texto(string t, int sentido)
    {
        string x = t.Trim().Replace(" ", "");
        if (Palavra(x) is double p) return p;
        bool numero = x.Length > 0 && x.All(c => char.IsDigit(c) || c is ',' or '.' or '-');
        if (numero && Base is double b && double.TryParse(x.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double ext))
            return b + (ext < 0 ? -1 : 1) * sentido * Math.Abs(ext);
        return Estaca.Ler(x, out double s) ? s : null;
    }

    /// <summary>"fim", "end", "final" = ponta final; "inicio", "ini", "start" = ponta inicial (sem maiuscula nem acento).</summary>
    internal double? Palavra(string x)
    {
        string k = new string(x.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray()).ToLowerInvariant();
        if (k is "fim" or "end" or "final" or "f") return PontaFim ?? Ate;
        if (k is "inicio" or "ini" or "start" or "i") return PontaInicio ?? De;
        return null;
    }

    private sealed class Jig : DrawJig
    {
        private readonly EntradaEstaca _e;
        private readonly AcadDb.AlignedDimension? _dim;
        private LugarEstaca? _lugar;
        private Point3d _cursor;
        public double? Atual;
        public PavimentoCamposDyn? Campos;
        public string? Texto;
        public int Sentido;
        public Point3d? Cursor => _lugar != null ? _cursor : null;

        public Jig(EntradaEstaca e)
        {
            _e = e;
            Sentido = e.Sinal >= 0 ? 1 : -1;
            Atual = e.Inicial;
            if (e.Base != null)
            {
                _dim = new AcadDb.AlignedDimension();
                _dim.SetDatabaseDefaults();
                _dim.DynamicDimension = false;
                _dim.Dimdec = 2;
                _dim.Dimdsep = ',';
            }
        }

        public void Limpar()
        {
            try { _dim?.Dispose(); } catch (System.Exception) { }
        }

        protected override SamplerStatus Sampler(JigPrompts prompts)
        {
            var o = new JigPromptPointOptions(_e.Mensagem)
            {
                UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted
                    | UserInputControls.AcceptOtherInputString,
            };
            o.Keywords.Add("Estaca"); o.Keywords.Add("Inicio"); o.Keywords.Add("Fim");
            // sinonimos escondidos: "end", "final", "start", "ini" (o texto livre nao chega ao jig)
            foreach (string k in new[] { "Final", "End", "Start", "Ini" }) o.Keywords.Add(k, k, k, false, true);
            o.AppendKeywordsToMessage = true;
            PromptPointResult r = prompts.AcquirePoint(o);
            // texto digitado na linha de comando (estaca ou numero): o Drag nao devolve o texto, so aqui ele vem
            if (r.Status == PromptStatus.Other) { Texto = r.StringResult; return SamplerStatus.Cancel; }
            if (r.Status != PromptStatus.OK) return SamplerStatus.Cancel;
            // campos mudaram por tecla (sem mexer o mouse): redesenha mesmo no mesmo ponto
            bool sujo = Campos?.Sujo == true;
            if (Campos != null) Campos.Sujo = false;
            if (r.Value.DistanceTo(_cursor) < 1e-9 && _lugar != null && !sujo) return SamplerStatus.NoChange;
            _cursor = r.Value;
            LugarEstaca? l;
            try { l = _e.Ler(r.Value); }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Entrada de estaca: " + ex.Message); return SamplerStatus.NoChange; }
            if (l is not LugarEstaca lugar) return SamplerStatus.NoChange;
            double s = _e.Prender(lugar.Estaca);
            _lugar = lugar;
            if (_e.Base is double b && Math.Abs(s - b) > 1e-6) Sentido = s > b ? 1 : -1;
            if (Campos != null)
            {
                Campos.Cursor(s, Sentido);
                if (Campos.Valor is double v) s = v;   // valor digitado manda; o cursor so escolhe o lado
            }
            if (Atual is double a && Math.Abs(a - s) < 0.005) return Campos != null ? SamplerStatus.OK : SamplerStatus.NoChange;
            Atual = s;
            Colocar();
            try { _e.Previa?.Invoke(s); }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Previa da estaca: " + ex.Message); }
            return SamplerStatus.OK;
        }

        // cota da extensao: da estaca fixa ate a do cursor, pelo espaco do cursor (a medida mostrada e a do eixo)
        private void Colocar()
        {
            if (_dim == null || _lugar is not LugarEstaca l || _e.Base is not double b || Atual is not double s) return;
            try
            {
                Point3d p1 = l.PontoDe(b), p2 = l.PontoDe(s);
                double corda = p1.DistanceTo(p2), ext = Math.Abs(s - b);
                if (corda < 1e-6) { p2 = p1 + Vector3d.XAxis * 1e-3; corda = 1e-3; }
                Vector3d u = (p2 - p1).GetNormal(), n = u.GetPerpendicularVector();
                double lado = (_cursor - p1).DotProduct(n) >= 0 ? 1 : -1;
                double folga = Math.Max(corda * 0.08, 1e-3);
                _dim.XLine1Point = p1;
                _dim.XLine2Point = p2;
                _dim.DimLinePoint = p1 + (p2 - p1) * 0.5 + n * lado * folga;
                _dim.Dimlfac = ext > 1e-6 ? ext / corda : 1;
            }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Cota da extensão: " + ex.Message); }
        }

        // a cota da extensao e so desenho (a cota dinamica do jig nao aparecia no Civil do Heyvid); o valor e nos campos
        protected override bool WorldDraw(WorldDraw draw)
        {
            // a cota da extensao nao e mais desenhada: ia da outra ponta (as vezes 170 m) e piscava; a extensao fica nos campos
            if (Campos == null && _dim != null && _lugar != null && Atual != null)
                try { draw.Geometry.Draw(_dim); } catch (System.Exception) { }
            if (Campos != null && _lugar != null)
                try { Campos.Desenhar(draw, _cursor); } catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Campos: " + ex.Message); }
            return true;
        }

        /// <summary>Valor digitado no campo (sem mexer o mouse): previa e cota.</summary>
        public void Digitar(double s)
        {
            Atual = s;
            Colocar();
            try { _e.Previa?.Invoke(s); }
            catch (System.Exception ex) { PluginLog.Diag("PAVIMENTO", "Previa da estaca: " + ex.Message); }
        }
    }
}
