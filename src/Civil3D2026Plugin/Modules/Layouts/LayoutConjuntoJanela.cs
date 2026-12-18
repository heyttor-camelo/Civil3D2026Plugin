using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Civil3D2026Plugin.UI.Common;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SD = System.Drawing;
using WF = System.Windows.Forms;

namespace Civil3D2026Plugin.Modules.Layouts;

/// <summary>
/// Janela do padrao de malha, norte e escala (C3DMNE > Configurar e explorador): liga/desliga cada
/// item, intervalo da malha e total da escala (fixos em metros ou automaticos pelo papel), tamanhos
/// de texto e do norte, canto/deslocamento e layers.
/// </summary>
internal static class LayoutConjuntoJanela
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Mostra a janela; true se o padrao foi alterado e salvo.</summary>
    public static bool Editar(PadraoConjunto p, Database? db, object? dono)
    {
        WF.Form f = Criar(p, Layers(db));
        using (f)
            return AcApp.ShowModalDialog(f) == WF.DialogResult.OK;
    }

    /// <summary>Janela do padrao (§8.1, sem AutoCAD). Ao clicar Salvar grava em <paramref name="p"/> e no arquivo.</summary>
    internal static WF.Form Criar(PadraoConjunto p, List<string> layers)
    {
        var d = new DialogoNativo("Malha, norte e escala",
            "Padrao usado ao lancar a malha de coordenadas, o norte e a escala grafica nas viewports.\n\n" +
            "Tamanhos em mm de papel. Intervalo da malha e total da escala vazios = o plugin escolhe um valor redondo pela escala de cada viewport.\n\n" +
            "A malha vai sempre para tras do desenho, e os textos E= / N= desviam do norte e da escala grafica.\n\n" +
            "Agrupar: malha, norte e escala de cada viewport viram um grupo (C3D_MNE_<viewport>); selecionar um seleciona os tres. " +
            "Para mexer em um so: Ctrl+Shift+A (PICKSTYLE) liga/desliga a selecao de grupos.\n\n" +
            "Dica: lance os tres numa viewport, ajuste a mao e use \"Salvar o padrao\" (botao direito na viewport) para ler posicao, tamanho e layer.",
            "Salvar", "Grava o padrao (vale para os proximos lancamentos).");

        WF.TextBox Num(double v, string fmt = "0.##") => new() { Text = v.ToString(fmt, Br), Width = 70 };
        WF.TextBox Auto(double v) => new() { Text = v > 0 ? v.ToString("0.##", Br) : "", Width = 70 };
        WF.ComboBox Layer(string atual)
        {
            var c = new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDown, Width = 220, MaxDropDownItems = 20 };
            c.Items.AddRange(layers.Cast<object>().ToArray());
            c.Text = atual;
            return c;
        }
        WF.ComboBox Canto(CantoVp atual)
        {
            var c = new WF.ComboBox { DropDownStyle = WF.ComboBoxStyle.DropDownList, Width = 160 };
            foreach (CantoVp k in Enum.GetValues(typeof(CantoVp)))
                c.Items.Add(PadraoConjunto.NomeCanto(k));
            c.SelectedIndex = Array.IndexOf(Enum.GetValues(typeof(CantoVp)), atual);
            return c;
        }
        WF.FlowLayoutPanel Desloc(Ancora a, out WF.TextBox dx, out WF.TextBox dy)
        {
            dx = Num(a.Dx);
            dy = Num(a.Dy);
            dx.Width = dy.Width = 60;
            return DialogoNativo.Fluxo(WF.FlowDirection.LeftToRight, d.Rotulo("X"), dx, d.Rotulo("Y"), dy);
        }
        (WF.Control, WF.Control) L(string rotulo, WF.Control campo, string? dica = null)
        {
            d.Dica(campo, dica);
            return (d.Rotulo(rotulo, dica), campo);
        }
        // Grupo com caixa de marcar no titulo: desmarcado = nao lanca e os campos ficam desabilitados.
        WF.CheckBox Grupo(string titulo, bool valor, string dica, WF.TableLayoutPanel campos)
        {
            var g = new WF.GroupBox { Text = "", AutoSize = true, AutoSizeMode = WF.AutoSizeMode.GrowAndShrink, Padding = new WF.Padding(16, 12, 6, 4), Margin = new WF.Padding(0, 0, 0, 8) };
            campos.Dock = WF.DockStyle.Fill;
            g.Controls.Add(campos);
            var cb = d.Caixa(titulo, valor, dica);
            cb.Font = new SD.Font(d.Form.Font, SD.FontStyle.Bold);
            cb.BackColor = SD.SystemColors.Control;
            cb.AutoSize = true;
            cb.Padding = new WF.Padding(2, 0, 2, 0);
            cb.Location = new SD.Point(8, 0);
            cb.Margin = WF.Padding.Empty;
            g.Controls.Add(cb);
            cb.BringToFront();
            campos.Enabled = valor;
            cb.CheckedChanged += (_, _) => campos.Enabled = cb.Checked;
            d.Adicionar(g);
            return cb;
        }

        WF.TextBox mM = Auto(p.MalhaM), mMm = Num(p.MalhaMm, "0.#"), mTxt = Num(p.MalhaTexto), mTr = Num(p.MalhaTransp, "0");
        WF.CheckBox mCruz = d.Caixa("Cruzes", p.MalhaCruzes, "Cruzes (com tracos na borda) em vez de linhas.");
        WF.ComboBox mLay = Layer(p.MalhaLayer);
        WF.CheckBox mAtivo = Grupo("Malha de coordenadas", p.Malha, "Lanca a malha de coordenadas.", DialogoNativo.Campos(
            L("Intervalo (m)", mM, "Ex.: 100 = linhas a cada 100 m em todas as viewports. Vazio = automatico."),
            L("Auto: papel (mm)", mMm, "Usado quando o intervalo esta vazio: o intervalo sai redondo (1, 2, 5 x 10^n m) perto dessa distancia no papel."),
            L("Texto E= / N= (mm)", mTxt, "Altura do texto das coordenadas."),
            L("Transparency", mTr, "Transparencia das linhas (0 a 90). Os textos E= / N= ficam sem transparencia."),
            L("Layer", mLay, "Layer da malha; um nome novo cria a layer."),
            (new WF.Label { AutoSize = true }, mCruz)));

        WF.TextBox nTam = Num(p.NorteTamanho, "0.#");
        WF.ComboBox nCanto = Canto(p.NortePos.Canto);
        WF.FlowLayoutPanel nDes = Desloc(p.NortePos, out WF.TextBox nDx, out WF.TextBox nDy);
        WF.ComboBox nLay = Layer(p.NorteLayer);
        WF.CheckBox nAtivo = Grupo("Norte", p.Norte, "Lanca o norte.", DialogoNativo.Campos(
            L("Altura (mm)", nTam, "Altura do simbolo do norte no papel."),
            L("Canto", nCanto, "Canto da viewport onde o norte fica."),
            L("Deslocamento (mm)", nDes, "Distancia do canto da viewport, em mm de papel."),
            L("Layer", nLay, "Layer do norte; um nome novo cria a layer.")));

        WF.TextBox eM = Auto(p.EscalaM), eMm = Num(p.EscalaMm, "0.#"), eTxt = Num(p.EscalaTexto);
        WF.ComboBox eCanto = Canto(p.EscalaPos.Canto);
        WF.FlowLayoutPanel eDes = Desloc(p.EscalaPos, out WF.TextBox eDx, out WF.TextBox eDy);
        WF.ComboBox eLay = Layer(p.EscalaLayer);
        WF.CheckBox eAtivo = Grupo("Escala grafica", p.Escala, "Lanca a escala grafica.", DialogoNativo.Campos(
            L("Total (m)", eM, "Ex.: 500 = escala grafica de 0 a 500 m em todas as viewports. Vazio = automatico."),
            L("Auto: papel (mm)", eMm, "Usado quando o total esta vazio: o maior total redondo (1; 2; 2,5; 5 x 10^n m) que cabe nesse comprimento."),
            L("Texto (mm)", eTxt, "Altura do texto da escala grafica."),
            L("Canto", eCanto, "Canto da viewport onde a escala fica."),
            L("Deslocamento (mm)", eDes, "Distancia do canto da viewport, em mm de papel."),
            L("Layer", eLay, "Layer da escala; um nome novo cria a layer.")));

        var agrupar = d.NoRodape(d.Caixa("Agrupar", p.Agrupar,
            "Malha, norte e escala de cada viewport viram um grupo (C3D_MNE_<viewport>): selecionar um seleciona os tres. Ctrl+Shift+A (PICKSTYLE) liga/desliga a selecao de grupos."));
        var restaurar = d.NoRodape(d.Botao("Valores iniciais", "Volta os campos aos valores iniciais do plugin (so grava ao clicar Salvar)."));
        restaurar.Click += (_, _) =>
        {
            var i = new PadraoConjunto();
            mM.Text = "";
            mMm.Text = i.MalhaMm.ToString("0.#", Br);
            mTxt.Text = i.MalhaTexto.ToString("0.##", Br);
            mCruz.Checked = i.MalhaCruzes;
            agrupar.Checked = i.Agrupar;
            mTr.Text = i.MalhaTransp.ToString("0", Br);
            mLay.Text = i.MalhaLayer;
            nTam.Text = i.NorteTamanho.ToString("0.#", Br);
            nCanto.SelectedIndex = Array.IndexOf(Enum.GetValues(typeof(CantoVp)), i.NortePos.Canto);
            nDx.Text = i.NortePos.Dx.ToString("0.##", Br);
            nDy.Text = i.NortePos.Dy.ToString("0.##", Br);
            nLay.Text = i.NorteLayer;
            eM.Text = "";
            eMm.Text = i.EscalaMm.ToString("0.#", Br);
            eTxt.Text = i.EscalaTexto.ToString("0.##", Br);
            eCanto.SelectedIndex = Array.IndexOf(Enum.GetValues(typeof(CantoVp)), i.EscalaPos.Canto);
            eDx.Text = i.EscalaPos.Dx.ToString("0.##", Br);
            eDy.Text = i.EscalaPos.Dy.ToString("0.##", Br);
            eLay.Text = i.EscalaLayer;
        };

        d.Validar = () =>
        {
            var falhas = new List<string>();
            double Ler(WF.TextBox tb, string nome, bool vazioZero = false, bool positivo = true, bool permiteNeg = false)
            {
                string s = tb.Text.Trim();
                if (s.Length == 0 && vazioZero)
                    return 0;
                if (double.TryParse(s.Replace('.', ','), NumberStyles.Float, Br, out double v) && (permiteNeg || (positivo ? v > 0 : v >= 0)))
                    return v;
                falhas.Add(nome);
                return 0;
            }
            CantoVp CantoDe(WF.ComboBox c) => c.SelectedIndex >= 0 ? (CantoVp)Enum.GetValues(typeof(CantoVp)).GetValue(c.SelectedIndex)! : CantoVp.IE;

            var n = new PadraoConjunto
            {
                Malha = mAtivo.Checked,
                MalhaM = Ler(mM, "intervalo da malha", vazioZero: true, positivo: false),
                MalhaMm = Ler(mMm, "distancia da malha no papel"),
                MalhaTexto = Ler(mTxt, "texto da malha"),
                MalhaCruzes = mCruz.Checked,
                Agrupar = agrupar.Checked,
                MalhaTransp = Math.Min(90, Ler(mTr, "transparencia da malha", positivo: false)),
                MalhaLayer = NomeLayer(mLay.Text, PadraoConjunto.LayerMalha),
                Norte = nAtivo.Checked,
                NorteTamanho = Ler(nTam, "altura do norte"),
                NortePos = new Ancora(CantoDe(nCanto), Ler(nDx, "deslocamento X do norte", permiteNeg: true), Ler(nDy, "deslocamento Y do norte", permiteNeg: true)),
                NorteLayer = NomeLayer(nLay.Text, PadraoConjunto.LayerNorte),
                Escala = eAtivo.Checked,
                EscalaM = Ler(eM, "total da escala grafica", vazioZero: true, positivo: false),
                EscalaMm = Ler(eMm, "comprimento da escala no papel"),
                EscalaTexto = Ler(eTxt, "texto da escala grafica"),
                EscalaPos = new Ancora(CantoDe(eCanto), Ler(eDx, "deslocamento X da escala", permiteNeg: true), Ler(eDy, "deslocamento Y da escala", permiteNeg: true)),
                EscalaLayer = NomeLayer(eLay.Text, PadraoConjunto.LayerEscala)
            };
            if (falhas.Count > 0)
            {
                d.Aviso("Valor invalido: " + string.Join(", ", falhas) + ".");
                return false;
            }
            Copiar(n, p);
            p.Salvar();
            return true;
        };
        return d.Form;
    }
    private static string NomeLayer(string texto, string padrao)
    {
        string s = texto.Trim();
        if (s.Length == 0)
            return padrao;
        foreach (char c in "<>/\\\":;?*|,=`")
            s = s.Replace(c, '_');
        return s;
    }

    private static void Copiar(PadraoConjunto de, PadraoConjunto para)
    {
        para.Malha = de.Malha;
        para.MalhaM = de.MalhaM;
        para.MalhaMm = de.MalhaMm;
        para.MalhaTexto = de.MalhaTexto;
        para.MalhaCruzes = de.MalhaCruzes;
        para.Agrupar = de.Agrupar;
        para.MalhaTransp = de.MalhaTransp;
        para.MalhaLayer = de.MalhaLayer;
        para.Norte = de.Norte;
        para.NorteTamanho = de.NorteTamanho;
        para.NortePos = de.NortePos;
        para.NorteLayer = de.NorteLayer;
        para.Escala = de.Escala;
        para.EscalaM = de.EscalaM;
        para.EscalaMm = de.EscalaMm;
        para.EscalaTexto = de.EscalaTexto;
        para.EscalaPos = de.EscalaPos;
        para.EscalaLayer = de.EscalaLayer;
    }

    /// <summary>Layers do desenho (sem as de xref), para a lista.</summary>
    private static List<string> Layers(Database? db)
    {
        var nomes = new List<string> { PadraoConjunto.LayerMalha, PadraoConjunto.LayerNorte, PadraoConjunto.LayerEscala };
        if (db is null)
            return nomes;
        try
        {
            using Transaction tr = db.TransactionManager.StartOpenCloseTransaction();
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId id in lt)
            {
                var l = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!l.IsDependent)
                    nomes.Add(l.Name);
            }
            tr.Commit();
        }
        catch (System.Exception)
        {
        }
        return nomes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
