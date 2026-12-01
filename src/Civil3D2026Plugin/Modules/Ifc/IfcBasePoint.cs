using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Civil3D2026Plugin.Modules.Ifc;

/// <summary>
/// Ponto base no .ifc exportado (pedido do Heyvid em 01/12/2026: "o ifc ja sai corrigido"). A extensao da Autodesk
/// ja grava o IfcMapConversion com o "IFC Project Base Point" do desenho (comando Set IFC Base Point), mas:
///  - o SRC sai como 'WKT' com EPSG 'Unknown' (Revit/Navisworks/ACC nao reconhecem);
///  - o ponto base so existe como IfcAnnotation sem geometria, invisivel nos visualizadores.
/// Aqui: o IfcProjectedCRS passa a EPSG (padrao 31983, SIRGAS 2000 / UTM 23S) e entra um marcador vermelho
/// "PONTO BASE" (piramide invertida com a ponta no ponto, haste de 6 m e cruz de 6 m no chao) com o property set
/// FDX_PontoBase. Mesmo padrao do ajuste feito a mao nos IFCs do Afonso Vaz de Melo e do Sinfronio (23 e 26/11/2026).
/// So texto (sem AutoCAD): nenhuma entidade existente sai ou muda de numero; as novas entram antes do ENDSEC.
/// Rodar de novo no mesmo arquivo nao duplica o marcador.
/// </summary>
internal static class IfcBasePoint
{
    internal sealed class Result
    {
        public bool Georeferenced;
        public bool MarkerAdded;
        public bool MarkerExisted;
        public bool CrsChanged;
        public double E, N, Z;
        public double? Lat, Lon;
        public string CrsName = "";
        public List<string> Notes = new();
    }

    private static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    private static readonly Regex EntityLine = new(@"^#(\d+)\s*=\s*([A-Z0-9_]+)\s*\(", RegexOptions.Compiled);

    /// <summary>Nome e descricao do SRC pelo codigo EPSG (SIRGAS 2000 / UTM 17S a 25S, as do Brasil; outro codigo = so o numero).</summary>
    public static (string Name, string Description, string Datum, string Projection, string Zone) Crs(string epsg)
    {
        string code = (epsg ?? "").Trim();
        if (code.StartsWith("EPSG:", StringComparison.OrdinalIgnoreCase))
            code = code.Substring(5).Trim();
        if (int.TryParse(code, NumberStyles.Integer, IC, out int n) && n >= 31977 && n <= 31985)
        {
            int zone = n - 31960;
            return ($"EPSG:{n}", $"SIRGAS 2000 / UTM zone {zone}S", "SIRGAS2000", "UTM", $"{zone}S");
        }
        return ("EPSG:" + code, "", "", "", "");
    }

    /// <summary>Descricao curta do SRC em portugues (para o resumo e o property set).</summary>
    public static string CrsLabel(string epsg)
    {
        (string name, _, _, _, string zone) = Crs(epsg);
        return zone.Length > 0 ? $"SIRGAS 2000 / UTM {zone} ({name})" : name;
    }

