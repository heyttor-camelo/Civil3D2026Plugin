using Autodesk.AutoCAD.Runtime;
using Civil3D2026Plugin.Modules.Viario;

// Na DLL inteira o plugin ja declara as classes de comando dele, e ai o AutoCAD so ve as declaradas.
[assembly: CommandClass(typeof(Teste3D))]
[assembly: CommandClass(typeof(TesteSuper))]
[assembly: CommandClass(typeof(TesteSurface))]
[assembly: CommandClass(typeof(TestePontos))]
[assembly: CommandClass(typeof(TesteGreide))]
[assembly: CommandClass(typeof(Painel3D))]
[assembly: CommandClass(typeof(Arraste))]
[assembly: CommandClass(typeof(SondaEventos))]
