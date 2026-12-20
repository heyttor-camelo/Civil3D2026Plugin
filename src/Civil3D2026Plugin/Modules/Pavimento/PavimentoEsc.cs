using System.Runtime.InteropServices;

namespace Civil3D2026Plugin.Modules.Pavimento;

/// <summary>
/// Esc durante um laco longo (solidos das camadas). O UserBreak do AutoCAD nao ve o Esc quando o laco roda sem
/// bombear mensagens (C3DIFC, teste de 20/12/2026): aqui tiramos da fila do Civil so as teclas apertadas
/// (nada mais e despachado, entao nao ha reentrada) e vemos se alguma foi o Esc.
/// </summary>
internal static class PavimentoEsc
{
    private const uint WmKeyDown = 0x0100;
    private const uint PmRemove = 0x0001;
    private const int VkEscape = 0x1B;

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public System.IntPtr Hwnd;
        public uint Message;
        public System.UIntPtr WParam;
        public System.IntPtr LParam;
        public uint Time;
        public int X, Y;
    }

    [DllImport("user32.dll")]
    private static extern bool PeekMessage(out Msg msg, System.IntPtr hwnd, uint min, uint max, uint remove);

    /// <summary>True se o usuario apertou Esc desde a ultima consulta.</summary>
    public static bool Pressionado()
    {
        bool esc = false;
        try { esc = AcadDb.HostApplicationServices.Current.UserBreak(); } catch { }
        try
        {
            for (int i = 0; i < 256 && PeekMessage(out Msg m, System.IntPtr.Zero, WmKeyDown, WmKeyDown, PmRemove); i++)
                if ((int)m.WParam.ToUInt32() == VkEscape) esc = true;
        }
        catch { }
        return esc;
    }
}
