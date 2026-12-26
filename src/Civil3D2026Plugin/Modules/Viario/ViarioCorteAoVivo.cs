using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Civil3D2026Plugin.Infrastructure;

using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.Viario;

/// <summary>
/// Corte ao vivo no desenho: com o cursor sobre uma via, avisa o painel e marca a estaca com uma linha
/// atravessada. Grafico transiente (nada entra no DWG). So roda com o corte ligado no painel e sem comando ativo.
/// </summary>
internal static class ViarioCorteAoVivo
{
    /// <summary>Linha do corte (do bordo esquerdo ao direito) para um ponto do desenho; null = fora das vias.</summary>
    internal delegate (V2 De, V2 Ate)? Sonda(Document doc, V2 ponto, double margem);

    private const short Cor = 30;
    private static readonly HashSet<Document> Ligados = new();
    private static readonly IntegerCollection Vps = new();
    private static Sonda? _sonda;
    private static AcadDb.Line? _linha;
    private static bool _ouvindo;

    /// <summary>Passa a acompanhar o cursor em todos os desenhos abertos e nos que abrirem.</summary>
    public static void Ligar(Sonda sonda)
    {
        _sonda = sonda;
        if (!_ouvindo)
        {
            _ouvindo = true;
            AcApp.DocumentManager.DocumentCreated += AoAbrir;
            AcApp.DocumentManager.DocumentToBeDeactivated += AoSair;
            AcApp.DocumentManager.DocumentToBeDestroyed += AoFechar;
            AcApp.DocumentManager.DocumentActivated += AoAbrir;
        }

        foreach (Document doc in AcApp.DocumentManager)
            Acompanhar(doc);
    }

    public static void Desligar()
    {
        _sonda = null;
        Limpar();
        if (_ouvindo)
        {
            _ouvindo = false;
            AcApp.DocumentManager.DocumentCreated -= AoAbrir;
            AcApp.DocumentManager.DocumentToBeDeactivated -= AoSair;
            AcApp.DocumentManager.DocumentToBeDestroyed -= AoFechar;
            AcApp.DocumentManager.DocumentActivated -= AoAbrir;
        }

        foreach (Document doc in Ligados)
            Soltar(doc);
        Ligados.Clear();
    }

    private static void AoAbrir(object? sender, DocumentCollectionEventArgs e) => Acompanhar(e.Document);

    /// <summary>A linha e do desenho atual: sai da tela antes de trocar de desenho.</summary>
    private static void AoSair(object? sender, DocumentCollectionEventArgs e) => Limpar();

    private static void AoFechar(object? sender, DocumentCollectionEventArgs e)
    {
        Limpar();
        if (e.Document is not null && Ligados.Remove(e.Document))
            Soltar(e.Document);
    }

    private static void Soltar(Document doc)
    {
        try
        {
            doc.Editor.PointMonitor -= AoMover;
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag("Viario", "Corte ao vivo: " + ex.Message);
        }
    }

    private static void Acompanhar(Document? doc)
    {
        if (doc is null || !Ligados.Add(doc))
            return;
        try
        {
            doc.Editor.PointMonitor += AoMover;
        }
        catch (System.Exception ex)
        {
            Ligados.Remove(doc);
            PluginLog.Aviso("Viario", "Corte ao vivo nao ligado: " + ex.Message);
        }
    }

    private static double Variavel(string nome) => Convert.ToDouble(AcApp.GetSystemVariable(nome), CultureInfo.InvariantCulture);

    private static void AoMover(object sender, PointMonitorEventArgs e)
    {
        try
        {
            Document doc = ((Editor)sender).Document;
            if (_sonda is null || !doc.Database.TileMode || Variavel("CMDACTIVE") != 0)
            {
                Limpar();
                return;
            }

            // Ponto cru: o Object Snap nao puxa o corte para outra via.
            Point3d w = e.Context.RawPoint;
            double margem = Math.Max(1.0, Variavel("VIEWSIZE") / 100.0);
            if (_sonda(doc, new V2(w.X, w.Y), margem) is not (V2 de, V2 ate))
            {
                Limpar();
                return;
            }

            Marcar(new Point3d(de.X, de.Y, 0), new Point3d(ate.X, ate.Y, 0));
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag("Viario", "Corte ao vivo: " + ex.Message);
        }
    }

    private static void Marcar(Point3d de, Point3d ate)
    {
        if (_linha is null)
        {
            _linha = new AcadDb.Line(de, ate) { ColorIndex = Cor };
            TransientManager.CurrentTransientManager.AddTransient(_linha, TransientDrawingMode.DirectTopmost, 128, Vps);
            return;
        }

        if (_linha.StartPoint.IsEqualTo(de) && _linha.EndPoint.IsEqualTo(ate))
            return;
        _linha.StartPoint = de;
        _linha.EndPoint = ate;
        TransientManager.CurrentTransientManager.UpdateTransient(_linha, Vps);
    }

    /// <summary>Tira a linha do corte da tela.</summary>
    public static void Limpar()
    {
        if (_linha is null)
            return;
        try
        {
            TransientManager.CurrentTransientManager.EraseTransient(_linha, Vps);
        }
        catch (System.Exception ex)
        {
            PluginLog.Diag("Viario", "Corte ao vivo: " + ex.Message);
        }

        _linha.Dispose();
        _linha = null;
    }
}
