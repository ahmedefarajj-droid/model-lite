// Model Lite - Created by Ahmed Abdelmoniem and Ahmed Elsayed
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace ModelLite
{
    // 3D Box: opens YOUR personal 3D view ({3D - username}, same view Revit's BX uses)
    // with a section box set BEFORE it is drawn, so Revit only draws what is inside.
    [Transaction(TransactionMode.Manual)]
    public class Box3DCommand : IExternalCommand
    {
        const double M = 3.28084; // feet per metre

        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = data.Application.ActiveUIDocument;
                if (uidoc == null) return Result.Cancelled;
                Document doc = uidoc.Document;
                View active = doc.ActiveView;
                ICollection<ElementId> sel = uidoc.Selection.GetElementIds();
                ViewPlan plan = active as ViewPlan;
                bool canPlan = plan != null && plan.GenLevel != null;
                bool canSel = sel.Count > 0;

                if (!canPlan && !canSel)
                {
                    Common.Info("Open a plan or select elements",
                        "3D Box works from:\n - a floor plan (uses its crop area, this level up to the next level), or\n - selected elements.");
                    return Result.Cancelled;
                }

                TaskDialog td = new TaskDialog(Common.Title);
                td.MainInstruction = "3D Box - what should the box cover?";
                td.MainContent = "Opens your personal 3D view with a section box. Revit only draws what is inside, so it opens faster.";
                if (canPlan) td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "This plan's area",
                    plan.GenLevel.Name + " up to the next level, inside the plan's crop region");
                if (canSel) td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Around the selected elements",
                    sel.Count + " element(s) + 1 m margin");
                td.VerificationText = "Also hide the links ticked in Open View Lite (temporary, not saved)";
                td.CommonButtons = TaskDialogCommonButtons.Cancel;
                td.FooterText = "Created by Ahmed Abdelmoniem and Ahmed Elsayed";
                TaskDialogResult res = td.Show();
                bool hideLinks = td.WasVerificationChecked();

                BoundingBoxXYZ box;
                if (res == TaskDialogResult.CommandLink1 && canPlan) box = FromPlan(doc, plan);
                else if (res == TaskDialogResult.CommandLink2 && canSel) box = FromSelection(doc, sel);
                else return Result.Cancelled;

                if (box == null)
                {
                    Common.Info("Couldn't build the box", "Could not read the area. Try selecting elements instead.");
                    return Result.Cancelled;
                }

                View3D v3;
                using (Transaction t = new Transaction(doc, "Model Lite - 3D Box"))
                {
                    t.Start();
                    v3 = GetMy3D(doc);
                    v3.SetSectionBox(box);
                    v3.IsSectionBoxActive = true;

                    if (hideLinks && v3.CanUseTemporaryVisibilityModes())
                    {
                        List<ElementId> ids = LinkChoice.IdsToHide(doc, v3);
                        if (ids.Count > 0)
                        {
                            try { v3.HideElementsTemporary(ids); LiteViewCommand.Active.Add(LiteViewCommand.Key(doc, v3)); }
                            catch { }
                        }
                    }
                    t.Commit();
                }

                uidoc.ActiveView = v3;
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                Common.Info("3D Box failed", ex.Message);
                return Result.Failed;
            }
        }

        static BoundingBoxXYZ FromPlan(Document doc, ViewPlan plan)
        {
            BoundingBoxXYZ crop = plan.CropBox;
            if (crop == null) return null;
            Transform tr = crop.Transform;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            foreach (double x in new double[] { crop.Min.X, crop.Max.X })
                foreach (double y in new double[] { crop.Min.Y, crop.Max.Y })
                {
                    XYZ p = tr.OfPoint(new XYZ(x, y, 0));
                    minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X);
                    minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y);
                }

            double z0 = plan.GenLevel.ProjectElevation;
            double next = double.MaxValue;
            foreach (Level l in new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>())
                if (l.ProjectElevation > z0 + 0.05 && l.ProjectElevation < next) next = l.ProjectElevation;
            if (next == double.MaxValue) next = z0 + 4 * M;

            BoundingBoxXYZ b = new BoundingBoxXYZ();
            b.Min = new XYZ(minX, minY, z0 - 0.5 * M);   // includes the slab under this level
            b.Max = new XYZ(maxX, maxY, next + 0.3 * M); // up to just above the next level
            return b;
        }

        static BoundingBoxXYZ FromSelection(Document doc, ICollection<ElementId> ids)
        {
            double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
            bool any = false;
            foreach (ElementId id in ids)
            {
                Element e = doc.GetElement(id);
                if (e == null) continue;
                BoundingBoxXYZ bb = e.get_BoundingBox(null);
                if (bb == null) continue;
                any = true;
                minX = Math.Min(minX, bb.Min.X); minY = Math.Min(minY, bb.Min.Y); minZ = Math.Min(minZ, bb.Min.Z);
                maxX = Math.Max(maxX, bb.Max.X); maxY = Math.Max(maxY, bb.Max.Y); maxZ = Math.Max(maxZ, bb.Max.Z);
            }
            if (!any) return null;
            double m = 1 * M;
            BoundingBoxXYZ b = new BoundingBoxXYZ();
            b.Min = new XYZ(minX - m, minY - m, minZ - m);
            b.Max = new XYZ(maxX + m, maxY + m, maxZ + m);
            return b;
        }

        // Uses {3D - username}, Revit's own per-user default 3D view. Creates it only if missing (like the 3D button does).
        static View3D GetMy3D(Document doc)
        {
            string name = "{3D - " + doc.Application.Username + "}";
            foreach (View3D v in new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>())
                if (!v.IsTemplate && !v.IsPerspective && v.Name == name) return v;

            ViewFamilyType vft = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
                .First(x => x.ViewFamily == ViewFamily.ThreeDimensional);
            View3D created = View3D.CreateIsometric(doc, vft.Id);
            try { created.Name = name; } catch { }
            return created;
        }
    }
}
