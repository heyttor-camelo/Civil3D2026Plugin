using System;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using SW = System.Windows;
using WT = System.Windows.Threading;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// So com tela: troca as operacoes de uma Surface passo a passo (Sonda.cs), marcando cada passo no Event Viewer do
/// Civil, e fotografa o Panorama. Na foto, as linhas do Civil entre duas marcas dizem em qual passo ele registra
/// "No triangles are enclosed by boundary". NAO faz parte do plugin (ver README da pasta de cima).
/// Num desenho novo: ZZSONDAEVENTOS. Roda o jeito do plugin; com ZZJEITO=antigo, o de ate a 2.229.2 (o retangulo em
/// volta), que serve de prova de que as marcas funcionam. Relatorio (eventos-novo.txt ou eventos-antigo.txt) e foto
/// (panorama-eventos-novo.png ou -antigo.png) em %TEMP%\viario-3d-tela; acaba na linha "=== FIM". Com ZZSAIR=1 o Civil
/// fecha no fim, sem salvar.
/// </summary>
public sealed class SondaEventos
{
    [CommandMethod("ZZSONDAEVENTOS", CommandFlags.Modal)]
    public void Rodar()
    {
        bool antigo = string.Equals(Environment.GetEnvironmentVariable("ZZJEITO"), "antigo", StringComparison.OrdinalIgnoreCase);
        string jeito = antigo ? "antigo" : "novo";
        Directory.CreateDirectory(Arraste.Pasta);
        string relatorio = Path.Combine(Arraste.Pasta, $"eventos-{jeito}.txt");
        File.Delete(relatorio);
        Environment.SetEnvironmentVariable("ZZOUT", relatorio);
        SondaSurface.PassoAPasso(true, antigo);

        // O Panorama so aparece depois do comando: a foto sai num timer, com ele maior para caberem todas as linhas.
        int vezes = 0;
        bool arrumado = false;
        WT.DispatcherTimer foto = new() { Interval = TimeSpan.FromSeconds(1.5) };
        foto.Tick += (_, _) =>
        {
            Janelas.Janela? panorama = Janelas.Com("panorama");
            if (panorama is null && ++vezes < 5)
                return;
            if (panorama is not null && !arrumado)
            {
                arrumado = true;
                Mao.Por(panorama.Handle, new SW.Rect(40, 40, 1400, 980));
                Mao.Trazer(panorama.Handle);
                return;
            }

            foto.Stop();
            string fim = "o Panorama nao apareceu";
            if (panorama is not null)
            {
                try
                {
                    SW.Rect r = panorama.Lugar;
                    using System.Drawing.Bitmap b = new((int)r.Width, (int)r.Height);
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(b))
                        g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, b.Size);
                    b.Save(Path.Combine(Arraste.Pasta, $"panorama-eventos-{jeito}.png"), System.Drawing.Imaging.ImageFormat.Png);
                    fim = $"Panorama fotografado: {panorama}";
                }
                catch (System.Exception ex)
                {
                    fim = "foto do Panorama: " + ex.Message;
                }
            }

            File.AppendAllLines(relatorio, new[] { $"=== FIM | {fim} | {DateTime.Now:HH:mm:ss}" });
            AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage($"\n=== FIM | {fim}\n");
            Arraste.Sair();
        };
        foto.Start();
    }
}
