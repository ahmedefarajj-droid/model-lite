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
                    lines.Add(LinkScanner.IdValue(d.OwnerViewId) + "\t" + LinkScanner.IdValue(d.GetTypeId()) + "\t" +
                              P(l.Origin) + "\t" + P(l.Direction) + "\t" + string.Join("|", refs));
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
                    if (nd != null) made++; else failed++;
                }
                catch { failed++; }
            }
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
