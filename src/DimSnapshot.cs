// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.Revit.DB;

namespace ModelLite
{
    // Remembers dimensions that hang on CAD inside families, so Restore can draw them again.
    // Saved as _dimensions.txt in the backup folder (one dimension per line, tab separated).
    public static class DimSnapshot
    {
        public const string FileName = "_dimensions.txt";
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        static bool IsCadStyle(Document doc, GeometryObject go, ElementId imp)
        {
            if (go == null) return false;
            ElementId sid = go.GraphicsStyleId;
            if (sid == null || sid == ElementId.InvalidElementId) return false;
            GraphicsStyle gs = doc.GetElement(sid) as GraphicsStyle;
            Category c = gs == null ? null : gs.GraphicsStyleCategory;
            if (c == null) return false;
            if (imp != null && (c.Id == imp || (c.Parent != null && c.Parent.Id == imp))) return true;
            string n = (c.Name ?? "").ToLowerInvariant() + "|" + (c.Parent != null ? (c.Parent.Name ?? "").ToLowerInvariant() : "");
            return n.Contains(".dwg") || n.Contains(".dxf") || n.Contains(".dgn");
        }

        // Linear dimensions in the project that use at least one CAD reference inside the given families.
        public static List<Dimension> FindAffected(Document doc, HashSet<long> familyIds)
        {
            ElementId imp = null;
            try { Category c = Category.GetCategory(doc, BuiltInCategory.OST_ImportObjectStyles); if (c != null) imp = c.Id; } catch { }
            List<Dimension> list = new List<Dimension>();
            foreach (Dimension d in new FilteredElementCollector(doc).OfClass(typeof(Dimension)).Cast<Dimension>())
            {
                try
                {
                    if (!(d.Curve is Line)) continue;
                    foreach (Reference r in d.References)
                    {
                        FamilyInstance fi = doc.GetElement(r.ElementId) as FamilyInstance;
                        if (fi == null || !familyIds.Contains(LinkScanner.IdValue(fi.Symbol.Family.Id))) continue;
                        GeometryObject go = null;
                        try { go = fi.GetGeometryObjectFromReference(r); } catch { }
                        if (IsCadStyle(doc, go, imp)) { list.Add(d); break; }
                    }
                }
                catch { }
            }
            return list;
        }

        public static int Save(Document doc, List<Dimension> dims, string folder)
        {
            List<string> lines = new List<string>();
            foreach (Dimension d in dims)
            {
                try
                {
                    Line l = (Line)d.Curve;
                    List<string> refs = new List<string>();
                    foreach (Reference r in d.References) refs.Add(r.ConvertToStableRepresentation(doc));
                    // text overrides (prefix, suffix, above, below, value override) so the new one looks the same
                    List<string> texts = new List<string>();
                    if (d.NumberOfSegments > 1)
                        foreach (DimensionSegment sg in d.Segments) texts.Add(T(sg.Prefix, sg.Suffix, sg.Above, sg.Below, sg.ValueOverride));
                    else
                        texts.Add(T(d.Prefix, d.Suffix, d.Above, d.Below, d.ValueOverride));
                    // where the text sits (if it was moved by hand) and the EQ setting
                    List<string> pos = new List<string>();
                    if (d.NumberOfSegments > 1) foreach (DimensionSegment sg in d.Segments) { try { pos.Add(P(sg.TextPosition)); } catch { pos.Add(""); } }
                    else { try { pos.Add(P(d.TextPosition)); } catch { pos.Add(""); } }
                    string eq = "";
                    try { eq = d.NumberOfSegments > 1 && d.AreSegmentsEqual ? "EQ" : ""; } catch { }
                    lines.Add(LinkScanner.IdValue(d.OwnerViewId) + "\t" + LinkScanner.IdValue(d.GetTypeId()) + "\t" +
                              P(l.Origin) + "\t" + P(l.Direction) + "\t" + string.Join("|", refs) + "\t" + string.Join("\u001e", texts) +
                              "\t" + string.Join(";", pos) + "\t" + eq);
                }
                catch { }
            }
            File.WriteAllLines(Path.Combine(folder, FileName), lines.ToArray(), Encoding.UTF8);
            return lines.Count;
        }

