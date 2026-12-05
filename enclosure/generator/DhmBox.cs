using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

// DHM sensor-node enclosure generator.
// Model frame (mm): X/Y = PCB plane, centred on the PCB; +Y = PCB top edge (LED side);
// Z = up, base floor underside at Z = 0. PCB top surface at Z = 9.0.
public class DhmBox
{
    // ---- key dimensions (mm) ----
    const double WALL = 2.4, FLOOR = 2.4, LIDT = 2.4;
    const double PCB_HALF = 49.875;                 // 99.75 / 2
    const double IN_HALF = PCB_HALF + 1.0;          // 1 mm clearance -> 50.875
    const double OUT_HALF = IN_HALF + WALL;         // 53.275
    const double R_OUT = 3.4, R_IN = 1.0;
    // measured on the assembled board: parts reach 35.5 mm above AND 35.5 mm below the PCB
    // rev 6 (05/12/2026), from the printed test lid: the lid fits with its underside 29.48 mm above the PCB top
    // (caliper 33.48 mm = lid top to PCB underside, minus 2.4 lid and 1.6 PCB). Target total height 60.0 mm.
    const double TOTAL_H = 60.0, ABOVE = 29.48, PCB_T = 1.6;
    const double STANDOFF_H = TOTAL_H - LIDT - ABOVE - PCB_T - FLOOR;  // 24.12 under the PCB
    const double PCB_BOT = FLOOR + STANDOFF_H;                      // 26.52
    const double PCB_TOP = PCB_BOT + PCB_T;                         // 28.12
    const double BASE_H = PCB_TOP + ABOVE;                          // 57.6 wall top
    const double LID_TOP = BASE_H + LIDT;                           // 60.0
    const double LED_H = 8.6;                                       // 5 mm LED soldered flush: top 8.6 mm above PCB
    const double BTN_H = 4.3;                                       // 6x6 tact switch, 4.3 mm actuator
    const double HOLE = 47.875;                     // mounting-hole centres (95.75 pitch)

    // honeycomb: 3.0 mm across flats, 1.2 mm ribs
    const double HEX_F = 3.0, HEX_RIB = 1.2;

    SldWorks sw; MathUtility mu; ModelDoc2 doc; string outDir;
    public List<string> Log = new List<string>();
    void L(string s) { Log.Add(s); Console.WriteLine(s); }
    static double M(double mm) { return mm / 1000.0; }

    public DhmBox(string outputDir)
    {
        outDir = outputDir;
        sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application");
        mu = (MathUtility)sw.GetMathUtility();
    }

