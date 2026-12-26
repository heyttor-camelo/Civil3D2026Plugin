using System;
using System.Globalization;
using Autodesk.AutoCAD.EditorInput;

using CoreApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace Civil3D2026Plugin.Infrastructure;

/// <summary>
/// Clique que so escolhe o que esta debaixo do cursor (uma via, uma curva, um meio-fio, uma ilha), com o Object Snap
/// desligado enquanto ele nao vem.
///
/// Com o Center ligado, o cursor em cima de um arco vira o centro dele, a dezenas de metros da via clicada: o comando
/// nao acha a via ou pega outra. Quando o proprio ponto e a resposta (onde comeca um eixo, onde fica um ponto), use o
/// GetPoint e o Drag do Editor.
/// </summary>
internal static class SemOsnap
{
    /// <summary>O mesmo que o F3 faz: os modos escolhidos continuam guardados.</summary>
    private const int Desligado = 16384;

    public static PromptPointResult GetPoint(Editor ed, PromptPointOptions pergunta) => Pedir(() => ed.GetPoint(pergunta));

    public static PromptPointResult GetPoint(Editor ed, string pergunta) => GetPoint(ed, new PromptPointOptions(pergunta));

    public static PromptResult Drag(Editor ed, Jig jig) => Pedir(() => ed.Drag(jig));

    private static T Pedir<T>(Func<T> pedir)
    {
        object? antes = null;
        try
        {
            object agora = CoreApp.GetSystemVariable("OSMODE");
            int modo = Convert.ToInt32(agora, CultureInfo.InvariantCulture);
            if (modo != 0 && (modo & Desligado) == 0 && Por(Convert.ChangeType(modo | Desligado, agora.GetType(), CultureInfo.InvariantCulture)))
                antes = agora;
            return pedir();
        }
        finally
        {
            if (antes is not null)
                Por(antes);
        }
    }

    private static bool Por(object modo)
    {
        try
        {
            CoreApp.SetSystemVariable("OSMODE", modo);
            return true;
        }
        catch (Exception ex)
        {
            PluginLog.Diag("Plugin", "OSMODE: " + ex.Message);
            return false;
        }
    }
}