        // Draws the saved dimensions again (after the families are back WITH their CAD). Must run inside a transaction.
        public static void Restore(Document doc, string folder, out int made, out int skipped, out int failed)
        {
            made = skipped = failed = 0;
            string f = Path.Combine(folder, FileName);
            if (!File.Exists(f)) return;

            HashSet<string> existing = new HashSet<string>();
            foreach (Dimension d in new FilteredElementCollector(doc).OfClass(typeof(Dimension)).Cast<Dimension>())
            {
                try { existing.Add(Sig(LinkScanner.IdValue(d.OwnerViewId), d.References.Cast<Reference>().Select(r => r.ConvertToStableRepresentation(doc)))); }
                catch { }
            }

            foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
            {
                string[] p = line.Split('\t');
                if (p.Length < 5) continue;
                try
                {
                    long viewId = long.Parse(p[0], C);
                    string[] refs = p[4].Split('|');
                    if (existing.Contains(Sig(viewId, refs))) { skipped++; continue; }

                    View view = doc.GetElement(ToId(viewId)) as View;
                    DimensionType type = doc.GetElement(ToId(long.Parse(p[1], C))) as DimensionType;
                    if (view == null) { failed++; continue; }
                    ReferenceArray ra = new ReferenceArray();
                    foreach (string s in refs) ra.Append(Reference.ParseFromStableRepresentation(doc, s));
                    XYZ o = X(p[2]), dir = X(p[3]);
                    Line l = Line.CreateBound(o, o + dir);
                    Dimension nd = type != null ? doc.Create.NewDimension(view, l, ra, type) : doc.Create.NewDimension(view, l, ra);
                    if (nd != null)
                    {
                        made++;
                        if (p.Length >= 6) ApplyTexts(nd, p[5].Split('\u001e'));
                        if (p.Length >= 8 && p[7] == "EQ") { try { nd.AreSegmentsEqual = true; } catch { } }
                        if (p.Length >= 7) ApplyPositions(nd, p[6].Split(';'));
                    }
                    else failed++;
                }
                catch { failed++; }
            }
        }

        static string Esc(string v) { return (v ?? "").Replace("\u001f", " ").Replace("\u001e", " ").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }
        static string T(string pre, string suf, string above, string below, string val)
        {
            return Esc(pre) + "\u001f" + Esc(suf) + "\u001f" + Esc(above) + "\u001f" + Esc(below) + "\u001f" + Esc(val);
        }

        static void ApplyPositions(Dimension d, string[] pos)
        {
            try
            {
                if (d.NumberOfSegments > 1)
                {
                    int i = 0;
                    foreach (DimensionSegment sg in d.Segments)
                    {
                        if (i >= pos.Length) break;
                        string v = pos[i++];
                        if (v.Length > 0) { try { sg.TextPosition = X(v); } catch { } }
                    }
                }
                else if (pos.Length > 0 && pos[0].Length > 0) { try { d.TextPosition = X(pos[0]); } catch { } }
            }
            catch { }
        }

        static void ApplyTexts(Dimension d, string[] texts)
        {
            try
            {
                if (d.NumberOfSegments > 1)
                {
                    int i = 0;
                    foreach (DimensionSegment sg in d.Segments)
                    {
                        if (i >= texts.Length) break;
                        string[] t = texts[i++].Split('\u001f');
                        if (t.Length < 5) continue;
                        try { sg.Prefix = t[0]; sg.Suffix = t[1]; sg.Above = t[2]; sg.Below = t[3]; if (t[4].Length > 0) sg.ValueOverride = t[4]; } catch { }
                    }
                }
                else if (texts.Length > 0)
                {
                    string[] t = texts[0].Split('\u001f');
                    if (t.Length >= 5) { d.Prefix = t[0]; d.Suffix = t[1]; d.Above = t[2]; d.Below = t[3]; if (t[4].Length > 0) d.ValueOverride = t[4]; }
                }
            }
            catch { }
        }

        static string Sig(long view, IEnumerable<string> refs)
        {
            return view + "#" + string.Join("|", refs.OrderBy(x => x, StringComparer.Ordinal));
        }

        static ElementId ToId(long v)
        {
#if R2024_OR_GREATER
            return new ElementId(v);
#else
            return new ElementId((int)v);
#endif
        }

        static string P(XYZ v) { return v.X.ToString("R", C) + "," + v.Y.ToString("R", C) + "," + v.Z.ToString("R", C); }
        static XYZ X(string s)
        {
            string[] a = s.Split(',');
            return new XYZ(double.Parse(a[0], C), double.Parse(a[1], C), double.Parse(a[2], C));
        }
    }
}
