using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.EditorInput;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Civil3D2026Plugin.Modules.FeatureLines;

/// <summary>
/// Marcas de ponto de feature line iguais as do preview do C3DWEEDFEATURES (aprovado pelo Heyvid em 10/12/2026 como
/// "identico ao do Civil"): triangulo (raio 20 px) no PI, circulo (raio 14 px) no ponto de elevacao, tamanho fixo na
/// tela. Aqui cada marca tem a sua cor e ha linhas de ligacao opcionais (a feature line desenhada dentro do perfil).
/// </summary>
internal sealed class FeaturePointGlyphs : Transient
{
    internal readonly record struct Mark(Point3d Position, bool IsPi, short Color);

    internal readonly record struct Link(Point3d From, Point3d To, short Color);

    private readonly IntegerCollection _vps = new();
    private List<Mark> _marks = new();
    private List<Link> _links = new();
    private bool _shown;

    public void Set(List<Mark> marks, List<Link> links)
    {
        _marks = marks;
        _links = links;
    }

    public void Show()
    {
        if (_shown)
            return;
        TransientManager.CurrentTransientManager.AddTransient(this, TransientDrawingMode.DirectTopmost, 128, _vps);
        _shown = true;
    }

    public void Refresh()
    {
        if (!_shown)
            return;
        try
        {
            TransientManager.CurrentTransientManager.UpdateTransient(this, _vps);
            AcApp.UpdateScreen();
        }
        catch
        {
            // sem tela (accoreconsole) ou desenho fechando
        }
    }

    public void Close()
    {
        if (_shown)
        {
            _shown = false;
            try
            {
                TransientManager.CurrentTransientManager.EraseTransient(this, _vps);
                AcApp.UpdateScreen();
            }
            catch
            {
                // desenho ja fechado
            }
        }

        Dispose();
    }

    protected override int SubSetAttributes(DrawableTraits traits) => 0;

    protected override bool SubWorldDraw(WorldDraw wd) => false;

    protected override void SubViewportDraw(ViewportDraw vd)
    {
        try
        {
            List<Mark> marks = _marks;
            List<Link> links = _links;
            Matrix3d e2w = vd.Viewport.EyeToWorldTransform;
            Vector3d right = Vector3d.XAxis.TransformBy(e2w).GetNormal();
            Vector3d up = Vector3d.YAxis.TransformBy(e2w).GetNormal();
            Vector3d normal = Vector3d.ZAxis.TransformBy(e2w).GetNormal();
            using var pts = new Point3dCollection();
            foreach (Link l in links)
            {
                vd.SubEntityTraits.Color = l.Color;
                pts.Clear();
                pts.Add(l.From);
                pts.Add(l.To);
                vd.Geometry.Polyline(pts, normal, IntPtr.Zero);
            }

            double unit = -1;
            foreach (Mark m in marks)
            {
                Point3d p = m.Position;
                if (unit < 0)
                {
                    double px = vd.Viewport.GetNumPixelsInUnitSquare(p).X;
                    unit = px > 1e-12 ? 1.0 / px : 1;
                }

                vd.SubEntityTraits.Color = m.Color;
                if (m.IsPi)
                {
                    double r = 20 * unit;
                    pts.Clear();
                    pts.Add(p + (up * r));
                    pts.Add(p - (up * (r * 0.5)) - (right * (r * 0.866)));
                    pts.Add(p - (up * (r * 0.5)) + (right * (r * 0.866)));
                    pts.Add(p + (up * r));
                    vd.Geometry.Polyline(pts, normal, IntPtr.Zero);
                }
                else
                {
                    vd.Geometry.Circle(p, 14 * unit, normal);
                }
            }
        }
        catch
        {
            // o preview nunca derruba o Civil
        }
    }
}