    // ---------------- document helpers ----------------
    void NewPart()
    {
        string tpl = sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        doc = (ModelDoc2)sw.NewDocument(tpl, 0, 0, 0);
        if (doc == null) throw new Exception("Could not create part from template " + tpl);
        doc.Extension.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swUnitSystem, 0, (int)swUnitSystem_e.swUnitSystem_MMGS);
        doc.SketchManager.DisplayWhenAdded = false;
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = false;
        doc.FeatureManager.EnableFeatureTree = false;
    }

    void FinishPart(string name)
    {
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = true;
        doc.FeatureManager.EnableFeatureTree = true;
        doc.ForceRebuild3(false);
        doc.ShowNamedView2("*Isometric", 7);
        doc.ViewZoomtofit2();
        int e = 0, w = 0;
        string prt = System.IO.Path.Combine(outDir, name + ".SLDPRT");
        bool ok = doc.Extension.SaveAs(prt, 0, 1, null, ref e, ref w);
        L("Saved " + prt + " ok=" + ok + " err=" + e);
        // STL export (binary, mm, fine)
        sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSTLBinaryFormat, true);
        sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits, (int)swLengthUnit_e.swMM);
        sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSTLQuality, (int)swSTLQuality_e.swSTLQuality_Fine);
        sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSTLDontTranslateToPositive, true);
        string stl = System.IO.Path.Combine(outDir, name + ".STL");
        ok = doc.Extension.SaveAs(stl, 0, 3, null, ref e, ref w);
        L("Exported " + stl + " ok=" + ok + " err=" + e);
        L(name + " volume = " + (Volume() * 1e9).ToString("F0") + " mm^3, mass(PETG 1.27 g/cc) ~ " + (Volume() * 1e9 * 1.27e-3).ToString("F1") + " g");
    }

    double Volume()
    {
        doc.ForceRebuild3(false);
        object o = doc.Extension.CreateMassProperty();
        if (o == null) return 0;
        return ((MassProperty)o).Volume;
    }

    double[] Box()
    {
        object o = ((PartDoc)doc).GetPartBox(true);
        if (o == null) return null;
        return (double[])o;
    }

    Feature LastFeature() { return (Feature)doc.FeatureByPositionReverse(0); }

    bool Sel(string name, string type)
    {
        return doc.Extension.SelectByID2(name, type, 0, 0, 0, false, 0, null, 0);
    }

    // ---------------- planes & sketches ----------------
    // Creates an offset plane from a default plane so that 'probe' (model mm) lies on it.
    string Plane(string basePlane, double dist, double[] probe)
    {
        foreach (bool flip in new bool[] { false, true })
        {
            doc.ClearSelection2(true);
            Sel(basePlane, "PLANE");
            int c = (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Distance;
            if (flip) c |= (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_OptionFlip;
            object rp = doc.FeatureManager.InsertRefPlane(c, M(dist), 0, 0, 0, 0);
            if (rp == null) continue;
            Feature f = LastFeature();
            string nm = f.Name;
            // probe: signed distance of the probe point from the new plane
            MathTransform t = (MathTransform)((RefPlane)rp).Transform;
            double[] a = (double[])t.ArrayData;
            MathVector nz = (MathVector)mu.CreateVector(new double[] { 0, 0, 1 });
            double[] n = (double[])((MathVector)nz.MultiplyTransform(t)).ArrayData;
            double d = (M(probe[0]) - a[9]) * n[0] + (M(probe[1]) - a[10]) * n[1] + (M(probe[2]) - a[11]) * n[2];
            if (Math.Abs(d) < 1e-7) { L("Plane " + nm + " ok (" + basePlane + " +" + dist + ", flip=" + flip + ")"); return nm; }
            doc.ClearSelection2(true);
            f.Select2(false, 0); doc.Extension.DeleteSelection2(0);
        }
        throw new Exception("Could not place plane " + basePlane + " " + dist);
    }

    void BeginSketch(string plane)
    {
        doc.ClearSelection2(true);
        if (!Sel(plane, "PLANE")) throw new Exception("Cannot select plane " + plane);
        doc.SketchManager.InsertSketch(true);
        doc.SketchManager.AddToDB = true;
    }

    string EndSketch()
    {
        doc.SketchManager.AddToDB = false;
        doc.SketchManager.InsertSketch(true);
        return LastFeature().Name;
    }

    double[] ToSketch(double x, double y, double z)
    {
        Sketch sk = doc.SketchManager.ActiveSketch;
        MathTransform t = (MathTransform)sk.ModelToSketchTransform;
        MathPoint p = (MathPoint)mu.CreatePoint(new double[] { M(x), M(y), M(z) });
        p = (MathPoint)p.MultiplyTransform(t);
        return (double[])p.ArrayData;
    }

    void Check(double[] s) { if (Math.Abs(s[2]) > 1e-7) throw new Exception("Point not on sketch plane (z=" + s[2] + ")"); }

    void Line(double[] a, double[] b) { doc.SketchManager.CreateLine(a[0], a[1], 0, b[0], b[1], 0); }

    // rounded rectangle centred on (cx,cy) in the plane at height z, plane given by axes ux/uy (model)
    void RoundRect(double cx, double cy, double z, double half, double r)
    {
        doc.SketchManager.AddToDB = true; // no snapping; rectangle is closed by construction
        double h = half;
        if (r <= 0)
        {
            double[] a = ToSketch(cx - h, cy - h, z), b = ToSketch(cx + h, cy + h, z); Check(a); Check(b);
            doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0);
        }
        else if (r > 0)
        {
            // plain rectangle; corners are rounded afterwards with a 3D fillet (FilletVertical)
            double[] a = ToSketch(cx - h, cy - h, z), b = ToSketch(cx + h, cy + h, z); Check(a); Check(b);
            doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0);
        }
        else
        {
            // closed rectangle, then sketch-fillet each corner point (macro-recorder style)
            double[] a = ToSketch(cx - h, cy - h, z), b = ToSketch(cx + h, cy + h, z); Check(a); Check(b);
            object[] segs = (object[])doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0);
            // the 4 distinct corner points of the rectangle
            List<SketchPoint> corners = new List<SketchPoint>();
            foreach (object o in segs)
            {
                SketchLine ln = o as SketchLine; if (ln == null) continue;
                foreach (SketchPoint p in new SketchPoint[] { (SketchPoint)ln.GetStartPoint2(), (SketchPoint)ln.GetEndPoint2() })
                {
                    bool dup = false;
                    foreach (SketchPoint q in corners) if (Math.Abs(q.X - p.X) < 1e-9 && Math.Abs(q.Y - p.Y) < 1e-9) dup = true;
                    if (!dup) corners.Add(p);
                }
            }
            if (corners.Count != 4) throw new Exception("rectangle has " + corners.Count + " corners");
            foreach (SketchPoint p in corners)
            {
                doc.ClearSelection2(true);
                if (!p.Select4(false, null)) throw new Exception("could not select rectangle corner");
                if (doc.SketchManager.CreateFillet(M(r), 1) == null) throw new Exception("sketch fillet failed");
            }
            doc.ClearSelection2(true);
        }
        doc.SketchManager.AddToDB = true;
    }

    // short (quarter) arc around centre c from p1 to p2; direction picked in sketch space
    void ArcC(double xc, double yc, double x1, double y1, double x2, double y2, double z)
    {
        double[] c = ToSketch(xc, yc, z), a = ToSketch(x1, y1, z), b = ToSketch(x2, y2, z);
        double cross = (a[0] - c[0]) * (b[1] - c[1]) - (a[1] - c[1]) * (b[0] - c[0]);
        short dir = (short)(cross > 0 ? 1 : -1);
        doc.SketchManager.CreateArc(c[0], c[1], 0, a[0], a[1], 0, b[0], b[1], 0, dir);
    }

    void Circle(double x, double y, double z, double dia)
    {
        double[] c = ToSketch(x, y, z); Check(c);
        doc.SketchManager.CreateCircleByRadius(c[0], c[1], 0, M(dia / 2));
    }

    void RectXY(double x1, double y1, double x2, double y2, double z)
    {
        doc.SketchManager.AddToDB = true;
        double[] a = ToSketch(x1, y1, z), b = ToSketch(x2, y2, z); Check(a); Check(b);
        doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0);
        doc.SketchManager.AddToDB = true;
    }

    // hexagon centred at model point c, one vertex in direction 'up' (unit model vector)
    void Hex(double[] c, double[] up)
    {
        double R = HEX_F / Math.Sqrt(3.0);
        double[] s = ToSketch(c[0], c[1], c[2]); Check(s);
        double[] v = ToSketch(c[0] + up[0] * R, c[1] + up[1] * R, c[2] + up[2] * R);
        doc.SketchManager.CreatePolygon(s[0], s[1], 0, v[0], v[1], 0, 6, false);
    }

    // honeycomb filling a rectangle [u1,u2]x[v1,v2] in a plane; pos(u,v) maps to model; vertices point along +v
    int Honeycomb(double u1, double u2, double v1, double v2, Func<double, double, double[]> pos, double[] upDir)
    {
        double R = HEX_F / Math.Sqrt(3.0);
        double du = HEX_F + HEX_RIB, dv = du * Math.Sqrt(3.0) / 2.0;
        int n = 0, row = 0;
        for (double v = v1 + R; v <= v2 - R + 1e-9; v += dv, row++)
        {
            double off = (row % 2 == 0) ? 0 : du / 2;
            for (double u = u1 + HEX_F / 2 + off; u <= u2 - HEX_F / 2 + 1e-9; u += du)
            {
                Hex(pos(u, v), upDir); n++;
            }
        }
        return n;
    }

    // ---------------- features with direction verification ----------------
    // Extrude the sketch; accept direction only if volume grows and the part stays inside [zlo,zhi].
    void Extrude(string sketch, double depth, double zlo, double zhi, string label)
    {
        double v0 = Volume();
        foreach (bool dir in new bool[] { false, true })
        {
            doc.ClearSelection2(true); Sel(sketch, "SKETCH");
            Feature f = doc.FeatureManager.FeatureExtrusion3(true, false, dir,
                (int)swEndConditions_e.swEndCondBlind, 0, M(depth), 0,
                false, false, false, false, 0, 0, false, false, false, false,
                true, true, true, (int)swStartConditions_e.swStartSketchPlane, 0, false);
            if (f == null) { L("    (extrude dir=" + dir + " returned null)"); continue; }
            double v1 = Volume(); double[] b = Box();
            bool inside = b != null && b[2] > M(zlo) - 1e-6 && b[5] < M(zhi) + 1e-6;
            if (b != null) L("    (dir=" + dir + " dV=" + ((v1 - v0) * 1e9).ToString("F0") + " z=" + (b[2] * 1000).ToString("F2") + ".." + (b[5] * 1000).ToString("F2") + ")");
            if (v1 > v0 + 1e-12 && inside) { L("  + " + label + " (" + ((v1 - v0) * 1e9).ToString("F0") + " mm^3)"); return; }
            doc.EditUndo2(1);
        }
        throw new Exception("Extrude failed: " + label);
    }

    // Cut the sketch; through-all if depth<=0. Accept direction only if volume drops.
    // returns the direction flag that worked
    bool Cut(string sketch, double depth, string label, bool required) { return Cut(sketch, depth, label, required, null); }

    bool Cut(string sketch, double depth, string label, bool required, bool? onlyDir)
    {
        double v0 = Volume();
        int t = depth > 0 ? (int)swEndConditions_e.swEndCondBlind : (int)swEndConditions_e.swEndCondThroughAll;
        bool[] dirs = onlyDir.HasValue ? new bool[] { onlyDir.Value } : new bool[] { false, true };
        foreach (bool dir in dirs)
        {
            doc.ClearSelection2(true); Sel(sketch, "SKETCH");
            Feature f = doc.FeatureManager.FeatureCut4(true, false, dir, t, 0, M(Math.Max(depth, 0.001)), 0,
                false, false, false, false, 0, 0, false, false, false, false,
                false, true, true, true, true, false,
                (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
            if (f == null) continue;
            double v1 = Volume();
            if (v1 < v0 - 1e-12) { L("  - " + label + " (" + ((v0 - v1) * 1e9).ToString("F0") + " mm^3)"); return dir; }
            doc.EditUndo2(1);
        }
        if (required) throw new Exception("Cut failed: " + label);
        L("  ! skipped " + label);
        return false;
    }

    // 3D constant-radius fillet on the four vertical (Z-parallel) edges at |x| = |y| = half
    void FilletVertical(double half, double r, string label)
    {
        double v0 = Volume();   // rebuilds; must happen BEFORE collecting edge objects
        doc.ClearSelection2(true);
        object[] bodies = (object[])((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true);
        Body2 body = (Body2)bodies[0];
        List<object> picked = new List<object>();
        foreach (object o in (object[])body.GetEdges())
        {
            Edge e = (Edge)o;
            Vertex v1 = (Vertex)e.GetStartVertex(), v2 = (Vertex)e.GetEndVertex();
            if (v1 == null || v2 == null) continue;
            double[] p = (double[])v1.GetPoint(), q = (double[])v2.GetPoint();
            bool vertical = Math.Abs(p[0] - q[0]) < 1e-7 && Math.Abs(p[1] - q[1]) < 1e-7;
            if (vertical && Math.Abs(Math.Abs(p[0]) - M(half)) < 1e-6 && Math.Abs(Math.Abs(p[1]) - M(half)) < 1e-6)
                picked.Add(e);
        }
        if (picked.Count != 4) throw new Exception(label + ": found " + picked.Count + " corner edges");
        Feature f = null; string how = "";
        ModelView mv = (ModelView)doc.ActiveView;
        if (mv != null) mv.EnableGraphicsUpdate = true;
        doc.FeatureManager.EnableFeatureTree = true;
        // selection-based FeatureFillet3 with mark 1 then mark 0
        foreach (int mark in new int[] { 1, 0 })
        {
            if (f != null) break;
            doc.ClearSelection2(true);
            SelectionMgr sm = (SelectionMgr)doc.SelectionManager;
            SelectData sd = (SelectData)sm.CreateSelectData();
            sd.Mark = mark;
            int nsel = 0;
            foreach (object e in picked) if (((Entity)e).Select4(true, sd)) nsel++;
            f = (Feature)doc.FeatureManager.FeatureFillet3(195, M(r), 0, 0, 0, 0, 0, null, null, null, null, null, null, null);
            how = "FeatureFillet3 mark " + mark + " (" + nsel + " selected)";
            if (f == null) L("    (" + how + " -> null)");
        }
        // last resort: select edges at their mid-points by coordinates
        if (f == null)
        {
            doc.ClearSelection2(true);
            int nsel = 0;
            foreach (double sx in new double[] { -1, 1 }) foreach (double sy in new double[] { -1, 1 })
            {
                Edge e0 = (Edge)picked[0];
                double[] p0 = (double[])((Vertex)e0.GetStartVertex()).GetPoint(), q0 = (double[])((Vertex)e0.GetEndVertex()).GetPoint();
                double zm = (p0[2] + q0[2]) / 2;
                if (doc.Extension.SelectByID2("", "EDGE", sx * M(half), sy * M(half), zm, true, 1, null, 0)) nsel++;
            }
            f = (Feature)doc.FeatureManager.FeatureFillet3(195, M(r), 0, 0, 0, 0, 0, null, null, null, null, null, null, null);
            how = "SelectByID2 (" + nsel + " selected)";
            if (f == null) L("    (" + how + " -> null)");
        }
        if (mv != null) mv.EnableGraphicsUpdate = false;
        doc.FeatureManager.EnableFeatureTree = false;
        double v1x = Volume();
        if (f == null || Math.Abs(v1x - v0) < 1e-12) throw new Exception("Fillet failed: " + label);
        L("  ~ " + label + " r=" + r + " via " + how);
    }

    // Two-direction blind cut (symmetric reach both ways from the sketch plane).
    void CutBoth(string sketch, double d1, double d2, string label)
    {
        double v0 = Volume();
        doc.ClearSelection2(true); Sel(sketch, "SKETCH");
        Feature f = doc.FeatureManager.FeatureCut4(false, false, false,
            (int)swEndConditions_e.swEndCondBlind, (int)swEndConditions_e.swEndCondBlind, M(d1), M(d2),
            false, false, false, false, 0, 0, false, false, false, false,
            false, true, true, true, true, false,
            (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
        double v1 = Volume();
        if (f == null || v1 >= v0 - 1e-12) throw new Exception("Cut failed: " + label);
        L("  - " + label + " (" + ((v0 - v1) * 1e9).ToString("F0") + " mm^3)");
    }

    public void Diag()
    {
        doc = (ModelDoc2)sw.ActiveDoc;
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = true;
        doc.FeatureManager.EnableFeatureTree = true;
        doc.SketchManager.DisplayWhenAdded = true;
        doc.ForceRebuild3(false);
        Feature f = (Feature)doc.FirstFeature();
        while (f != null)
        {
            bool warn; int err = f.GetErrorCode2(out warn);
            L(f.Name + " [" + f.GetTypeName2() + "] err=" + err);
            f = (Feature)f.GetNextFeature();
        }
        L("Volume mm^3 = " + (Volume() * 1e9).ToString("F0"));
        double[] b = Box();
        if (b != null) L("Box mm: X " + (b[0]*1000).ToString("F2") + ".." + (b[3]*1000).ToString("F2") + "  Y " + (b[1]*1000).ToString("F2") + ".." + (b[4]*1000).ToString("F2") + "  Z " + (b[2]*1000).ToString("F2") + ".." + (b[5]*1000).ToString("F2"));
        doc.ShowNamedView2("*Isometric", 7); doc.ViewZoomtofit2();
    }

    public void Show(string title)
    {
        int e = 0;
        doc = (ModelDoc2)sw.ActivateDoc3(title, false, 0, ref e);
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = true;
        doc.FeatureManager.EnableFeatureTree = true;
        doc.ShowNamedView2("*Isometric", 7); doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        L("Showing " + title);
    }

    // ---------- in-place modification of the saved parts ----------
    void OpenPart(string name)
    {
        int e = 0, w = 0;
        string path = System.IO.Path.Combine(outDir, name + ".SLDPRT");
        doc = (ModelDoc2)sw.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        if (doc == null) throw new Exception("could not open " + path + " err=" + e);
        sw.ActivateDoc3(doc.GetTitle(), false, 0, ref e);
        doc.SketchManager.DisplayWhenAdded = false;
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = false;
        doc.FeatureManager.EnableFeatureTree = false;
        L("== " + name + " (opened, editing in place) ==");
    }

    // quiet cut attempt: blind (depth>0) or through-all (depth<=0), both directions, reports each try
    bool TryCut(string sketch, double depth)
    {
        double v0 = Volume();
        int t = depth > 0 ? (int)swEndConditions_e.swEndCondBlind : (int)swEndConditions_e.swEndCondThroughAll;
        foreach (bool dir in new bool[] { false, true })
        {
            doc.ClearSelection2(true); bool s = Sel(sketch, "SKETCH");
            Feature f = doc.FeatureManager.FeatureCut4(true, false, dir, t, 0, M(Math.Max(depth, 0.001)), 0,
                false, false, false, false, 0, 0, false, false, false, false,
                false, true, true, true, true, false,
                (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
            double dv = (v0 - Volume()) * 1e9;
            L("    (try " + (depth > 0 ? "blind " + depth : "through-all") + " dir=" + dir + " sel=" + s + " f=" + (f == null ? "null" : f.Name) + " removed=" + dv.ToString("F0") + ")");
            if (f != null && dv > 0.001 && dv < 5000) return true;
            if (f != null) doc.EditUndo2(1);
        }
        return false;
    }

    void SetDim(string name, double mm)
    {
        Dimension d = (Dimension)doc.Parameter(name);
        if (d == null) throw new Exception("no dimension " + name);
        double old = d.SystemValue * 1000;
        d.SetSystemValue3(M(mm), (int)swSetValueInConfiguration_e.swSetValue_InAllConfigurations, null);
        L("  = " + name.Split('@')[0] + "@" + name.Split('@')[1] + ": " + old.ToString("0.###") + " -> " + mm.ToString("0.###"));
    }

    void DeleteFeature(string name)
    {
        doc.ClearSelection2(true);
        if (!Sel(name, "BODYFEATURE")) throw new Exception("cannot select " + name);
        doc.Extension.DeleteSelection2((int)swDeleteSelectionOptions_e.swDelete_Absorbed);
        L("  x deleted " + name + " (and its sketch)");
    }

    void Suppress(string name)
    {
        doc.ClearSelection2(true);
        if (!Sel(name, "BODYFEATURE")) throw new Exception("cannot select " + name);
        doc.EditSuppress2();
        L("  z suppressed " + name);
    }

    void CheckRebuild()
    {
        doc.ForceRebuild3(false);
        Feature f = (Feature)doc.FirstFeature();
        while (f != null)
        {
            bool warn; int err = f.GetErrorCode2(out warn);
            if (err != 0 && !f.IsSuppressed()) throw new Exception("rebuild error in " + f.Name + " code " + err);
            f = (Feature)f.GetNextFeature();
        }
    }

    public void ModifyBase()
    {
        OpenPart("DHM_Enclosure_Base");
        SetDim("D1@Boss-Extrude1", BASE_H);            // wall height
        SetDim("D1@Plane1", BASE_H);                   // cavity sketch plane
        SetDim("D1@Cut-Extrude1", BASE_H - FLOOR);     // cavity depth
        SetDim("D1@Boss-Extrude2", STANDOFF_H);        // round standoffs
        SetDim("D1@Plane3", PCB_BOT);                  // insert-hole plane = PCB underside
        CheckRebuild();
        // square corner pillars fused into both walls (a 38 mm round post alone is too slender)
        BeginSketch("Plane2");
        foreach (double sx in new double[] { -1, 1 }) foreach (double sy in new double[] { -1, 1 })
            RectXY(sx * (HOLE - 4.0), sy * (HOLE - 4.0), sx * IN_HALF, sy * IN_HALF, FLOOR);
        Extrude(EndSketch(), STANDOFF_H, 0, BASE_H, "corner pillars 7 x 7 x " + STANDOFF_H);
        // re-drill the insert holes through the new pillars
        BeginSketch("Plane3");
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, PCB_BOT, 3.6);
        Cut(EndSketch(), 5.0, "insert holes dia 3.6 x 5 at Z " + PCB_BOT, true);
        // side-wall vents: replace the single band with a band below and a band above the PCB
        DeleteFeature("Cut-Extrude4"); DeleteFeature("Cut-Extrude5");
        foreach (string[] pw in new string[][] { new string[] { "Plane4", "40" }, new string[] { "Plane6", "-40" } })
        {
            double xs = double.Parse(pw[1]);
            BeginSketch(pw[0]);
            int n = Honeycomb(-42, 42, FLOOR + 3.0, PCB_BOT - 2.0, (u, v) => new double[] { xs, u, v }, new double[] { 0, 0, 1 });
            n += Honeycomb(-42, 42, PCB_TOP + 2.0, BASE_H - 3.0, (u, v) => new double[] { xs, u, v }, new double[] { 0, 0, 1 });
            Cut(EndSketch(), 16, "side-wall honeycomb X" + (xs > 0 ? "+" : "-") + ", 2 bands (" + n + " cells)", true);
        }
        ModifyBaseRest(false);
    }

    public void ModifyBaseRest(bool reopen)
    {
        if (reopen) OpenPart("DHM_Enclosure_Base");
        // extra floor vents under the hanging sensor modules (existing zone is X 16..46)
        foreach (double[] zr in new double[][] { new double[] { -18, -3, -42, 0 }, new double[] { -18, -3, 0, 42 }, new double[] { -2, 13, -42, 0 }, new double[] { -2, 13, 0, 42 } })
        {
            BeginSketch("Front Plane");
            int nf = Honeycomb(zr[0], zr[1], zr[2], zr[3], (u, v) => new double[] { u, v, 0 }, new double[] { 0, 1, 0 });
            string skf = EndSketch();
            string lab = "floor zone X " + zr[0] + ".." + zr[1] + " Y " + zr[2] + ".." + zr[3] + " (" + nf + " cells)";
            if (TryCut(skf, FLOOR)) L("  - " + lab); else L("  ! failed " + lab);
        }
        // front wall: barrel jack and switch move up with the PCB
        DeleteFeature("Cut-Extrude12");
        BeginSketch("Plane8");
        Circle(15.725, -40, PCB_TOP + 6.5, 11.0);
        Circle(-5.85, -40, PCB_TOP + 13.0, 6.4);
        Cut(EndSketch(), 16, "barrel jack (Z " + (PCB_TOP + 6.5) + ") + switch (Z " + (PCB_TOP + 13.0) + ") holes", true);
        CheckRebuild();
        FinishPart("DHM_Enclosure_Base");
    }

    public void ModifyLid()
    {
        OpenPart("DHM_Enclosure_Lid");
        SetDim("D1@Plane1", BASE_H);                          // lid underside
        SetDim("D1@Plane2", LID_TOP);                         // lid top
        SetDim("D1@Boss-Extrude5", BASE_H - PCB_TOP);         // clamp posts down to the PCB
        SetDim("D1@Boss-Extrude7", BASE_H - (PCB_TOP + LED_H + 1.5));   // light guide to just above flush LEDs
        Suppress("Boss-Extrude9");                            // baffle: the PCB now separates hot and sensor sides
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    // ---------- guided button mechanism (rev 3): only SW2 and SW3 are fitted ----------
    static readonly double[][] BTN_FITTED = { new double[] { 26.125, -7.375 }, new double[] { 37.125, -7.375 } };
    const double SLEEVE_BOT_ABOVE_PCB = 20.0;   // clears the sensor modules and capacitors around the buttons
    const double SLEEVE_OD = 10.0, SLEEVE_BORE = 6.4, PLUNGER_D = 5.6, PROUD = 2.5;

    public void ModifyLidButtons()
    {
        OpenPart("DHM_Enclosure_Lid");
        double sleeveBot = PCB_TOP + SLEEVE_BOT_ABOVE_PCB;         // Z 62
        Suppress("Cut-Extrude4");                                  // the 6 plain Ø6.2 holes
        // guide sleeves hanging from the lid underside
        BeginSketch("Plane1");
        foreach (double[] p in BTN_FITTED) Circle(p[0], p[1], BASE_H, SLEEVE_OD);
        Extrude(EndSketch(), BASE_H - sleeveBot, PCB_TOP, LID_TOP, "2 x guide sleeves OD " + SLEEVE_OD + " x " + (BASE_H - sleeveBot));
        // bores through lid and sleeve
        BeginSketch("Plane2");
        foreach (double[] p in BTN_FITTED) Circle(p[0], p[1], LID_TOP, SLEEVE_BORE);
        Cut(EndSketch(), LIDT + (BASE_H - sleeveBot), "2 x plunger bores dia " + SLEEVE_BORE + " through lid + sleeve", true);
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    public void ModifyPlungerForSleeve()
    {
        OpenPart("DHM_Button_Plunger");
        double sleeveBot = PCB_TOP + SLEEVE_BOT_ABOVE_PCB;          // 62
        double zb = PCB_TOP + BTN_H + 0.3, zt = LID_TOP + PROUD;   // 46.6 .. 84.9
        double zf = sleeveBot - 0.4 - 1.7 - 0.9;                   // flange 59.0..59.9, cone to 61.6
        SetDim("D1@Plane1", zb);
        SetDim("D1@Boss-Extrude1", zt - zb);
        SetDim("D1@Plane2", zf);
        SetDim("D1@Plane3", zf + 0.9);
        CheckRebuild();
        FinishPart("DHM_Button_Plunger");
    }

    public void TrimAssemblyPlungers()
    {
        int e = 0, w = 0;
        string path = System.IO.Path.Combine(outDir, "DHM_Enclosure_Assembly.SLDASM");
        ModelDoc2 a = (ModelDoc2)sw.OpenDoc6(path, (int)swDocumentTypes_e.swDocASSEMBLY, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        sw.ActivateDoc3(a.GetTitle(), false, 0, ref e);
        object[] comps = (object[])((AssemblyDoc)a).GetComponents(true);
        int kept = 0, removed = 0;
        foreach (object o in comps)
        {
            Component2 c = (Component2)o;
            if (!c.Name2.StartsWith("DHM_Button_Plunger")) continue;
            double[] t = (double[])((MathTransform)c.Transform2).ArrayData;
            double x = t[9] * 1000, y = t[10] * 1000;
            bool fitted = false;
            foreach (double[] p in BTN_FITTED) if (Math.Abs(p[0] - x) < 0.5 && Math.Abs(p[1] - y) < 0.5) fitted = true;
            if (fitted) { kept++; continue; }
            a.ClearSelection2(true);
            c.Select4(false, null, false);
            a.Extension.DeleteSelection2(0);
            removed++;
        }
        a.ForceRebuild3(false);
        a.ShowNamedView2("*Isometric", 7); a.ViewZoomtofit2();
        a.Extension.SaveAs(path, 0, 1, null, ref e, ref w);
        L("Assembly: kept " + kept + " plungers (SW2, SW3), removed " + removed);
    }

    // ================= rev 4: sliding bolt lock + review fixes =================
    // Bolt geometry, modelled for the +Y wall in the LOCKED position. The -Y bolt is the same part
    // rotated 180 deg about Z and shifted so its tongue is centred at X = BOLT_X_NEG.
    // +Y bolt moved from X 8 to X 14 (rev 6) to keep its lock block clear of the ESP32 seen in the board photo
    const double BOLT_X_POS = 14.0, BOLT_X_NEG = 36.0;     // tongue centres on the +Y / -Y walls
    const double TONGUE_W = 8.0, TONGUE_T = 3.0, TONGUE_Z0 = BASE_H - 6.0;   // tongue 3..6 mm below the wall top
    const double SLOT_CLR = 0.2;                            // per side
    const double BLOCK_FACE = 49.375, BLOCK_DEPTH = 5.975;  // lid lock block |Y| 43.4..49.375
    const double BLOCK_Z0 = BASE_H - 9.0;                   // block 9 mm tall under the lid
    const double SOCKET_Z1 = BASE_H - 2.0, SOCKET_DEPTH = 5.5;  // socket top just under the lip
    const double TRAVEL = 5.0, BUMP_H = 0.6, BUMP_L = 1.0;
    double WALL_OUT { get { return OUT_HALF; } }            // 53.275

    void Rect3(double[] a, double[] b)
    {
        doc.SketchManager.AddToDB = true;
        double[] s = ToSketch(a[0], a[1], a[2]), t = ToSketch(b[0], b[1], b[2]); Check(s); Check(t);
        doc.SketchManager.CreateCornerRectangle(s[0], s[1], 0, t[0], t[1], 0);
    }

    // Extrude or cut, trying both directions (and draft directions), accepting only a volume change in [minDv, maxDv] mm^3
    void OpExpect(string sketch, bool isCut, double depth, double minDv, double maxDv, double draftDeg, string label)
    { OpExpect(sketch, isCut, depth, minDv, maxDv, draftDeg, label, null); }

    // boxOk receives the part bounding box in mm {xmin,ymin,zmin,xmax,ymax,zmax} and must return true
    void OpExpect(string sketch, bool isCut, double depth, double minDv, double maxDv, double draftDeg, string label, Func<double[], bool> boxOk)
    {
        double v0 = Volume();
        bool[] ddirs = draftDeg > 0 ? new bool[] { false, true } : new bool[] { false };
        foreach (bool dir in new bool[] { false, true }) foreach (bool dd in ddirs)
        {
            doc.ClearSelection2(true); Sel(sketch, "SKETCH");
            Feature f;
            if (isCut)
                f = doc.FeatureManager.FeatureCut4(true, false, dir, (int)swEndConditions_e.swEndCondBlind, 0, M(depth), 0,
                    false, false, false, false, 0, 0, false, false, false, false,
                    false, true, true, true, true, false, (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
            else
                f = doc.FeatureManager.FeatureExtrusion3(true, false, dir, (int)swEndConditions_e.swEndCondBlind, 0, M(depth), 0,
                    draftDeg > 0, false, dd, false, draftDeg * Math.PI / 180.0, 0, false, false, false, false,
                    true, true, true, (int)swStartConditions_e.swStartSketchPlane, 0, false);
            double dv = Math.Abs(Volume() - v0) * 1e9;
            bool okBox = true;
            if (f != null && boxOk != null)
            {
                double[] bb = Box();
                double[] mm = new double[6]; for (int i = 0; i < 6; i++) mm[i] = bb[i] * 1000;
                okBox = boxOk(mm);
            }
            if (f != null && dv >= minDv && dv <= maxDv && okBox) { L("  " + (isCut ? "-" : "+") + " " + label + " (" + dv.ToString("F0") + " mm^3)"); return; }
            L("    (try dir=" + dir + " draftOut=" + dd + ": f=" + (f == null ? "null" : "ok") + " dV=" + dv.ToString("F0") + " box=" + okBox + ")");
            if (f != null) doc.EditUndo2(1);
        }
        throw new Exception("Feature failed or out of expected range: " + label);
    }

    public void ModifyBaseRev4()
    {
        OpenPart("DHM_Enclosure_Base");
        // 1. bolt slots through the +Y and -Y walls
        string pYp = Plane("Top Plane", 40, new double[] { 0, 40, 10 });
        double zs0 = TONGUE_Z0 - SLOT_CLR, zs1 = TONGUE_Z0 + TONGUE_T + SLOT_CLR;
        double hw = TONGUE_W / 2 + SLOT_CLR;
        BeginSketch(pYp);
        Rect3(new double[] { BOLT_X_POS - hw, 40, zs0 }, new double[] { BOLT_X_POS + hw, 40, zs1 });
        OpExpect(EndSketch(), true, 16, 40, 120, 0, "+Y wall bolt slot " + (2 * hw) + " x " + (zs1 - zs0));
        BeginSketch("Plane8");
        Rect3(new double[] { BOLT_X_NEG - hw, -40, zs0 }, new double[] { BOLT_X_NEG + hw, -40, zs1 });
        OpExpect(EndSketch(), true, 16, 40, 120, 0, "-Y wall bolt slot " + (2 * hw) + " x " + (zs1 - zs0));

        // 2. teardrop tops on the jack and switch holes (print upright without drooping)
        double[][] holes = { new double[] { 15.725, PCB_TOP + 6.5, 5.5 }, new double[] { -5.85, PCB_TOP + 13.0, 3.2 } };
        BeginSketch("Plane8");
        foreach (double[] h in holes)
        {
            double r = h[2], k = r / Math.Sqrt(2);
            double[] c = ToSketch(h[0], -40, h[1]), a = ToSketch(h[0] + k, -40, h[1] + k), b = ToSketch(h[0], -40, h[1] + r * Math.Sqrt(2));
            doc.SketchManager.Create3PointCornerRectangle(c[0], c[1], 0, a[0], a[1], 0, b[0], b[1], 0);
        }
        OpExpect(EndSketch(), true, 16, 8, 80, 0, "teardrop tops on jack + switch holes");

        // 3. reinforcing pads around the floor keyholes, then re-open the keyholes through them
        double padT = 1.2;
        BeginSketch("Plane2");
        Rect3(new double[] { -31.0, 23.0, FLOOR }, new double[] { -19.5, 39.0, FLOOR });
        Rect3(new double[] { -31.0, -33.0, FLOOR }, new double[] { -19.5, -17.0, FLOOR });
        OpExpect(EndSketch(), false, padT, 300, 500, 0, "keyhole reinforcing pads " + padT + " mm");
        BeginSketch("Front Plane");
        Circle(-24.9, 28.0, 0, 8.0); Circle(-24.9, -28.0, 0, 8.0);
        OpExpect(EndSketch(), true, FLOOR + padT + 0.3, 50, 160, 0, "keyhole heads through pads");
        BeginSketch("Front Plane");
        Rect3(new double[] { -24.9 - 2.1, 30.0, 0 }, new double[] { -24.9 + 2.1, 37.0, 0 });
        Rect3(new double[] { -24.9 - 2.1, -26.0, 0 }, new double[] { -24.9 + 2.1, -19.0, 0 });
        OpExpect(EndSketch(), true, FLOOR + padT + 0.3, 20, 120, 0, "keyhole slots through pads");
        CheckRebuild();
        FinishPart("DHM_Enclosure_Base");
    }

    public void ModifyLidRev4()
    {
        OpenPart("DHM_Enclosure_Lid");
        double bw = 7.0;   // lock block half-width (14 mm wide)
        // 1. lock blocks hanging from the lid inside the ±Y walls
        BeginSketch("Plane1");
        Rect3(new double[] { BOLT_X_POS - bw, BLOCK_FACE - BLOCK_DEPTH, BASE_H }, new double[] { BOLT_X_POS + bw, BLOCK_FACE, BASE_H });
        Rect3(new double[] { BOLT_X_NEG - bw, -BLOCK_FACE, BASE_H }, new double[] { BOLT_X_NEG + bw, -(BLOCK_FACE - BLOCK_DEPTH), BASE_H });
        OpExpect(EndSketch(), false, BASE_H - BLOCK_Z0, 1200, 1600, 0, "2 x lock blocks 14 x 6 x 9");
        // 2. sockets for the bolt tongues
        double hw = TONGUE_W / 2 + SLOT_CLR, zs0 = TONGUE_Z0 - SLOT_CLR;
        double ys = BLOCK_FACE - SOCKET_DEPTH;   // socket bottom |Y| = 43.875
        string pSp = Plane("Top Plane", ys, new double[] { 0, ys, 75 });
        BeginSketch(pSp);
        Rect3(new double[] { BOLT_X_POS - hw, ys, zs0 }, new double[] { BOLT_X_POS + hw, ys, SOCKET_Z1 });
        OpExpect(EndSketch(), true, SOCKET_DEPTH + 0.5, 150, 230, 0, "+Y bolt socket 8.4 x 4.2 x 5.5");
        string pSn = Plane("Top Plane", ys, new double[] { 0, -ys, 75 });
        BeginSketch(pSn);
        Rect3(new double[] { BOLT_X_NEG - hw, -ys, zs0 }, new double[] { BOLT_X_NEG + hw, -ys, SOCKET_Z1 });
        OpExpect(EndSketch(), true, SOCKET_DEPTH + 0.5, 150, 230, 0, "-Y bolt socket 8.4 x 4.2 x 5.5");
        LidRev4Gussets(false);
    }

    public void LidRev4Gussets(bool reopen)
    {
        if (reopen) OpenPart("DHM_Enclosure_Lid");
        // 3. 45 deg gusset cones at the roots of the clamp posts and button sleeves
        BeginSketch("Plane1");
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, BASE_H, 6.5 + 4.0);
        OpExpect(EndSketch(), false, 2.0, 60, 400, 45.0, "45 deg gusset cones on 4 clamp posts");
        // the two sleeves are 11 mm apart, so their 14 mm cones overlap: one feature each
        int si = 1;
        foreach (double[] p in BTN_FITTED)
        {
            BeginSketch("Plane1");
            Circle(p[0], p[1], BASE_H, SLEEVE_OD + 4.0);
            OpExpect(EndSketch(), false, 2.0, 25, 160, 45.0, "45 deg gusset cone on button sleeve " + si++);
        }
        // 4. trim anything the cones pushed outside the lip line, so the lid still drops into the base
        BeginSketch("Plane1");
        Rect3(new double[] { -60, -60, BASE_H }, new double[] { 60, 60, BASE_H });
        Rect3(new double[] { -(IN_HALF - 0.4), -(IN_HALF - 0.4), BASE_H }, new double[] { IN_HALF - 0.4, IN_HALF - 0.4, BASE_H });
        string tr = EndSketch();
        try { OpExpect(tr, true, 3.0, 0.5, 400, 0, "trim gusset overhang outside the lip line"); }
        catch (Exception) { L("  (nothing to trim outside the lip line)"); }
        // 5. re-open the screw and plunger bores through the gussets
        BeginSketch("Plane2");
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, LID_TOP, 2.9);
        foreach (double[] p in BTN_FITTED) Circle(p[0], p[1], LID_TOP, SLEEVE_BORE);
        string rb = EndSketch();
        try { OpExpect(rb, true, LIDT + 2.5, 0.5, 300, 0, "re-open bores through the gussets"); }
        catch (Exception) { L("  (bores already clear)"); }
        DeleteUnusedSketches();
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    // remove sketches left behind by feature attempts that failed (sketches no feature uses)
    void DeleteUnusedSketches()
    {
        List<string> orphans = new List<string>();
        Feature f = (Feature)doc.FirstFeature();
        while (f != null)
        {
            if (f.GetTypeName2() == "ProfileFeature" && f.GetChildren() == null) orphans.Add(f.Name);
            f = (Feature)f.GetNextFeature();
        }
        foreach (string n in orphans)
        {
            doc.ClearSelection2(true);
            if (Sel(n, "SKETCH")) { doc.Extension.DeleteSelection2(0); L("  x removed unused " + n); }
        }
    }

    public void CleanBase()
    {
        OpenPart("DHM_Enclosure_Base");
        DeleteUnusedSketches();
        CheckRebuild();
        FinishPart("DHM_Enclosure_Base");
    }

    public void BuildBolt()
    {
        L("== Sliding bolt ==");
        NewPart();
        double yo = WALL_OUT;                                    // wall outer face, 53.275
        double tip = BLOCK_FACE - SOCKET_DEPTH + 0.8;            // locked tip |Y| = 44.675
        string pOut = Plane("Top Plane", yo, new double[] { 0, yo, TONGUE_Z0 });
        // tongue: from the wall's outer face inward to the tip
        BeginSketch(pOut);
        Rect3(new double[] { BOLT_X_POS - TONGUE_W / 2, yo, TONGUE_Z0 }, new double[] { BOLT_X_POS + TONGUE_W / 2, yo, TONGUE_Z0 + TONGUE_T });
        string sk = EndSketch();
        double len = yo - tip;
        OpExpect(sk, false, len, TONGUE_W * TONGUE_T * len * 0.98, TONGUE_W * TONGUE_T * len * 1.02, 0, "tongue 8 x 3 x " + len.ToString("F1"),
            bb => bb[1] > tip - 0.01 && bb[4] < yo + 0.01);
        // grip plate outside the wall
        BeginSketch(pOut);
        Rect3(new double[] { BOLT_X_POS - 8.0, yo, TONGUE_Z0 - 3.0 }, new double[] { BOLT_X_POS + 8.0, yo, TONGUE_Z0 + 6.0 });
        OpExpect(EndSketch(), false, 3.0, 16 * 9 * 3 * 0.98 - 1, 16 * 9 * 3 * 1.02, 0, "grip plate 16 x 9 x 3",
            bb => bb[4] > yo + 2.99 && bb[1] > tip - 0.01);
        // two recessed finger grooves in the grip face (face stays flat so it prints face-down)
        string pGrip = Plane("Top Plane", yo + 3.0, new double[] { 0, yo + 3.0, TONGUE_Z0 });
        BeginSketch(pGrip);
        Rect3(new double[] { BOLT_X_POS - 6.0, yo + 3.0, TONGUE_Z0 + 2.5 }, new double[] { BOLT_X_POS + 6.0, yo + 3.0, TONGUE_Z0 + 3.5 });
        Rect3(new double[] { BOLT_X_POS - 6.0, yo + 3.0, TONGUE_Z0 - 1.5 }, new double[] { BOLT_X_POS + 6.0, yo + 3.0, TONGUE_Z0 - 0.5 });
        OpExpect(EndSketch(), true, 0.8, 15, 24, 0, "2 finger grooves 12 x 1 x 0.8");
        // detent bump on top of the tongue, just behind the tip
        string pTop = Plane("Front Plane", TONGUE_Z0 + TONGUE_T, new double[] { 0, 0, TONGUE_Z0 + TONGUE_T });
        BeginSketch(pTop);
        Rect3(new double[] { BOLT_X_POS - TONGUE_W / 2, tip + 0.2, TONGUE_Z0 + TONGUE_T }, new double[] { BOLT_X_POS + TONGUE_W / 2, tip + 0.2 + BUMP_L, TONGUE_Z0 + TONGUE_T });
        // the bump only adds volume when it goes UP from the tongue top (downwards it is inside the tongue)
        OpExpect(EndSketch(), false, BUMP_H, 4.5, 5.1, 0, "detent bump 8 x 1 x 0.6");
        FinishPart("DHM_Sliding_Bolt");
    }

    public void AddBoltsToAssembly()
    {
        int e = 0, w = 0;
        string path = System.IO.Path.Combine(outDir, "DHM_Enclosure_Assembly.SLDASM");
        ModelDoc2 a = (ModelDoc2)sw.OpenDoc6(path, (int)swDocumentTypes_e.swDocASSEMBLY, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        sw.ActivateDoc3(a.GetTitle(), false, 0, ref e);
        AssemblyDoc ad = (AssemblyDoc)a;
        string bp = System.IO.Path.Combine(outDir, "DHM_Sliding_Bolt.SLDPRT");
        double[][] tf = {
            new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 },                                   // +Y wall, as modelled
            new double[] { -1, 0, 0, 0, -1, 0, 0, 0, 1, M(BOLT_X_POS + BOLT_X_NEG), 0, 0, 1, 0, 0, 0 } };      // -Y wall, rotated 180 about Z
        foreach (double[] t in tf)
        {
            Component2 c = (Component2)ad.AddComponent5(bp, 0, "", false, "", 0, 0, 0);
            if (c == null) { L("  ! could not add bolt"); continue; }
            c.Transform2 = (MathTransform)mu.CreateTransform(t);
        }
        a.ForceRebuild3(false);
        a.ShowNamedView2("*Isometric", 7); a.ViewZoomtofit2();
        a.Extension.SaveAs(path, 0, 1, null, ref e, ref w);
        L("Assembly: 2 sliding bolts added (locked position)");
    }

    // posts (r 3.25 at 47.875) reach 51.125 but the base wall is at 50.875: flat them along the lip line (50.475)
    public void TrimPostsToLipLine()
    {
        OpenPart("DHM_Enclosure_Lid");
        BeginSketch("Plane1");
        Rect3(new double[] { -60, -60, BASE_H }, new double[] { 60, 60, BASE_H });
        Rect3(new double[] { -(IN_HALF - 0.4), -(IN_HALF - 0.4), BASE_H }, new double[] { IN_HALF - 0.4, IN_HALF - 0.4, BASE_H });
        OpExpect(EndSketch(), true, BASE_H - PCB_TOP, 200, 900, 0, "flats on clamp posts along the lip line (0.4 mm wall clearance)");
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    // grip face must be flat to print face-down: swap the raised ridge for two recessed grooves
    public void BoltGripGrooves()
    {
        OpenPart("DHM_Sliding_Bolt");
        Suppress("Boss-Extrude4");                       // raised 12 x 1 x 2 finger ridge
        double yf = WALL_OUT + 3.0;                      // grip outer face 56.275 (Plane2)
        BeginSketch("Plane2");
        Rect3(new double[] { BOLT_X_POS - 6.0, yf, TONGUE_Z0 + 2.5 }, new double[] { BOLT_X_POS + 6.0, yf, TONGUE_Z0 + 3.5 });
        Rect3(new double[] { BOLT_X_POS - 6.0, yf, TONGUE_Z0 - 1.5 }, new double[] { BOLT_X_POS + 6.0, yf, TONGUE_Z0 - 0.5 });
        OpExpect(EndSketch(), true, 0.8, 15, 24, 0, "2 finger grooves 12 x 1 x 0.8 in the grip face");
        CheckRebuild();
        FinishPart("DHM_Sliding_Bolt");
    }

    // From the KiCad nets: SW2 pad 1 = D13 (GPIO13, normal), SW3 pad 1 = D12 (GPIO12, danger)
    public void EngraveButtonLabels()
    {
        OpenPart("DHM_Enclosure_Lid");
        string[] lab = { "N", "D" };                 // BTN_FITTED[0] = SW2 (X 26.125), BTN_FITTED[1] = SW3 (X 37.125)
        BeginSketch("Plane2");
        for (int i = 0; i < 2; i++)
        {
            // text box bottom-left; 3.5 mm tall text sits 1.4 mm below the Ø6.4 hole (hole bottom at Y -10.575)
            double[] p = ToSketch(BTN_FITTED[i][0] - 1.1, BTN_FITTED[i][1] - 8.1, LID_TOP);
            SketchText st = (SketchText)doc.InsertSketchText(p[0], p[1], 0, lab[i], 0, 0, 0, 100, 0);
            if (st == null) throw new Exception("text insert failed");
            TextFormat tf = (TextFormat)st.GetTextFormat();
            tf.CharHeight = M(3.5); tf.Bold = true;
            st.SetTextFormat(false, tf);
        }
        Cut(EndSketch(), 0.6, "engraved button labels N (SW2, GPIO13) and D (SW3, GPIO12)", true);
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    public void CheckInterference()
    {
        int e = 0;
        ModelDoc2 a = (ModelDoc2)sw.ActivateDoc3("DHM_Enclosure_Assembly", false, 0, ref e);
        if (a == null) { L("assembly not open"); return; }
        a.ForceRebuild3(false);
        object[] cs = (object[])((AssemblyDoc)a).GetComponents(true);
        string compList = "";
        foreach (object co in cs) compList += ((Component2)co).Name2 + " ";
        L("Components checked (" + cs.Length + "): " + compList);
        InterferenceDetectionMgr im = ((AssemblyDoc)a).InterferenceDetectionManager;
        im.TreatCoincidenceAsInterference = false;
        im.IncludeMultibodyPartInterferences = false;
        object[] res = (object[])im.GetInterferences();
        int n = res == null ? 0 : res.Length;
        L("Interference check: " + n + " interference(s)");
        if (res != null) foreach (object o in res)
        {
            IInterference it = (IInterference)o;
            string names = "";
            foreach (object c in (object[])it.Components) names += ((Component2)c).Name2 + " ";
            L("  " + names + " volume=" + (it.Volume * 1e9).ToString("F2") + " mm^3");
        }
        im.Done();
    }

    // ================= rev 6: 60 mm box from the test-print measurements =================
    static double HexVol(int cells, double depth) { return cells * (Math.Sqrt(3) / 2 * HEX_F * HEX_F) * depth; }

    public void CloseMine()
    {
        object[] docs = (object[])sw.GetDocuments();
        if (docs == null) return;
        foreach (object o in docs)
        {
            ModelDoc2 d = (ModelDoc2)o;
            string p = d.GetPathName();
            bool mine = string.IsNullOrEmpty(p) ? d.GetTitle().StartsWith("Part") || d.GetTitle().StartsWith("Assem") : p.StartsWith(outDir, StringComparison.OrdinalIgnoreCase);
            if (mine) { sw.CloseDoc(string.IsNullOrEmpty(p) ? d.GetTitle() : p); L("closed " + d.GetTitle()); }
        }
    }

    public void BuildBaseV6()
    {
        L("== Base rev 6 (wall top Z " + BASE_H + ", PCB underside Z " + PCB_BOT + ") ==");
        NewPart();
        BeginSketch("Front Plane");
        RoundRect(0, 0, 0, OUT_HALF, R_OUT);
        Extrude(EndSketch(), BASE_H, 0, BASE_H, "outer block 106.55 x 106.55 x " + BASE_H);
        FilletVertical(OUT_HALF, R_OUT, "outer corners");
        string pTop = Plane("Front Plane", BASE_H, new double[] { 0, 0, BASE_H });
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, IN_HALF, R_IN);
        Cut(EndSketch(), BASE_H - FLOOR, "cavity, floor " + FLOOR, true);
        FilletVertical(IN_HALF, R_IN, "inner corners");
        // corner pillars carrying the PCB
        string pFloor = Plane("Front Plane", FLOOR, new double[] { 0, 0, FLOOR });
        BeginSketch(pFloor);
        foreach (double sx in new double[] { -1, 1 }) foreach (double sy in new double[] { -1, 1 })
            Rect3(new double[] { sx * (HOLE - 4.0), sy * (HOLE - 4.0), FLOOR }, new double[] { sx * IN_HALF, sy * IN_HALF, FLOOR });
        Extrude(EndSketch(), STANDOFF_H, 0, BASE_H, "4 corner pillars 7 x 7 x " + STANDOFF_H.ToString("F2"));
        string pIns = Plane("Front Plane", PCB_BOT, new double[] { 0, 0, PCB_BOT });
        BeginSketch(pIns);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, PCB_BOT, 3.6);
        Cut(EndSketch(), 6.0, "insert holes dia 3.6 x 6", true);
        // side-wall honeycomb, a band below and a band above the PCB
        foreach (double xs in new double[] { 40, -40 })
        {
            string pw = Plane("Right Plane", 40, new double[] { xs, 0, 10 });
            BeginSketch(pw);
            double xx = xs;
            int n = Honeycomb(-42, 42, FLOOR + 3.0, PCB_BOT - 2.0, (u, v) => new double[] { xx, u, v }, new double[] { 0, 0, 1 });
            n += Honeycomb(-42, 42, PCB_TOP + 2.0, BASE_H - 3.0, (u, v) => new double[] { xx, u, v }, new double[] { 0, 0, 1 });
            OpExpect(EndSketch(), true, 16, HexVol(n, WALL) * 0.9, HexVol(n, WALL) * 1.1, 0, "side-wall honeycomb X" + (xs > 0 ? "+" : "-") + " (" + n + " cells)");
        }
        // floor vents (the two zones that cut reliably in rev 2)
        foreach (double[] zr in new double[][] { new double[] { 16, 46, -42, 42 }, new double[] { -18, -3, -42, 42 } })
        {
            BeginSketch("Front Plane");
            int n = Honeycomb(zr[0], zr[1], zr[2], zr[3], (u, v) => new double[] { u, v, 0 }, new double[] { 0, 1, 0 });
            OpExpect(EndSketch(), true, FLOOR, HexVol(n, FLOOR) * 0.9, HexVol(n, FLOOR) * 1.1, 0, "floor honeycomb X " + zr[0] + ".." + zr[1] + " (" + n + " cells)");
        }
        // keyhole pads, then keyholes through floor + pad
        double padT = 1.2;
        BeginSketch(pFloor);
        Rect3(new double[] { -31.0, 23.0, FLOOR }, new double[] { -19.5, 39.0, FLOOR });
        Rect3(new double[] { -31.0, -33.0, FLOOR }, new double[] { -19.5, -17.0, FLOOR });
        OpExpect(EndSketch(), false, padT, 400, 480, 0, "keyhole reinforcing pads " + padT);
        BeginSketch("Front Plane");
        Circle(-24.9, 28.0, 0, 8.0); Circle(-24.9, -28.0, 0, 8.0);
        OpExpect(EndSketch(), true, FLOOR + padT + 0.3, 300, 420, 0, "keyhole heads dia 8");
        BeginSketch("Front Plane");
        Rect3(new double[] { -24.9 - 2.1, 30.0, 0 }, new double[] { -24.9 + 2.1, 37.0, 0 });
        Rect3(new double[] { -24.9 - 2.1, -26.0, 0 }, new double[] { -24.9 + 2.1, -19.0, 0 });
        OpExpect(EndSketch(), true, FLOOR + padT + 0.3, 110, 240, 0, "keyhole slots 4.2 x 7");
        // front wall: barrel jack + switch, with teardrop tops
        string pFront = Plane("Top Plane", 40, new double[] { 0, -40, 10 });
        double[][] holes = { new double[] { 15.725, PCB_TOP + 6.5, 5.5 }, new double[] { -5.85, PCB_TOP + 13.0, 3.2 } };
        BeginSketch(pFront);
        foreach (double[] h in holes) Circle(h[0], -40, h[1], 2 * h[2]);
        OpExpect(EndSketch(), true, 16, 250, 330, 0, "barrel jack dia 11 (Z " + (PCB_TOP + 6.5) + ") + switch dia 6.4 (Z " + (PCB_TOP + 13.0) + ")");
        BeginSketch(pFront);
        foreach (double[] h in holes)
        {
            double r = h[2], k = r / Math.Sqrt(2);
            double[] c = ToSketch(h[0], -40, h[1]), a = ToSketch(h[0] + k, -40, h[1] + k), b = ToSketch(h[0], -40, h[1] + r * Math.Sqrt(2));
            doc.SketchManager.Create3PointCornerRectangle(c[0], c[1], 0, a[0], a[1], 0, b[0], b[1], 0);
        }
        OpExpect(EndSketch(), true, 16, 8, 80, 0, "teardrop tops on jack + switch");
        // sliding-bolt slots through the +Y and -Y walls
        string pBack = Plane("Top Plane", 40, new double[] { 0, 40, 10 });
        double hw = TONGUE_W / 2 + SLOT_CLR, zs0 = TONGUE_Z0 - SLOT_CLR, zs1 = TONGUE_Z0 + TONGUE_T + SLOT_CLR;
        BeginSketch(pBack);
        Rect3(new double[] { BOLT_X_POS - hw, 40, zs0 }, new double[] { BOLT_X_POS + hw, 40, zs1 });
        OpExpect(EndSketch(), true, 16, 40, 120, 0, "+Y bolt slot 8.4 x 3.4");
        BeginSketch(pFront);
        Rect3(new double[] { BOLT_X_NEG - hw, -40, zs0 }, new double[] { BOLT_X_NEG + hw, -40, zs1 });
        OpExpect(EndSketch(), true, 16, 40, 120, 0, "-Y bolt slot 8.4 x 3.4");
        CheckRebuild();
        FinishPart("DHM_Enclosure_Base");
    }

    // flexible button tab geometry (lid)
    const double TAB_W = 7.0, TAB_SLOT = 1.0, TAB_HINGE_Y = -25.0, TAB_END_GAP = 4.0, TAB_POST_D = 5.0, TAB_POST_GAP = 0.6;

    public void BuildLidV6()
    {
        L("== Lid rev 6 (underside Z " + BASE_H + ", top Z " + LID_TOP + ") ==");
        NewPart();
        string pTop = Plane("Front Plane", BASE_H, new double[] { 0, 0, BASE_H });
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, OUT_HALF, R_OUT);
        Extrude(EndSketch(), LIDT, BASE_H, LID_TOP, "lid plate " + LIDT);
        FilletVertical(OUT_HALF, R_OUT, "lid corners");
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, IN_HALF - 0.4, 0);
        RoundRect(0, 0, BASE_H, IN_HALF - 1.5, 0);
        Extrude(EndSketch(), 2.0, BASE_H - 2.0, LID_TOP, "locating lip 1.1 x 2");
        // clamp posts (length = measured fit, 29.48)
        BeginSketch(pTop);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, BASE_H, 6.5);
        Extrude(EndSketch(), BASE_H - PCB_TOP, PCB_TOP, LID_TOP, "4 clamp posts dia 6.5 x " + (BASE_H - PCB_TOP).ToString("F2"));
        BeginSketch(pTop);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, BASE_H, 10.5);
        // down + inward ~120 mm^3; UP into the plate only adds ~77 (the bits outside the rounded corners) - reject that
        OpExpect(EndSketch(), false, 2.0, 100, 400, 45.0, "45 deg gusset cones at the post roots (downward)");
        // LED light guide down to just above the flush LEDs
        double[] ledX = { 27.645, 34.645, 41.645 }; double ledY = 35.125;
        double guide = BASE_H - (PCB_TOP + LED_H + 1.5);
        BeginSketch(pTop);
        RectXY(23.4, ledY - 4.0, 46.0, ledY + 4.0, BASE_H);
        Extrude(EndSketch(), guide, PCB_TOP, LID_TOP, "LED light guide " + guide.ToString("F2") + " long");
        // lock blocks + bolt sockets
        double bw = 7.0;
        BeginSketch(pTop);
        Rect3(new double[] { BOLT_X_POS - bw, BLOCK_FACE - BLOCK_DEPTH, BASE_H }, new double[] { BOLT_X_POS + bw, BLOCK_FACE, BASE_H });
        Rect3(new double[] { BOLT_X_NEG - bw, -BLOCK_FACE, BASE_H }, new double[] { BOLT_X_NEG + bw, -(BLOCK_FACE - BLOCK_DEPTH), BASE_H });
        OpExpect(EndSketch(), false, BASE_H - BLOCK_Z0, 1200, 1600, 0, "2 lock blocks 14 x 6 x 9");
        double hw = TONGUE_W / 2 + SLOT_CLR, zs0 = TONGUE_Z0 - SLOT_CLR, ys = BLOCK_FACE - SOCKET_DEPTH;
        string pSp = Plane("Top Plane", ys, new double[] { 0, ys, TONGUE_Z0 });
        BeginSketch(pSp);
        Rect3(new double[] { BOLT_X_POS - hw, ys, zs0 }, new double[] { BOLT_X_POS + hw, ys, SOCKET_Z1 });
        OpExpect(EndSketch(), true, SOCKET_DEPTH + 0.5, 150, 230, 0, "+Y bolt socket");
        string pSn = Plane("Top Plane", ys, new double[] { 0, -ys, TONGUE_Z0 });
        BeginSketch(pSn);
        Rect3(new double[] { BOLT_X_NEG - hw, -ys, zs0 }, new double[] { BOLT_X_NEG + hw, -ys, SOCKET_Z1 });
        OpExpect(EndSketch(), true, SOCKET_DEPTH + 0.5, 150, 230, 0, "-Y bolt socket");
        // flats on posts + trim gusset overhang along the lip line (0.4 mm to the base wall)
        BeginSketch(pTop);
        Rect3(new double[] { -60, -60, BASE_H }, new double[] { 60, 60, BASE_H });
        Rect3(new double[] { -(IN_HALF - 0.4), -(IN_HALF - 0.4), BASE_H }, new double[] { IN_HALF - 0.4, IN_HALF - 0.4, BASE_H });
        OpExpect(EndSketch(), true, BASE_H - PCB_TOP, 150, 900, 0, "post flats along the lip line");
        // button press posts hanging from the tab tips, ending 0.6 mm above the switches
        double postLen = BASE_H - (PCB_TOP + BTN_H + TAB_POST_GAP);
        BeginSketch(pTop);
        foreach (double[] p in BTN_FITTED) Circle(p[0], p[1], BASE_H, TAB_POST_D);
        Extrude(EndSketch(), postLen, PCB_TOP, LID_TOP, "2 button posts dia " + TAB_POST_D + " x " + postLen.ToString("F2"));
        string pLid = Plane("Front Plane", LID_TOP, new double[] { 0, 0, LID_TOP });
        // holes
        BeginSketch(pLid);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, LID_TOP, 2.9);
        Cut(EndSketch(), 0, "M2.5 clearance holes", true);
        BeginSketch(pLid);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, LID_TOP, 5.2);
        Cut(EndSketch(), 1.6, "counterbores", true);
        BeginSketch(pLid);
        foreach (double x in ledX) Circle(x, ledY, LID_TOP, 5.4);
        Cut(EndSketch(), 0, "3 LED holes dia 5.4", true);
        // flexible button tabs: U-slot through the lid around each tab (hinge towards -Y)
        double tipY = BTN_FITTED[0][1] + TAB_END_GAP;          // tab free end, 4 mm beyond the post centre
        BeginSketch(pLid);
        foreach (double[] p in BTN_FITTED)
        {
            double c = p[0], h = TAB_W / 2;
            Rect3(new double[] { c - h - TAB_SLOT, TAB_HINGE_Y, LID_TOP }, new double[] { c - h, tipY, LID_TOP });
            Rect3(new double[] { c + h, TAB_HINGE_Y, LID_TOP }, new double[] { c + h + TAB_SLOT, tipY, LID_TOP });
        }
        double sideV = 4 * TAB_SLOT * (tipY - TAB_HINGE_Y) * LIDT;
        OpExpect(EndSketch(), true, LIDT, sideV * 0.9, sideV * 1.1, 0, "tab side slots 1 mm");
        BeginSketch(pLid);
        foreach (double[] p in BTN_FITTED)
            Rect3(new double[] { p[0] - TAB_W / 2 - TAB_SLOT, tipY, LID_TOP }, new double[] { p[0] + TAB_W / 2 + TAB_SLOT, tipY + TAB_SLOT, LID_TOP });
        double endV = 2 * (TAB_W + 2 * TAB_SLOT) * TAB_SLOT * LIDT;
        OpExpect(EndSketch(), true, LIDT, endV * 0.9, endV * 1.1, 0, "tab end slots 1 mm");
        // vents
        double[][] zones = { new double[] { 12.5, 48.5, 0, 27 }, new double[] { -43.5, 5.0, -2, 43 }, new double[] { -43.5, -8.0, -43.5, -33 } };
        foreach (double[] zr in zones)
        {
            BeginSketch(pLid);
            int n = Honeycomb(zr[0], zr[1], zr[2], zr[3], (u, v) => new double[] { u, v, LID_TOP }, new double[] { 0, 1, 0 });
            OpExpect(EndSketch(), true, LIDT, HexVol(n, LIDT) * 0.9, HexVol(n, LIDT) * 1.1, 0, "lid honeycomb X " + zr[0] + ".." + zr[1] + " (" + n + " cells)");
        }
        // labels: 6 mm bold, 1 mm deep (rev 5's 3.5 mm x 0.6 mm letters were too fine for the 0.6 mm nozzle)
        BeginSketch(pLid);
        // LEDs are only 7 mm apart: 5 mm letters, each centred over its LED (W is wider than N/D)
        string[] ledLab = { "W", "N", "D" };
        double[] ledW = { 0.95 * 5.0, 0.75 * 5.0, 0.75 * 5.0 };
        for (int i = 0; i < 3; i++) AddText(ledX[i] - ledW[i] / 2, ledY + 4.6, ledLab[i], 5.0);
        string[] btnLab = { "N", "D" };               // SW2 = GPIO13 normal, SW3 = GPIO12 danger
        for (int i = 0; i < 2; i++) AddText(BTN_FITTED[i][0] - 0.75 * 6.0 / 2, -19.0, btnLab[i], 6.0);
        Cut(EndSketch(), 1.0, "engraved labels W N D (5 mm, LEDs) and N D (6 mm, button tabs), 1 mm deep", true);
        CheckRebuild();
        FinishPart("DHM_Enclosure_Lid");
    }

    void AddText(double x, double y, string s, double h)
    {
        double[] p = ToSketch(x, y, LID_TOP);
        SketchText st = (SketchText)doc.InsertSketchText(p[0], p[1], 0, s, 0, 0, 0, 100, 0);
        if (st == null) throw new Exception("text insert failed: " + s);
        TextFormat tf = (TextFormat)st.GetTextFormat();
        tf.CharHeight = M(h); tf.Bold = true;
        st.SetTextFormat(false, tf);
    }

    // stand-in for the real board so the interference check can test the posts, tabs and light guide
    public void BuildDummyPcb()
    {
        L("== Dummy PCB (check only, not printed) ==");
        NewPart();
        string pB = Plane("Front Plane", PCB_BOT, new double[] { 0, 0, PCB_BOT });
        BeginSketch(pB);
        RoundRect(0, 0, PCB_BOT, PCB_HALF, 0);
        Extrude(EndSketch(), PCB_T, PCB_BOT, PCB_TOP + 20, "PCB 99.75 x 99.75 x 1.6");
        string pT = Plane("Front Plane", PCB_TOP, new double[] { 0, 0, PCB_TOP });
        BeginSketch(pT);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, PCB_TOP, 3.0);
        Cut(EndSketch(), PCB_T, "mounting holes", true);
        BeginSketch(pT);
        foreach (double[] p in BTN_FITTED) Rect3(new double[] { p[0] - 3, p[1] - 3, PCB_TOP }, new double[] { p[0] + 3, p[1] + 3, PCB_TOP });
        Extrude(EndSketch(), BTN_H, PCB_BOT, PCB_TOP + 20, "SW2 + SW3 6 x 6 x 4.3");
        BeginSketch(pT);
        foreach (double x in new double[] { 27.645, 34.645, 41.645 }) Circle(x, 35.125, PCB_TOP, 5.0);
        Extrude(EndSketch(), LED_H, PCB_BOT, PCB_TOP + 20, "3 LEDs 5 mm, 8.6 tall");
        int e = 0, w = 0;
        string path = System.IO.Path.Combine(outDir, "DHM_PCB_dummy_check_only.SLDPRT");
        ModelView mv = (ModelView)doc.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = true;
        doc.FeatureManager.EnableFeatureTree = true;
        doc.Extension.SaveAs(path, 0, 1, null, ref e, ref w);
        L("Saved " + path);
    }

    public void BuildAssemblyV6()
    {
        L("== Assembly rev 6 ==");
        // AddComponent5 needs each part loaded in SolidWorks first
        foreach (string p in new string[] { "DHM_Enclosure_Base", "DHM_Enclosure_Lid", "DHM_PCB_dummy_check_only", "DHM_Sliding_Bolt" })
        {
            int oe = 0, ow = 0;
            object od = sw.OpenDoc6(System.IO.Path.Combine(outDir, p + ".SLDPRT"), (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref oe, ref ow);
            if (od == null) throw new Exception("could not open " + p + " err " + oe);
        }
        string tpl = sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
        ModelDoc2 asm = (ModelDoc2)sw.NewDocument(tpl, 0, 0, 0);
        AssemblyDoc ad = (AssemblyDoc)asm;
        double[] ident = { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
        foreach (string p in new string[] { "DHM_Enclosure_Base", "DHM_Enclosure_Lid", "DHM_PCB_dummy_check_only" })
        {
            Component2 c = (Component2)ad.AddComponent5(System.IO.Path.Combine(outDir, p + ".SLDPRT"), 0, "", false, "", 0, 0, 0);
            if (c == null) throw new Exception("could not add " + p + " to the assembly");
            c.Transform2 = (MathTransform)mu.CreateTransform(ident);
            L("  + " + p);
        }
        string bp = System.IO.Path.Combine(outDir, "DHM_Sliding_Bolt.SLDPRT");
        double[][] tf = { ident, new double[] { -1, 0, 0, 0, -1, 0, 0, 0, 1, M(BOLT_X_POS + BOLT_X_NEG), 0, 0, 1, 0, 0, 0 } };
        foreach (double[] t in tf)
        {
            Component2 c = (Component2)ad.AddComponent5(bp, 0, "", false, "", 0, 0, 0);
            if (c != null) c.Transform2 = (MathTransform)mu.CreateTransform(t);
        }
        L("  + 2 sliding bolts (locked)");
        asm.ForceRebuild3(false);
        asm.ShowNamedView2("*Isometric", 7); asm.ViewZoomtofit2();
        int e = 0, w = 0;
        string ap = System.IO.Path.Combine(outDir, "DHM_Enclosure_Assembly.SLDASM");
        asm.Extension.SaveAs(ap, 0, 1, null, ref e, ref w);
        L("Saved " + ap);
    }

    public void ModifyPlunger()
    {
        OpenPart("DHM_Button_Plunger");
        double zb = PCB_TOP + BTN_H + 0.3, zt = LID_TOP + 1.5, zf = BASE_H - 3.0;
        SetDim("D1@Plane1", zb);
        SetDim("D1@Boss-Extrude1", zt - zb);
        SetDim("D1@Plane2", zf);
        SetDim("D1@Plane3", zf + 0.9);
        CheckRebuild();
        FinishPart("DHM_Button_Plunger");
    }

    // Open a saved part and list every feature with its dimensions (read-only)
    public void Inspect(string path)
    {
        int e = 0, w = 0;
        doc = (ModelDoc2)sw.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        if (doc == null) { L("could not open " + path + " err=" + e); return; }
        L("== " + doc.GetTitle() + " ==");
        Feature f = (Feature)doc.FirstFeature();
        while (f != null)
        {
            string t = f.GetTypeName2();
            if (t != "CommentsFolder" && t != "FavoriteFolder" && t != "HistoryFolder" && t != "SelectionSetFolder" && t != "SensorFolder" && t != "DocsFolder" && t != "DetailCabinet" && t != "SurfaceBodyFolder" && t != "SolidBodyFolder" && t != "EnvFolder" && t != "InkMarkupFolder" && t != "EqnFolder" && t != "MaterialFolder")
            {
                string dims = "";
                DisplayDimension dd = (DisplayDimension)f.GetFirstDisplayDimension();
                while (dd != null)
                {
                    Dimension dm = (Dimension)dd.GetDimension2(0);
                    dims += " " + dm.FullName + "=" + (dm.Value).ToString("0.###");
                    dd = (DisplayDimension)f.GetNextDisplayDimension(dd);
                }
                bool warn; int err = f.GetErrorCode2(out warn);
                L(f.Name + " [" + t + "]" + (f.IsSuppressed() ? " SUPPRESSED" : "") + (err != 0 ? " err=" + err : "") + dims);
            }
            f = (Feature)f.GetNextFeature();
        }
        L("Volume mm^3 = " + (Volume() * 1e9).ToString("F0"));
        double[] b = Box();
        if (b != null) L("Box mm: X " + (b[0]*1000).ToString("F2") + ".." + (b[3]*1000).ToString("F2") + "  Y " + (b[1]*1000).ToString("F2") + ".." + (b[4]*1000).ToString("F2") + "  Z " + (b[2]*1000).ToString("F2") + ".." + (b[5]*1000).ToString("F2"));
    }

    public void OpenAssembly()
    {
        int e = 0, w = 0;
        string path = System.IO.Path.Combine(outDir, "DHM_Enclosure_Assembly.SLDASM");
        ModelDoc2 a = (ModelDoc2)sw.OpenDoc6(path, (int)swDocumentTypes_e.swDocASSEMBLY, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        if (a == null) { L("could not open assembly err=" + e); return; }
        sw.ActivateDoc3(a.GetTitle(), false, 0, ref e);
        a.ForceRebuild3(false);
        a.ShowNamedView2("*Isometric", 7); a.ViewZoomtofit2();
        int s = 0;
        a.Extension.SaveAs(path, 0, 1, null, ref s, ref w);
        L("Assembly rebuilt and saved");
    }

    // Save an image of a document from a named view (for checking without the window being visible)
    public void Snap(string title, string view, string file)
    {
        int e = 0;
        ModelDoc2 d = (ModelDoc2)sw.ActivateDoc3(title, false, 0, ref e);
        if (d == null) { L("cannot activate " + title); return; }
        ModelView mv = (ModelView)d.ActiveView; if (mv != null) mv.EnableGraphicsUpdate = true;
        d.ShowNamedView2(view, -1); d.ViewZoomtofit2(); d.GraphicsRedraw2();
        bool ok = d.SaveBMP(file, 1400, 1000);
        L("Snap " + title + " " + view + " -> " + ok);
    }

    public void ListDocs()
    {
        object[] docs = (object[])sw.GetDocuments();
        foreach (object o in docs) { ModelDoc2 d = (ModelDoc2)o; L(d.GetTitle() + " | " + d.GetPathName()); }
    }

    public void TestCut(string title)
    {
        int e = 0;
        doc = (ModelDoc2)sw.ActivateDoc3(title, false, 0, ref e);
        Feature last = LastFeature();
        L("last feature: " + last.Name + " [" + last.GetTypeName2() + "]");
        Sketch skObj = (Sketch)last.GetSpecificFeature2();
        object segs = skObj.GetSketchSegments();
        L("segments: " + (segs == null ? 0 : ((object[])segs).Length));
        if (segs != null) foreach (object o in (object[])segs)
        {
            SketchSegment sg = (SketchSegment)o;
            L("  type=" + sg.GetType() + " construction=" + sg.ConstructionGeometry + " len=" + (sg.GetLength() * 1000).ToString("F2"));
        }
        Feature prev = (Feature)doc.FeatureByPositionReverse(1);
        L("previous feature: " + prev.Name + " [" + prev.GetTypeName2() + "]");
        string sk = last.Name;
        double v0 = Volume();
        object[][] variants = {
            new object[]{true, false, false, "blind 1.6 dir=F", 0, 1.6}, new object[]{true, false, true, "blind 1.6 dir=T", 0, 1.6},
            new object[]{true, false, false, "blind 1.0 dir=F", 0, 1.0}, new object[]{true, false, true, "blind 1.0 dir=T", 0, 1.0},
            new object[]{true, false, false, "thru dir=F", 1, 1.6}, new object[]{true, false, true, "thru dir=T", 1, 1.6} };
        foreach (object[] vr in variants)
        {
            doc.ClearSelection2(true); bool s = Sel(sk, "SKETCH");
            Feature f = doc.FeatureManager.FeatureCut4((bool)vr[0], (bool)vr[1], (bool)vr[2],
                (int)vr[4], (int)swEndConditions_e.swEndCondBlind, M((double)vr[5]), M((double)vr[5]),
                false, false, false, false, 0, 0, false, false, false, false,
                false, true, true, true, true, false,
                (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
            double v1 = Volume();
            L(vr[3] + ": sel=" + s + " f=" + (f == null ? "null" : f.Name) + " dV=" + ((v1 - v0) * 1e9).ToString("F1"));
            if (f != null) { doc.EditUndo2(1); L("   after undo dV=" + ((Volume() - v0) * 1e9).ToString("F1") + " last=" + LastFeature().Name); }
        }
    }

    public void CloseScratch(string title)
    {
        sw.CloseDoc(title);
        L("Closed " + title);
    }

    // ================= BASE =================
    public void BuildBase()
    {
        L("== Base ==");
        NewPart();

        // 1. solid block, rounded corners
        BeginSketch("Front Plane");
        RoundRect(0, 0, 0, OUT_HALF, R_OUT);
        Extrude(EndSketch(), BASE_H, 0, BASE_H, "outer block 106.55 x 106.55 x " + BASE_H);
        FilletVertical(OUT_HALF, R_OUT, "outer corners");

        // 2. cavity, leaves 2.4 floor
        string pTop = Plane("Front Plane", BASE_H, new double[] { 0, 0, BASE_H });
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, IN_HALF, R_IN);
        Cut(EndSketch(), BASE_H - FLOOR, "cavity 101.75 x 101.75 x " + (BASE_H - FLOOR), true);
        FilletVertical(IN_HALF, R_IN, "inner corners");

        // 3. PCB standoffs (dia 7, 5 high) on the floor
        string pFloor = Plane("Front Plane", FLOOR, new double[] { 0, 0, FLOOR });
        BeginSketch(pFloor);
        // 38 mm tall, so square 7 x 7 corner pillars fused into both walls instead of free-standing posts
        foreach (double sx in new double[] { -1, 1 }) foreach (double sy in new double[] { -1, 1 })
            RectXY(sx * (HOLE - 4.0), sy * (HOLE - 4.0), sx * IN_HALF, sy * IN_HALF, FLOOR);
        Extrude(EndSketch(), STANDOFF_H, 0, BASE_H, "4 x corner PCB pillars 7 x 7 x " + STANDOFF_H);

        // 4. heat-set insert holes (M2.5 insert: dia 3.6, 5 deep)
        string pSo = Plane("Front Plane", FLOOR + STANDOFF_H, new double[] { 0, 0, FLOOR + STANDOFF_H });
        BeginSketch(pSo);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, FLOOR + STANDOFF_H, 3.6);
        Cut(EndSketch(), 5.0, "insert holes dia 3.6 x 5", true);

        // 5. side-wall honeycomb, both X walls (sensor-side intake +X, warm-side -X)
        // each wall from its own plane 10 mm inside it, so only that wall is within reach
        int n = 0;
        foreach (double sx in new double[] { 40, -40 })
        {
            string pw = Plane("Right Plane", 40, new double[] { sx, 0, 10 });
            BeginSketch(pw);
            double xs = sx;
            // lower band: sensor modules hanging under the PCB; upper band: ESP32/regulator side
            n = Honeycomb(-42, 42, FLOOR + 3.0, PCB_BOT - 2.0,
                (u, v) => new double[] { xs, u, v }, new double[] { 0, 0, 1 });
            n += Honeycomb(-42, 42, PCB_TOP + 2.0, BASE_H - 3.0,
                (u, v) => new double[] { xs, u, v }, new double[] { 0, 0, 1 });
            Cut(EndSketch(), 16, "side-wall honeycomb X" + (sx > 0 ? "+" : "-") + " (" + n + " cells)", true);
        }

        // 6. floor intake honeycomb under the hanging sensor modules (clear of the keyholes)
        BeginSketch("Front Plane");
        n = Honeycomb(-18, 46, -42, 42, (u, v) => new double[] { u, v, 0 }, new double[] { 0, 1, 0 });
        Cut(EndSketch(), FLOOR + 0.5, "floor honeycomb, " + n + " cells", true);

        // 7. keyhole wall mounts (head dia 8, shank slot 4.2 wide, 8 long towards +Y)
        BeginSketch("Front Plane");
        Circle(-24.9, 28.0, 0, 8.0); Circle(-24.9, -28.0, 0, 8.0);
        Cut(EndSketch(), FLOOR + 0.5, "keyhole heads", true);
        BeginSketch("Front Plane");
        RectXY(-24.9 - 2.1, 30.0, -24.9 + 2.1, 37.0, 0); RectXY(-24.9 - 2.1, -26.0, -24.9 + 2.1, -19.0, 0);
        Cut(EndSketch(), FLOOR + 0.5, "keyhole slots 4.2 x 7", true);

        // 8. -Y wall: DC barrel jack and panel power switch
        string pFront = Plane("Top Plane", 40, new double[] { 0, -40, 10 });
        BeginSketch(pFront);
        Circle(15.725, -40, PCB_TOP + 6.5, 11.0);   // barrel jack, centre 6.5 above PCB
        Circle(-5.85, -40, PCB_TOP + 13.0, 6.4);    // mini toggle switch bushing
        Cut(EndSketch(), 16, "barrel-jack (dia 11) + switch (dia 6.4) holes", true);

        FinishPart("DHM_Enclosure_Base");
    }

    // ================= LID =================
    public void BuildLid()
    {
        L("== Lid ==");
        NewPart();
        string pTop = Plane("Front Plane", BASE_H, new double[] { 0, 0, BASE_H });

        // 1. lid plate
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, OUT_HALF, R_OUT);
        Extrude(EndSketch(), LIDT, BASE_H, LID_TOP, "lid plate 2.4");
        FilletVertical(OUT_HALF, R_OUT, "lid corners");

        // 2. locating lip (1.2 wide, 2 deep, 0.3 clearance to wall)
        BeginSketch(pTop);
        RoundRect(0, 0, BASE_H, IN_HALF - 0.4, 0);
        RoundRect(0, 0, BASE_H, IN_HALF - 1.5, 0);
        Extrude(EndSketch(), 2.0, BASE_H - 2.0, LID_TOP, "locating lip");

        // 3. clamp posts down to the PCB (dia 6.5)
        BeginSketch(pTop);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, BASE_H, 6.5);
        Extrude(EndSketch(), BASE_H - PCB_TOP, PCB_TOP, LID_TOP, "4 x clamp posts (" + (BASE_H - PCB_TOP) + " long)");

        // 4. LED light-guide block: LEDs are soldered flush, so it reaches down to 1.5 mm above the LED tops
        double[] ledX = { 27.645, 34.645, 41.645 }; double ledY = 35.125;
        double guide = BASE_H - (PCB_TOP + LED_H + 1.5);
        BeginSketch(pTop);
        RectXY(23.4, ledY - 4.0, 46.0, ledY + 4.0, BASE_H);
        Extrude(EndSketch(), guide, PCB_TOP, LID_TOP, "LED light-guide block (" + guide.ToString("F1") + " long)");

        // 5. no lid baffle any more: the PCB itself separates the warm parts above it
        //    from the sensor modules hanging below it, and a hanging wall could hit 35.5 mm parts

        string pLid = Plane("Front Plane", LID_TOP, new double[] { 0, 0, LID_TOP });

        // 6. screw holes + counterbores
        BeginSketch(pLid);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, LID_TOP, 2.9);
        Cut(EndSketch(), 0, "M2.5 clearance holes through posts", true);
        BeginSketch(pLid);
        foreach (double sx in new double[] { -HOLE, HOLE }) foreach (double sy in new double[] { -HOLE, HOLE }) Circle(sx, sy, LID_TOP, 5.2);
        Cut(EndSketch(), 1.6, "screw-head counterbores", false);

        // 7. LED light-pipe holes and button plunger holes
        BeginSketch(pLid);
        foreach (double x in ledX) Circle(x, ledY, LID_TOP, 5.4);
        Cut(EndSketch(), 0, "3 x LED light-pipe holes dia 5.4", true);
        BeginSketch(pLid);
        foreach (double x in new double[] { 26.125, 37.125 }) foreach (double y in new double[] { -7.375, -15.875, -25.125 }) Circle(x, y, LID_TOP, 6.2);
        Cut(EndSketch(), 0, "6 x button plunger holes dia 6.2", true);

        // 8. lid honeycomb: sensor zone, warm zone (ESP32), regulator corner
        double[][] zones = {
            new double[]{12.5, 48.5, 0, 27}, new double[]{-43.5, 5.0, -2, 43}, new double[]{-43.5, -8.0, -43.5, -33} };
        string[] zname = { "sensor zone", "ESP32 zone", "regulator zone" };
        for (int zi = 0; zi < 3; zi++)
        {
            double[] zr = zones[zi];
            BeginSketch(pLid);
            int n = Honeycomb(zr[0], zr[1], zr[2], zr[3], (u, v) => new double[] { u, v, LID_TOP }, new double[] { 0, 1, 0 });
            Cut(EndSketch(), LIDT, "lid honeycomb " + zname[zi] + " (" + n + " cells)", false);
        }

        // 9. engraved LED labels (W = Wi-Fi/blue, N = normal/green, D = danger/red)
        try
        {
            BeginSketch(pLid);
            string[] lab = { "W", "N", "D" };
            for (int i = 0; i < 3; i++)
            {
                double[] p = ToSketch(ledX[i] - 1.1, ledY + 5.0, LID_TOP);
                SketchText st = (SketchText)doc.InsertSketchText(p[0], p[1], 0, lab[i], 0, 0, 0, 100, 0);
                if (st != null)
                {
                    TextFormat tf = (TextFormat)st.GetTextFormat();
                    tf.CharHeight = M(3.5); tf.Bold = true;
                    st.SetTextFormat(false, tf);
                }
            }
            Cut(EndSketch(), 0.6, "engraved LED labels W N D", false);
        }
        catch (Exception ex) { L("  ! labels skipped: " + ex.Message); try { doc.SketchManager.InsertSketch(true); } catch { } }

        FinishPart("DHM_Enclosure_Lid");
    }

    // ================= BUTTON PLUNGER =================
    public void BuildPlunger()
    {
        L("== Button plunger ==");
        NewPart();
        // shaft dia 5.6 from 0.3 above the tact switch to 1.5 proud of the lid
        double zb = PCB_TOP + BTN_H + 0.3, zt = LID_TOP + 1.5, len = zt - zb;
        double zf = BASE_H - 3.0;                 // flange 77.0..77.9, cone to 79.6 (0.4 under the lid)
        string p0 = Plane("Front Plane", zb, new double[] { 0, 0, zb });
        BeginSketch(p0); Circle(0, 0, zb, 5.6);
        Extrude(EndSketch(), len, zb, zt, "shaft dia 5.6 x " + len.ToString("F1"));
        // retaining flange dia 9 x 0.9 just under the lid
        string p1 = Plane("Front Plane", zf, new double[] { 0, 0, zf });
        BeginSketch(p1); Circle(0, 0, zf, 9.0);
        Extrude(EndSketch(), 0.9, zb, zt, "flange dia 9 x 0.9");
        // 45 deg cone on top of the flange so it prints upside-down without support
        string p2 = Plane("Front Plane", zf + 0.9, new double[] { 0, 0, zf + 0.9 });
        double v0 = Volume(); bool done = false;
        BeginSketch(p2); Circle(0, 0, zf + 0.9, 9.0); string sk = EndSketch();
        foreach (bool dir in new bool[] { false, true }) foreach (bool ddir in new bool[] { false, true })
        {
            if (done) break;
            doc.ClearSelection2(true); Sel(sk, "SKETCH");
            Feature f = doc.FeatureManager.FeatureExtrusion3(true, false, dir,
                (int)swEndConditions_e.swEndCondBlind, 0, M(1.7), 0,
                true, false, ddir, false, 45.0 * Math.PI / 180.0, 0, false, false, false, false,
                true, true, true, (int)swStartConditions_e.swStartSketchPlane, 0, false);
            double[] b = Box();
            if (f != null && Volume() > v0 + 1e-12 && b[2] > M(zb) - 1e-6 && b[5] < M(zt) + 1e-6 && Math.Abs(b[3] - M(4.5)) < 1e-6)
            { L("  + 45 deg support-free cone"); done = true; continue; }
            if (f != null) doc.EditUndo2(1);
        }
        if (!done) L("  ! cone skipped (flange still works, may need a small support)");
        FinishPart("DHM_Button_Plunger");
    }

    // ================= ASSEMBLY (visual check) =================
    public void BuildAssembly()
    {
        L("== Assembly ==");
        string tpl = sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
        ModelDoc2 asm = (ModelDoc2)sw.NewDocument(tpl, 0, 0, 0);
        AssemblyDoc ad = (AssemblyDoc)asm;
        string[] parts = { "DHM_Enclosure_Base", "DHM_Enclosure_Lid" };
        double[] ident = { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
        foreach (string p in parts)
        {
            string path = System.IO.Path.Combine(outDir, p + ".SLDPRT");
            Component2 c = (Component2)ad.AddComponent5(path, 0, "", false, "", 0, 0, 0);
            if (c == null) { L("  ! could not add " + p); continue; }
            c.Transform2 = (MathTransform)mu.CreateTransform(ident);
            L("  + " + p);
        }
        // plungers in the 6 button holes
        string pl = System.IO.Path.Combine(outDir, "DHM_Button_Plunger.SLDPRT");
        foreach (double x in new double[] { 26.125, 37.125 }) foreach (double y in new double[] { -7.375, -15.875, -25.125 })
        {
            Component2 c = (Component2)ad.AddComponent5(pl, 0, "", false, "", 0, 0, 0);
            if (c == null) continue;
            double[] t = { 1, 0, 0, 0, 1, 0, 0, 0, 1, M(x), M(y), 0, 1, 0, 0, 0 };
            c.Transform2 = (MathTransform)mu.CreateTransform(t);
        }
        asm.ForceRebuild3(false);
        asm.ShowNamedView2("*Isometric", 7);
        asm.ViewZoomtofit2();
        int e = 0, w = 0;
        string ap = System.IO.Path.Combine(outDir, "DHM_Enclosure_Assembly.SLDASM");
        bool ok = asm.Extension.SaveAs(ap, 0, 1, null, ref e, ref w);
        L("Saved " + ap + " ok=" + ok);
    }
}