    public static Result Apply(ref string text, string epsg, bool addMarker)
    {
        var r = new Result();
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        List<string> lines = text.Split(new[] { nl }, StringSplitOptions.None).ToList();
        var index = new Dictionary<int, int>();
        var type = new Dictionary<int, string>();
        for (int i = 0; i < lines.Count; i++)
        {
            Match m = EntityLine.Match(lines[i]);
            if (!m.Success)
                continue;
            int id = int.Parse(m.Groups[1].Value, IC);
            index[id] = i;
            type[id] = m.Groups[2].Value;
        }
        int First(string t) => type.Where(kv => kv.Value == t).Select(kv => kv.Key).DefaultIfEmpty(0).Min();
        List<string> Args(int id) => SplitArgs(lines[index[id]]);

        int map = First("IFCMAPCONVERSION");
        if (map == 0)
        {
            r.Notes.Add("Ponto base: o IFC saiu sem georreferenciamento (IfcMapConversion). Rode o Set IFC Base Point no desenho e exporte de novo.");
            return r;
        }
        r.Georeferenced = true;
        List<string> ma = Args(map);
        r.E = Num(ma.ElementAtOrDefault(2));
        r.N = Num(ma.ElementAtOrDefault(3));
        r.Z = Num(ma.ElementAtOrDefault(4));

        // Latitude/longitude que a propria extensao grava no property set "Coordinate Reference System".
        foreach (int id in type.Where(kv => kv.Value == "IFCPROPERTYSINGLEVALUE").Select(kv => kv.Key))
        {
            string l = lines[index[id]];
            if (l.Contains("'Project Base Point Latitude'", StringComparison.Ordinal))
                r.Lat = Num(Inner(Args(id).ElementAtOrDefault(2)));
            else if (l.Contains("'Project Base Point Longitude'", StringComparison.Ordinal))
                r.Lon = Num(Inner(Args(id).ElementAtOrDefault(2)));
        }

        if (r.Lat is double la && r.Lon is double lo && (la < -35 || la > 7 || lo < -75 || lo > -28))
            r.Notes.Add($"Ponto base: latitude/longitude do IFC ({la.ToString("0.####", IC)}, {lo.ToString("0.####", IC)}) fora do Brasil. Confira o sistema de coordenadas do desenho (Drawing Settings > Units and Zone).");

        // SRC: todos os IfcProjectedCRS citados pelas IfcMapConversion (o 3D e, quando ha anotacao, o 2D).
        (string crsName, string crsDesc, string datum, string proj, string zone) = Crs(epsg);
        r.CrsName = crsName;
        string code = crsName.Substring(5);
        var crsIds = type.Where(kv => kv.Value == "IFCMAPCONVERSION")
            .Select(kv => Args(kv.Key).ElementAtOrDefault(1) ?? "")
            .Where(a => a.StartsWith("#", StringComparison.Ordinal))
            .Select(a => int.Parse(a.Substring(1), IC)).Distinct().ToList();
        foreach (int crs in crsIds)
        {
            if (!index.ContainsKey(crs) || type[crs] != "IFCPROJECTEDCRS")
                continue;
            List<string> ca = Args(crs);
            string unit = ca.Count >= 7 ? ca[6] : "$";
            string nlLine = $"#{crs}= IFCPROJECTEDCRS('{crsName}',{Opt(crsDesc)},{Opt(datum)},$,{Opt(proj)},{Opt(zone)},{unit});";
            if (lines[index[crs]] != nlLine)
            {
                lines[index[crs]] = nlLine;
                r.CrsChanged = true;
            }
        }
        foreach (int id in type.Where(kv => kv.Value == "IFCPROPERTYSINGLEVALUE").Select(kv => kv.Key))
        {
            string l = lines[index[id]];
            if (l.Contains("'Coordinate Reference System EPSG'", StringComparison.Ordinal))
                lines[index[id]] = $"#{id}= IFCPROPERTYSINGLEVALUE('Coordinate Reference System EPSG',$,IFCIDENTIFIER('{code}'),$);";
        }

        if (!addMarker)
        {
            text = string.Join(nl, lines);
            return r;
        }
        if (lines.Any(l => l.Contains("'FDX_PontoBase'", StringComparison.Ordinal)))
        {
            r.MarkerExisted = true;
            text = string.Join(nl, lines);
            return r;
        }

        // Onde pendurar o marcador: IfcSite (contencao e posicionamento), subcontexto Body do contexto 3D.
        int site = First("IFCSITE");
        if (site == 0)
        {
            r.Notes.Add("Ponto base: IfcSite não encontrado; marcador não incluído.");
            text = string.Join(nl, lines);
            return r;
        }
        string sitePlacement = Args(site).ElementAtOrDefault(5) ?? "$";
        string ctx3d = ma.ElementAtOrDefault(0) ?? "$";
        int body = type.Where(kv => kv.Value == "IFCGEOMETRICREPRESENTATIONSUBCONTEXT")
            .Select(kv => kv.Key).OrderBy(k => k)
            .FirstOrDefault(k => { List<string> a = Args(k); return a.ElementAtOrDefault(0) == "'Body'" && a.ElementAtOrDefault(6) == ctx3d; });
        string ctx = body != 0 ? "#" + body.ToString(IC) : ctx3d;
        int project = First("IFCPROJECT");
        string owner = project != 0 ? Args(project).ElementAtOrDefault(1) ?? "$" : "$";

        int next = index.Keys.DefaultIfEmpty(0).Max() + 1;
        int Id() => next++;
        var add = new List<string>();
        var faces = new List<int>();
        void Solid(string points, string tris)
        {
            int pl = Id(), fs = Id();
            add.Add($"#{pl}= IFCCARTESIANPOINTLIST3D(({points}),$);");
            add.Add($"#{fs}= IFCTRIANGULATEDFACESET(#{pl},$,.T.,({tris}),$);");
            faces.Add(fs);
        }
        const string Box = "(1,3,2),(1,4,3),(5,6,7),(5,7,8),(1,2,6),(1,6,5),(2,3,7),(2,7,6),(3,4,8),(3,8,7),(4,1,5),(4,5,8)";
        // Piramide invertida: ponta no ponto base, base 1,2 x 1,2 m a 1,5 m de altura.
        Solid("(0.,0.,0.),(-0.6,-0.6,1.5),(0.6,-0.6,1.5),(0.6,0.6,1.5),(-0.6,0.6,1.5)", "(1,3,2),(1,4,3),(1,5,4),(1,2,5),(2,3,4),(2,4,5)");
        // Haste de 1,5 a 6,0 m.
        Solid("(-0.05,-0.05,1.5),(0.05,-0.05,1.5),(0.05,0.05,1.5),(-0.05,0.05,1.5),(-0.05,-0.05,6.),(0.05,-0.05,6.),(0.05,0.05,6.),(-0.05,0.05,6.)", Box);
        // Cruz no chao, 6 m em cada direcao.
        Solid("(-3.,-0.08,0.),(3.,-0.08,0.),(3.,0.08,0.),(-3.,0.08,0.),(-3.,-0.08,0.05),(3.,-0.08,0.05),(3.,0.08,0.05),(-3.,0.08,0.05)", Box);
        Solid("(-0.08,-3.,0.),(0.08,-3.,0.),(0.08,3.,0.),(-0.08,3.,0.),(-0.08,-3.,0.05),(0.08,-3.,0.05),(0.08,3.,0.05),(-0.08,3.,0.05)", Box);
        int colour = Id(), shading = Id(), style = Id();
        add.Add($"#{colour}= IFCCOLOURRGB('PONTO BASE',1.,0.,0.);");
        add.Add($"#{shading}= IFCSURFACESTYLESHADING(#{colour},0.);");
        add.Add($"#{style}= IFCSURFACESTYLE('PONTO BASE',.BOTH.,(#{shading}));");
        foreach (int f in faces)
            add.Add($"#{Id()}= IFCSTYLEDITEM(#{f},(#{style}),$);");
        int rep = Id(), shape = Id(), pt = Id(), ax = Id(), lp = Id(), proxy = Id(), rel = Id();
        add.Add($"#{rep}= IFCSHAPEREPRESENTATION({ctx},'Body','Tessellation',({string.Join(",", faces.Select(f => "#" + f.ToString(IC)))}));");
        add.Add($"#{shape}= IFCPRODUCTDEFINITIONSHAPE($,$,(#{rep}));");
        add.Add($"#{pt}= IFCCARTESIANPOINT((0.,0.,0.));");
        add.Add($"#{ax}= IFCAXIS2PLACEMENT3D(#{pt},$,$);");
        add.Add($"#{lp}= IFCLOCALPLACEMENT({sitePlacement},#{ax});");
        string crsLabel = CrsLabel(epsg);
        string desc = $"E={F3(r.E)} N={F3(r.N)} Z={F3(r.Z)} ({(zone.Length > 0 ? "SIRGAS 2000 / UTM " + zone : crsName)})";
        add.Add($"#{proxy}= IFCBUILDINGELEMENTPROXY('{NewGuid()}',{owner},'PONTO BASE','{Encode(desc)}','PONTO BASE',#{lp},#{shape},'PB',.USERDEFINED.);");
        add.Add($"#{rel}= IFCRELCONTAINEDINSPATIALSTRUCTURE('{NewGuid()}',{owner},'PONTO BASE',$,(#{proxy}),#{site});");
        var props = new List<string>
        {
            $"'Designacao',$,IFCLABEL('PONTO BASE DO PROJETO'),$",
            $"'Coordenada E (m)',$,IFCLENGTHMEASURE({F4(r.E)}),$",
            $"'Coordenada N (m)',$,IFCLENGTHMEASURE({F4(r.N)}),$",
            $"'{Encode("Elevação (m)")}',$,IFCLENGTHMEASURE({F4(r.Z)}),$",
            "'Coordenada local X,Y,Z',$,IFCLABEL('0,0,0'),$",
            $"'{Encode("Sistema de referência")}',$,IFCLABEL('{Encode(crsLabel)}'),$"
        };
        if (r.Lat is double lat)
            props.Add($"'Latitude (graus)',$,IFCREAL({Real(lat)}),$");
        if (r.Lon is double lon)
            props.Add($"'Longitude (graus)',$,IFCREAL({Real(lon)}),$");
        props.Add($"'{Encode("Observação")}',$,IFCTEXT('{Encode("Toda a geometria do IFC está em coordenadas locais relativas a este ponto. Ponta da pirâmide = ponto base.")}'),$");
        var propIds = new List<int>();
        foreach (string p in props)
        {
            int pid = Id();
            propIds.Add(pid);
            add.Add($"#{pid}= IFCPROPERTYSINGLEVALUE({p});");
        }
        int pset = Id(), relp = Id();
        add.Add($"#{pset}= IFCPROPERTYSET('{NewGuid()}',{owner},'FDX_PontoBase',$,({string.Join(",", propIds.Select(x => "#" + x.ToString(IC)))}));");
        add.Add($"#{relp}= IFCRELDEFINESBYPROPERTIES('{NewGuid()}',{owner},$,$,(#{proxy}),#{pset});");

        int endData = lines.FindLastIndex(l => l.Trim() == "ENDSEC;");
        if (endData < 0)
        {
            r.Notes.Add("Ponto base: fim da seção DATA não encontrado; marcador não incluído.");
            text = string.Join(nl, lines);
            return r;
        }
        lines.InsertRange(endData, add);
        r.MarkerAdded = true;
        text = string.Join(nl, lines);
        return r;
    }

    /// <summary>Argumentos de primeiro nivel da entidade (texto cru de cada um).</summary>
    internal static List<string> SplitArgs(string line)
    {
        var list = new List<string>();
        int open = line.IndexOf('(', line.IndexOf('='));
        if (open < 0)
            return list;
        int depth = 0;
        bool str = false;
        var sb = new StringBuilder();
        for (int i = open + 1; i < line.Length; i++)
        {
            char c = line[i];
            if (str)
            {
                sb.Append(c);
                if (c == '\'')
                {
                    if (i + 1 < line.Length && line[i + 1] == '\'')
                        sb.Append(line[++i]);
                    else
                        str = false;
                }
                continue;
            }
            if (c == '\'')
            {
                str = true;
                sb.Append(c);
            }
            else if (c == '(')
            {
                depth++;
                sb.Append(c);
            }
            else if (c == ')')
            {
                if (depth == 0)
                {
                    list.Add(sb.ToString().Trim());
                    return list;
                }
                depth--;
                sb.Append(c);
            }
            else if (c == ',' && depth == 0)
            {
                list.Add(sb.ToString().Trim());
                sb.Clear();
            }
            else
            {
                sb.Append(c);
            }
        }
        list.Add(sb.ToString().Trim());
        return list;
    }

    /// <summary>IFCPLANEANGLEMEASURE(-19.98) -> -19.98.</summary>
    private static string Inner(string? typed)
    {
        if (typed is null)
            return "";
        int a = typed.IndexOf('('), b = typed.LastIndexOf(')');
        return a >= 0 && b > a ? typed.Substring(a + 1, b - a - 1) : typed;
    }

    private static double Num(string? s) =>
        double.TryParse(s, NumberStyles.Float, IC, out double v) ? v : 0;

    private static string Opt(string s) => s.Length == 0 ? "$" : "'" + Encode(s) + "'";

    private static string F3(double v) => v.ToString("0.000", IC);

    private static string F4(double v) => v.ToString("0.0000", IC);

    /// <summary>Real STEP sem perder digitos (sempre com ponto decimal).</summary>
    private static string Real(double v)
    {
        string s = v.ToString("R", IC);
        return s.Contains('.') || s.Contains('E') ? s : s + ".0";
    }

    /// <summary>Texto STEP: aspas dobradas e caracteres fora do ASCII como \X2\hhhh\X0\.</summary>
    internal static string Encode(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (ch == '\'')
                sb.Append("''");
            else if (ch == '\\')
                sb.Append("\\\\");
            else if (ch < 32 || ch > 126)
                sb.Append("\\X2\\").Append(((int)ch).ToString("X4", IC)).Append("\\X0\\");
            else
                sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>GUID novo no formato do IFC (22 caracteres, base 64 do padrao).</summary>
    internal static string NewGuid()
    {
        const string C = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz_$";
        byte[] b = Guid.NewGuid().ToByteArray();
        var n = new System.Numerics.BigInteger(b.Concat(new byte[] { 0 }).ToArray());
        var r = new char[22];
        for (int i = 21; i >= 0; i--)
        {
            r[i] = C[(int)(n % 64)];
            n /= 64;
        }
        return new string(r);
    }
}
