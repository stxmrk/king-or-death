using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace KingOrDeath.Mapping {
    public enum Glyph {
        Terrain, Paint, Objects, Players, Water, Select, Erase,
        New, Open, Save, Undo, Redo, Play, Exit,
        Raise, Lower, Smooth, Flatten, Noise, Terrace,
        ShapeSoft, ShapeHard, ShapeNoise, ShapeRidge, ShapeSquare,
        Move, RotateLeft, RotateRight, Copy, Delete, Focus,
        Grid, House, Ore, Crate, Bush, Rock,
        Units, Scenario, Road, River, Dice, Eye, GridLines, Region, Trigger, Wall,
    }

    // Line icons drawn in the element's text colour, so hover and active states recolour them from USS.
    public sealed class EdIcon : VisualElement {
        readonly Glyph glyph;

        public EdIcon(Glyph g) {
            glyph = g;
            pickingMode = PickingMode.Ignore;
            AddToClassList("ed-icon");
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext ctx) {
            var r = contentRect;
            float s = Mathf.Min(r.width, r.height);
            if (s <= 0) return;
            var o = new Vector2(r.x + (r.width - s) / 2, r.y + (r.height - s) / 2);
            var p = ctx.painter2D;
            var c = resolvedStyle.color;
            p.strokeColor = c;
            p.fillColor = c;
            p.lineWidth = Mathf.Max(1.4f, s * .085f);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s; // 0..1 box
            void Line(params Vector2[] pts) {
                p.BeginPath();
                p.MoveTo(pts[0]);
                for (int i = 1; i < pts.Length; i++) p.LineTo(pts[i]);
                p.Stroke();
            }
            void Shape(bool fill, params Vector2[] pts) {
                p.BeginPath();
                p.MoveTo(pts[0]);
                for (int i = 1; i < pts.Length; i++) p.LineTo(pts[i]);
                p.ClosePath();
                if (fill) p.Fill();
                else p.Stroke();
            }
            void Circle(float x, float y, float radius, bool fill = false) {
                p.BeginPath();
                p.Arc(P(x, y), radius * s, 0, 360);
                if (fill) p.Fill();
                else p.Stroke();
            }
            void Arc(float x, float y, float radius, float from, float to) {
                p.BeginPath();
                p.Arc(P(x, y), radius * s, from, to);
                p.Stroke();
            }
            switch (glyph) {
                case Glyph.Terrain:
                    Shape(false, P(.06f, .84f), P(.36f, .3f), P(.52f, .56f), P(.66f, .4f), P(.94f, .84f));
                    Line(P(.28f, .44f), P(.36f, .5f), P(.44f, .43f));
                    break;
                case Glyph.Paint:
                    Line(P(.86f, .12f), P(.46f, .52f));
                    Shape(true, P(.46f, .46f), P(.56f, .56f), P(.4f, .78f), P(.14f, .88f), P(.24f, .62f));
                    break;
                case Glyph.Objects:
                    Shape(false, P(.5f, .08f), P(.8f, .48f), P(.64f, .48f), P(.86f, .76f), P(.14f, .76f), P(.36f, .48f), P(.2f, .48f));
                    Line(P(.5f, .76f), P(.5f, .92f));
                    break;
                case Glyph.Players:
                    Line(P(.24f, .92f), P(.24f, .08f));
                    Shape(true, P(.24f, .1f), P(.82f, .24f), P(.24f, .44f));
                    Line(P(.1f, .92f), P(.5f, .92f));
                    break;
                case Glyph.Water:
                    for (int i = 0; i < 3; i++) {
                        float y = .3f + i * .2f;
                        p.BeginPath();
                        p.MoveTo(P(.08f, y));
                        p.BezierCurveTo(P(.25f, y - .12f), P(.35f, y + .12f), P(.5f, y));
                        p.BezierCurveTo(P(.65f, y - .12f), P(.75f, y + .12f), P(.92f, y));
                        p.Stroke();
                    }
                    break;
                case Glyph.Select:
                    Shape(true, P(.2f, .08f), P(.2f, .78f), P(.38f, .62f), P(.52f, .92f), P(.62f, .87f), P(.48f, .58f), P(.72f, .58f));
                    break;
                case Glyph.Erase:
                    Shape(false, P(.38f, .16f), P(.9f, .5f), P(.62f, .86f), P(.1f, .52f));
                    Line(P(.24f, .61f), P(.5f, .78f));
                    Line(P(.08f, .94f), P(.92f, .94f));
                    break;
                case Glyph.New:
                    Shape(false, P(.2f, .08f), P(.62f, .08f), P(.8f, .26f), P(.8f, .92f), P(.2f, .92f));
                    Line(P(.5f, .4f), P(.5f, .72f));
                    Line(P(.34f, .56f), P(.66f, .56f));
                    break;
                case Glyph.Open:
                    Shape(false, P(.08f, .24f), P(.38f, .24f), P(.46f, .34f), P(.92f, .34f), P(.92f, .84f), P(.08f, .84f));
                    break;
                case Glyph.Save:
                    Shape(false, P(.12f, .1f), P(.74f, .1f), P(.9f, .26f), P(.9f, .9f), P(.12f, .9f));
                    Shape(false, P(.3f, .1f), P(.66f, .1f), P(.66f, .34f), P(.3f, .34f));
                    Shape(false, P(.28f, .56f), P(.74f, .56f), P(.74f, .9f), P(.28f, .9f));
                    break;
                case Glyph.Undo:
                case Glyph.RotateLeft:
                    Arc(.52f, .56f, .3f, 200, 450);
                    Shape(true, P(.08f, .5f), P(.34f, .42f), P(.24f, .7f));
                    break;
                case Glyph.Redo:
                case Glyph.RotateRight:
                    Arc(.48f, .56f, .3f, 90, 340);
                    Shape(true, P(.92f, .5f), P(.66f, .42f), P(.76f, .7f));
                    break;
                case Glyph.Play:
                    Shape(true, P(.26f, .12f), P(.86f, .5f), P(.26f, .88f));
                    break;
                case Glyph.Exit:
                    Line(P(.56f, .14f), P(.18f, .14f), P(.18f, .86f), P(.56f, .86f));
                    Line(P(.42f, .5f), P(.92f, .5f));
                    Line(P(.74f, .32f), P(.92f, .5f), P(.74f, .68f));
                    break;
                case Glyph.Raise:
                    Line(P(.08f, .88f), P(.92f, .88f));
                    Shape(true, P(.5f, .12f), P(.82f, .52f), P(.18f, .52f));
                    Line(P(.5f, .5f), P(.5f, .76f));
                    break;
                case Glyph.Lower:
                    Line(P(.08f, .12f), P(.92f, .12f));
                    Shape(true, P(.5f, .88f), P(.82f, .48f), P(.18f, .48f));
                    Line(P(.5f, .24f), P(.5f, .5f));
                    break;
                case Glyph.Smooth:
                    p.BeginPath();
                    p.MoveTo(P(.06f, .64f));
                    p.BezierCurveTo(P(.3f, .2f), P(.7f, .2f), P(.94f, .64f));
                    p.Stroke();
                    Line(P(.06f, .84f), P(.94f, .84f));
                    break;
                case Glyph.Flatten:
                    Shape(false, P(.06f, .86f), P(.26f, .4f), P(.74f, .4f), P(.94f, .86f));
                    Line(P(.4f, .22f), P(.6f, .22f));
                    break;
                case Glyph.Noise:
                    Line(P(.06f, .7f), P(.2f, .36f), P(.34f, .6f), P(.5f, .2f), P(.64f, .58f), P(.8f, .3f), P(.94f, .7f));
                    Line(P(.06f, .88f), P(.94f, .88f));
                    break;
                case Glyph.Terrace:
                    Line(P(.06f, .88f), P(.06f, .68f), P(.34f, .68f), P(.34f, .48f), P(.62f, .48f), P(.62f, .28f), P(.94f, .28f));
                    break;
                case Glyph.ShapeSoft:
                    for (int i = 1; i <= 3; i++) {
                        p.strokeColor = new Color(c.r, c.g, c.b, c.a * (1.1f - i * .28f));
                        Circle(.5f, .5f, .13f * i);
                    }
                    break;
                case Glyph.ShapeHard:
                    Circle(.5f, .5f, .38f, true);
                    break;
                case Glyph.ShapeNoise:
                    foreach (var d in new[] { new Vector3(.3f, .3f, .09f), new Vector3(.66f, .28f, .07f), new Vector3(.5f, .55f, .11f), new Vector3(.24f, .7f, .06f), new Vector3(.74f, .7f, .08f) })
                        Circle(d.x, d.y, d.z, true);
                    break;
                case Glyph.ShapeRidge:
                    Shape(true, P(.12f, .62f), P(.5f, .3f), P(.88f, .62f), P(.5f, .5f));
                    break;
                case Glyph.ShapeSquare:
                    Shape(false, P(.16f, .16f), P(.84f, .16f), P(.84f, .84f), P(.16f, .84f));
                    break;
                case Glyph.Move:
                    Line(P(.5f, .06f), P(.5f, .94f));
                    Line(P(.06f, .5f), P(.94f, .5f));
                    Line(P(.38f, .18f), P(.5f, .06f), P(.62f, .18f));
                    Line(P(.38f, .82f), P(.5f, .94f), P(.62f, .82f));
                    Line(P(.18f, .38f), P(.06f, .5f), P(.18f, .62f));
                    Line(P(.82f, .38f), P(.94f, .5f), P(.82f, .62f));
                    break;
                case Glyph.Copy:
                    Shape(false, P(.34f, .1f), P(.9f, .1f), P(.9f, .66f), P(.34f, .66f));
                    Line(P(.22f, .34f), P(.1f, .34f), P(.1f, .9f), P(.66f, .9f), P(.66f, .78f));
                    break;
                case Glyph.Delete:
                    Line(P(.14f, .22f), P(.86f, .22f));
                    Line(P(.38f, .22f), P(.42f, .1f), P(.58f, .1f), P(.62f, .22f));
                    Shape(false, P(.22f, .22f), P(.3f, .92f), P(.7f, .92f), P(.78f, .22f));
                    Line(P(.42f, .38f), P(.44f, .78f));
                    Line(P(.58f, .38f), P(.56f, .78f));
                    break;
                case Glyph.Focus:
                    Circle(.5f, .5f, .3f);
                    Circle(.5f, .5f, .07f, true);
                    Line(P(.5f, .04f), P(.5f, .2f));
                    Line(P(.5f, .8f), P(.5f, .96f));
                    Line(P(.04f, .5f), P(.2f, .5f));
                    Line(P(.8f, .5f), P(.96f, .5f));
                    break;
                case Glyph.Grid:
                    for (int y = 0; y < 2; y++)
                        for (int x = 0; x < 2; x++)
                            Shape(false, P(.12f + x * .42f, .12f + y * .42f), P(.46f + x * .42f, .12f + y * .42f), P(.46f + x * .42f, .46f + y * .42f), P(.12f + x * .42f, .46f + y * .42f));
                    break;
                case Glyph.House:
                    Shape(false, P(.08f, .48f), P(.5f, .1f), P(.92f, .48f));
                    Line(P(.2f, .44f), P(.2f, .9f), P(.8f, .9f), P(.8f, .44f));
                    Shape(false, P(.42f, .9f), P(.42f, .64f), P(.58f, .64f), P(.58f, .9f));
                    break;
                case Glyph.Ore:
                    Shape(false, P(.1f, .86f), P(.22f, .46f), P(.5f, .3f), P(.8f, .44f), P(.92f, .86f));
                    Shape(true, P(.42f, .52f), P(.56f, .46f), P(.62f, .6f), P(.48f, .66f));
                    break;
                case Glyph.Crate:
                    Shape(false, P(.12f, .2f), P(.88f, .2f), P(.88f, .88f), P(.12f, .88f));
                    Line(P(.12f, .2f), P(.88f, .88f));
                    Line(P(.88f, .2f), P(.12f, .88f));
                    break;
                case Glyph.Bush:
                    Circle(.32f, .58f, .2f);
                    Circle(.66f, .56f, .22f);
                    Circle(.5f, .36f, .2f);
                    Line(P(.1f, .9f), P(.9f, .9f));
                    break;
                case Glyph.Wall:
                    for (int i = 0; i < 4; i++) {
                        float x = .14f + i * .24f;
                        Shape(false, P(x - .08f, .9f), P(x - .08f, .3f), P(x, .12f), P(x + .08f, .3f), P(x + .08f, .9f));
                    }
                    Line(P(.04f, .52f), P(.96f, .52f));
                    break;
                case Glyph.Region:
                    for (int i = 0; i < 12; i += 2) Arc(.5f, .54f, .36f, i * 30, i * 30 + 30);
                    Line(P(.5f, .54f), P(.5f, .08f));
                    Shape(true, P(.5f, .08f), P(.8f, .17f), P(.5f, .27f));
                    break;
                case Glyph.Trigger:
                    Shape(true, P(.6f, .04f), P(.2f, .56f), P(.46f, .56f), P(.36f, .96f), P(.8f, .4f), P(.54f, .4f));
                    break;
                case Glyph.Units:
                    Circle(.5f, .26f, .15f);
                    Line(P(.2f, .9f), P(.24f, .6f), P(.36f, .48f), P(.64f, .48f), P(.76f, .6f), P(.8f, .9f));
                    Line(P(.86f, .1f), P(.86f, .74f));
                    Line(P(.78f, .58f), P(.94f, .58f));
                    break;
                case Glyph.Scenario:
                    Shape(false, P(.24f, .14f), P(.84f, .14f), P(.84f, .78f), P(.24f, .78f));
                    Line(P(.12f, .86f), P(.72f, .86f), P(.72f, .78f));
                    Line(P(.12f, .86f), P(.12f, .26f), P(.24f, .26f));
                    Line(P(.38f, .34f), P(.7f, .34f));
                    Line(P(.38f, .48f), P(.7f, .48f));
                    Line(P(.38f, .62f), P(.6f, .62f));
                    break;
                case Glyph.Road:
                    Line(P(.18f, .94f), P(.42f, .06f));
                    Line(P(.82f, .94f), P(.58f, .06f));
                    Line(P(.5f, .18f), P(.5f, .3f));
                    Line(P(.5f, .46f), P(.5f, .58f));
                    Line(P(.5f, .74f), P(.5f, .88f));
                    break;
                case Glyph.River:
                    p.BeginPath();
                    p.MoveTo(P(.2f, .06f));
                    p.BezierCurveTo(P(.6f, .3f), P(.1f, .6f), P(.5f, .94f));
                    p.Stroke();
                    p.BeginPath();
                    p.MoveTo(P(.5f, .06f));
                    p.BezierCurveTo(P(.9f, .3f), P(.4f, .6f), P(.8f, .94f));
                    p.Stroke();
                    break;
                case Glyph.Dice:
                    Shape(false, P(.14f, .14f), P(.86f, .14f), P(.86f, .86f), P(.14f, .86f));
                    Circle(.32f, .32f, .06f, true);
                    Circle(.5f, .5f, .06f, true);
                    Circle(.68f, .68f, .06f, true);
                    break;
                case Glyph.Eye:
                    p.BeginPath();
                    p.MoveTo(P(.06f, .5f));
                    p.BezierCurveTo(P(.3f, .16f), P(.7f, .16f), P(.94f, .5f));
                    p.BezierCurveTo(P(.7f, .84f), P(.3f, .84f), P(.06f, .5f));
                    p.Stroke();
                    Circle(.5f, .5f, .12f, true);
                    break;
                case Glyph.GridLines:
                    for (int i = 0; i < 3; i++) {
                        Line(P(.2f + i * .3f, .08f), P(.2f + i * .3f, .92f));
                        Line(P(.08f, .2f + i * .3f), P(.92f, .2f + i * .3f));
                    }
                    break;
                case Glyph.Rock:
                    Shape(false, P(.08f, .86f), P(.2f, .44f), P(.46f, .2f), P(.72f, .3f), P(.92f, .62f), P(.86f, .86f));
                    Line(P(.46f, .2f), P(.5f, .52f), P(.72f, .3f));
                    break;
            }
        }
    }

    // World marks over the map: coloured start rings, the selected and hovered objects, all in panel space.
    sealed class EditorOverlay : VisualElement {
        readonly RuntimeMapEditor editor;

        public EditorOverlay(RuntimeMapEditor e) {
            editor = e;
            pickingMode = PickingMode.Ignore;
            AddToClassList("ed-overlay");
            generateVisualContent += Draw;
        }

        void Ring(Painter2D p, Camera cam, Vector3 at, float radius, Color c, float width, int segments = 48) {
            p.strokeColor = c;
            p.lineWidth = width;
            p.BeginPath();
            for (int i = 0; i <= segments; i++) {
                float a = i * Mathf.PI * 2 / segments;
                var w = at + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                w.y = editor.terrain.SampleHeight(w) + .2f;
                var s = RuntimePanelUtils.CameraTransformWorldToPanel(panel, w, cam);
                if (i == 0) p.MoveTo(s);
                else p.LineTo(s);
            }
            p.Stroke();
        }

        Vector2 Panel(Vector2 screen) => RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, UnityEngine.Screen.height - screen.y));

        // Around the pointer: a 4 m grid (16 m lines brighter) and contour lines every 2 m of height (10 m brighter).
        void DrawGrid(Painter2D p, Camera cam) {
            var t = editor.terrain;
            var size = editor.document.size;
            var c = editor.CursorOnMap ? editor.Cursor : editor.FocusPoint;
            const float reach = 64, step = 4, cell = 2;
            Vector2 At(float x, float z) => RuntimePanelUtils.CameraTransformWorldToPanel(panel, new Vector3(x, t.SampleHeight(new Vector3(x, 0, z)) + .25f, z), cam);
            float x0 = Mathf.Max(0, Mathf.Floor((c.x - reach) / step) * step), x1 = Mathf.Min(size.x, c.x + reach);
            float z0 = Mathf.Max(0, Mathf.Floor((c.z - reach) / step) * step), z1 = Mathf.Min(size.z, c.z + reach);
            foreach (bool major in new[] { false, true }) {
                p.strokeColor = major ? new Color(1, 1, 1, .32f) : new Color(1, 1, 1, .12f);
                p.lineWidth = major ? 1.4f : 1;
                p.BeginPath();
                for (float x = x0; x <= x1; x += step) {
                    if ((Mathf.RoundToInt(x) % 16 == 0) != major) continue;
                    p.MoveTo(At(x, z0));
                    for (float z = z0 + step; z <= z1; z += step) p.LineTo(At(x, z));
                }
                for (float z = z0; z <= z1; z += step) {
                    if ((Mathf.RoundToInt(z) % 16 == 0) != major) continue;
                    p.MoveTo(At(x0, z));
                    for (float x = x0 + step; x <= x1; x += step) p.LineTo(At(x, z));
                }
                p.Stroke();
            }
            // marching squares over a 2 m lattice
            int n = Mathf.CeilToInt(reach * 2 / cell);
            var h = new float[n + 1, n + 1];
            float ox = c.x - reach, oz = c.z - reach;
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n; j++) h[i, j] = t.SampleHeight(new Vector3(ox + i * cell, 0, oz + j * cell));
            foreach (bool major in new[] { false, true }) {
                p.strokeColor = major ? new Color(.95f, .82f, .5f, .75f) : new Color(.95f, .82f, .5f, .35f);
                p.lineWidth = major ? 1.6f : 1;
                p.BeginPath();
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++) {
                        float a = h[i, j], b = h[i + 1, j], cc = h[i + 1, j + 1], d = h[i, j + 1];
                        float lo = Mathf.Min(Mathf.Min(a, b), Mathf.Min(cc, d)), hi = Mathf.Max(Mathf.Max(a, b), Mathf.Max(cc, d));
                        for (float level = Mathf.Ceil(lo / 2) * 2; level <= hi; level += 2) {
                            if ((Mathf.RoundToInt(level) % 10 == 0) != major) continue;
                            var cross = new List<Vector2>(4);
                            void Edge(float va, float vb, Vector2 pa, Vector2 pb) {
                                if (va < level != vb < level) cross.Add(Vector2.Lerp(pa, pb, (level - va) / (vb - va)));
                            }
                            Vector2 A = new Vector2(i, j), B = new Vector2(i + 1, j), C = new Vector2(i + 1, j + 1), D = new Vector2(i, j + 1);
                            Edge(a, b, A, B);
                            Edge(b, cc, B, C);
                            Edge(cc, d, C, D);
                            Edge(d, a, D, A);
                            for (int k = 0; k + 1 < cross.Count; k += 2) {
                                var w0 = new Vector3(ox + cross[k].x * cell, level + .3f, oz + cross[k].y * cell);
                                var w1 = new Vector3(ox + cross[k + 1].x * cell, level + .3f, oz + cross[k + 1].y * cell);
                                p.MoveTo(RuntimePanelUtils.CameraTransformWorldToPanel(panel, w0, cam));
                                p.LineTo(RuntimePanelUtils.CameraTransformWorldToPanel(panel, w1, cam));
                            }
                        }
                    }
                p.Stroke();
            }
        }

        // The path being laid: its smooth course, the clicked points and a dashed leg to the cursor.
        void DrawPath(Painter2D p, Camera cam) {
            var points = editor.PathPoints;
            if (editor.tool != EditorTool.Paths || points.Count == 0) return;
            var color = editor.CurrentPath == PathKind.Road ? new Color(.95f, .78f, .45f, .95f) : editor.CurrentPath == PathKind.Wall ? new Color(.85f, .55f, .3f, .95f) : new Color(.35f, .7f, 1f, .95f);
            Vector2 Screen(Vector3 w) => RuntimePanelUtils.CameraTransformWorldToPanel(panel, w + Vector3.up * .3f, cam);
            if (points.Count >= 2) {
                var curve = editor.Curve(points, 2);
                p.strokeColor = new Color(0, 0, 0, .5f);
                p.lineWidth = 6;
                p.BeginPath();
                p.MoveTo(Screen(curve[0]));
                foreach (var q in curve) p.LineTo(Screen(q));
                p.Stroke();
                p.strokeColor = color;
                p.lineWidth = 3;
                p.BeginPath();
                p.MoveTo(Screen(curve[0]));
                foreach (var q in curve) p.LineTo(Screen(q));
                p.Stroke();
            }
            if (editor.CursorOnMap) {
                p.strokeColor = new Color(color.r, color.g, color.b, .5f);
                p.lineWidth = 2;
                p.BeginPath();
                p.MoveTo(Screen(points[points.Count - 1]));
                p.LineTo(Screen(editor.Cursor));
                p.Stroke();
            }
            foreach (var q in points) {
                var s = Screen(q);
                p.fillColor = Color.black;
                p.BeginPath();
                p.Arc(s, 6, 0, 360);
                p.Fill();
                p.fillColor = color;
                p.BeginPath();
                p.Arc(s, 4.5f, 0, 360);
                p.Fill();
            }
        }

        void Draw(MeshGenerationContext ctx) {
            var cam = editor.View;
            if (!cam || panel == null || !editor.terrain) return;
            var p = ctx.painter2D;
            // units: a small ring in their side's colour (Crown teal, Ashen red, wild grey)
            var eye = cam.transform.position;
            foreach (var o in editor.placed) {
                if (!o) continue;
                var item = editor.catalog.Find(o.data.assetId);
                if (!item.unit || (o.transform.position - eye).sqrMagnitude > 300 * 300 || cam.WorldToScreenPoint(o.transform.position).z <= 0) continue;
                var c = item.faction == Faction.Player ? new Color(.25f, .78f, .8f, .9f) : item.faction == Faction.Enemy ? new Color(.92f, .28f, .2f, .9f) : new Color(.75f, .75f, .7f, .8f);
                Ring(p, cam, o.transform.position, item.unitKind == UnitKind.Wagon ? 1.8f : .9f, c, 2, 16);
            }
            if (editor.ShowGrid) DrawGrid(p, cam);
            // regions: faint everywhere, clear in the Regions tool, the picked one in gold
            bool regions = editor.tool == EditorTool.Regions;
            foreach (var r in editor.Script.regions) {
                var at = r.Centre;
                if (cam.WorldToScreenPoint(at).z <= 0) continue;
                var c = r == editor.SelectedRegion && regions ? new Color(.95f, .8f, .45f, 1) : new Color(.45f, .72f, 1f, regions ? .9f : .35f);
                Ring(p, cam, at, r.radius, c, regions ? 2.2f : 1.4f);
            }
            DrawPath(p, cam);
            for (int s = 0; s < 8; s++) {
                var castle = editor.Castle(s);
                if (!castle || cam.WorldToScreenPoint(castle.transform.position).z <= 0) continue;
                var c = RuntimeMapEditor.SlotColors[s];
                Ring(p, cam, castle.transform.position, 11, new Color(c.r, c.g, c.b, .9f), 3);
                Ring(p, cam, castle.transform.position, 12.5f, new Color(0, 0, 0, .45f), 1.5f);
            }
            void Mark(RuntimeMapObject o, Color color) {
                if (!o || cam.WorldToScreenPoint(o.transform.position).z <= 0) return;
                var item = editor.catalog.Find(o.data.assetId);
                float radius = Mathf.Max(1.2f, Mathf.Max(item.footprint.x, item.footprint.y) * o.transform.localScale.x * .6f);
                Ring(p, cam, o.transform.position, radius, color, 2.4f, editor.Selected.Count > 60 ? 16 : 48);
            }
            foreach (var o in editor.Selected) Mark(o, new Color(.95f, .8f, .45f, 1));
            if (editor.Hover && !editor.Selected.Contains(editor.Hover)) Mark(editor.Hover, new Color(1, 1, 1, .55f));
            if (editor.Boxing) {
                // the selection box, from where the drag began to the pointer
                Vector2 a = Panel(editor.BoxFrom), b = Panel(Input.mousePosition);
                p.fillColor = new Color(.95f, .8f, .45f, .08f);
                p.strokeColor = new Color(.95f, .8f, .45f, .9f);
                p.lineWidth = 1.5f;
                p.BeginPath();
                p.MoveTo(a);
                p.LineTo(new Vector2(b.x, a.y));
                p.LineTo(b);
                p.LineTo(new Vector2(a.x, b.y));
                p.ClosePath();
                p.Fill();
                p.Stroke();
            }
        }
    }

    // The minimap: the map rendered from straight above (re-rendered after changes), castles and the camera's view.
    // Click or drag to move the camera there.
    sealed class MinimapView : VisualElement {
        readonly RuntimeMapEditor editor;
        bool dragging;

        public MinimapView(RuntimeMapEditor e) {
            editor = e;
            AddToClassList("ed-mini-map");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(ev => {
                dragging = true;
                this.CapturePointer(ev.pointerId);
                Jump(ev.localPosition);
            });
            RegisterCallback<PointerMoveEvent>(ev => {
                if (dragging) Jump(ev.localPosition);
            });
            RegisterCallback<PointerUpEvent>(ev => {
                dragging = false;
                this.ReleasePointer(ev.pointerId);
            });
        }

        Vector2 ToMap(Vector3 w) {
            var size = editor.document.size;
            var r = contentRect;
            return new Vector2(w.x / size.x * r.width, (1 - w.z / size.z) * r.height);
        }

        void Jump(Vector2 local) {
            var size = editor.document.size;
            var r = contentRect;
            editor.FocusOnKeepZoom(new Vector3(Mathf.Clamp01(local.x / r.width) * size.x, 0, (1 - Mathf.Clamp01(local.y / r.height)) * size.z));
        }

        public void Tick() {
            style.backgroundImage = Background.FromRenderTexture(editor.MinimapTexture);
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext ctx) {
            if (editor.document == null || !editor.View || !editor.terrain) return;
            var p = ctx.painter2D;
            // what the camera sees: the screen corners on the ground
            var cam = editor.View;
            var corners = new List<Vector2>();
            foreach (var v in new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) }) {
                var ray = cam.ViewportPointToRay(v);
                var plane = new Plane(Vector3.up, new Vector3(0, editor.terrain.SampleHeight(cam.transform.position + cam.transform.forward * 50), 0));
                if (!plane.Raycast(ray, out float d) || d > 4000) d = 4000;
                corners.Add(ToMap(ray.GetPoint(d)));
            }
            p.strokeColor = new Color(1, 1, 1, .85f);
            p.lineWidth = 1.5f;
            p.BeginPath();
            p.MoveTo(corners[0]);
            for (int i = 1; i < 4; i++) p.LineTo(corners[i]);
            p.ClosePath();
            p.Stroke();
            for (int s = 0; s < 8; s++) {
                var castle = editor.Castle(s);
                if (!castle) continue;
                var at = ToMap(castle.transform.position);
                p.fillColor = Color.black;
                p.BeginPath();
                p.Arc(at, 6.5f, 0, 360);
                p.Fill();
                p.fillColor = RuntimeMapEditor.SlotColors[s];
                p.BeginPath();
                p.Arc(at, 5, 0, 360);
                p.Fill();
            }
        }
    }

    public sealed partial class RuntimeMapEditor {
        // ---------- minimap ----------

        Camera minimapCamera;
        RenderTexture minimapTexture;
        bool minimapDirty = true;
        float minimapAt;

        public RenderTexture MinimapTexture => minimapTexture;
        public RuntimeMapObject Hover => hover;

        public void FocusOnKeepZoom(Vector3 p) => focus = p;
        public Vector3 FocusPoint => focus;

        // The map's picture for "My maps": the minimap, rendered now, next to the .kodmap.
        void SavePreview() {
            try {
                minimapDirty = true;
                minimapAt = 0;
                bool was = stroke;
                stroke = false;
                TickMinimap();
                stroke = was;
                var active = RenderTexture.active;
                RenderTexture.active = minimapTexture;
                var tex = new Texture2D(minimapTexture.width, minimapTexture.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                tex.Apply();
                RenderTexture.active = active;
                var scaled = tex.EncodeToPNG();
                Destroy(tex);
                System.IO.File.WriteAllBytes(System.IO.Path.ChangeExtension(MapStorage.PathFor(MapStorage.Folder, document.id), ".png"), scaled);
            } catch (System.Exception e) {
                Debug.LogWarning("Map preview not saved: " + e.Message); // a map without a picture is still saved
            }
        }

        void MarkMinimap() => minimapDirty = true;

        void TickMinimap() {
            if (!minimapDirty || Time.unscaledTime < minimapAt || stroke) return;
            minimapDirty = false;
            minimapAt = Time.unscaledTime + .4f;
            if (!minimapTexture) minimapTexture = new RenderTexture(512, 512, 24) { name = "Editor minimap" };
            if (!minimapCamera) {
                minimapCamera = new GameObject("Minimap camera").AddComponent<Camera>();
                minimapCamera.transform.SetParent(transform);
                minimapCamera.orthographic = true;
                minimapCamera.enabled = false;
                minimapCamera.clearFlags = CameraClearFlags.SolidColor;
                minimapCamera.backgroundColor = new Color(.06f, .08f, .09f);
                minimapCamera.cullingMask = ~(1 << HelperLayer);
            }
            var size = document.size;
            minimapCamera.orthographicSize = size.z / 2;
            minimapCamera.aspect = 1;
            minimapCamera.transform.SetPositionAndRotation(new Vector3(size.x / 2, 600, size.z / 2), Quaternion.Euler(90, 0, 0));
            minimapCamera.nearClipPlane = 1;
            minimapCamera.farClipPlane = 1000;
            minimapCamera.targetTexture = minimapTexture;
            bool shown = ring.enabled;
            ring.enabled = false;
            minimapCamera.Render();
            ring.enabled = shown;
            root.Q<MinimapView>()?.Tick();
        }

        void ReleaseMinimap() {
            if (minimapTexture) minimapTexture.Release();
            foreach (var t in thumbnails.Values)
                if (t) Destroy(t);
            thumbnails.Clear();
            if (thumbnailCamera) Destroy(thumbnailCamera.gameObject);
        }

        // ---------- thumbnails ----------
        // Each palette object rendered once in-game into a small transparent texture: no baked art to keep in sync.

        static readonly Dictionary<string, RenderTexture> thumbnails = new Dictionary<string, RenderTexture>();
        readonly Queue<RuntimeMapCatalog.Item> thumbnailQueue = new Queue<RuntimeMapCatalog.Item>();
        Camera thumbnailCamera;

        Texture Thumbnail(RuntimeMapCatalog.Item item) {
            if (item.thumbnail) return item.thumbnail;
            if (thumbnails.TryGetValue(item.id, out var t) && t) return t;
            t = new RenderTexture(160, 160, 24, RenderTextureFormat.ARGB32) { name = "Thumbnail " + item.title };
            thumbnails[item.id] = t;
            thumbnailQueue.Enqueue(item);
            return t;
        }

        void TickThumbnails() {
            for (int n = 0; n < 3 && thumbnailQueue.Count > 0; n++) {
                var item = thumbnailQueue.Dequeue();
                if (!thumbnails.TryGetValue(item.id, out var target) || !target) continue;
                if (!thumbnailCamera) {
                    thumbnailCamera = new GameObject("Thumbnail camera").AddComponent<Camera>();
                    thumbnailCamera.transform.SetParent(transform);
                    thumbnailCamera.enabled = false;
                    thumbnailCamera.clearFlags = CameraClearFlags.SolidColor;
                    thumbnailCamera.backgroundColor = new Color(0, 0, 0, 0);
                    thumbnailCamera.fieldOfView = 28;
                    thumbnailCamera.cullingMask = 1 << HelperLayer;
                }
                var stage = new Vector3(0, -4000, 0);
                var go = Instantiate(item.prefab, stage, Quaternion.Euler(0, 150, 0));
                SetLayer(go, HelperLayer);
                var renderers = go.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) {
                    Destroy(go);
                    continue;
                }
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) {
                    bounds.Encapsulate(r.bounds);
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                // fit the larger of height and width, not the bounding sphere, so small props fill the tile too
                float radius = Mathf.Max(bounds.extents.y, Mathf.Max(bounds.extents.x, bounds.extents.z) * .85f) * 1.15f;
                float d = radius / Mathf.Tan(thumbnailCamera.fieldOfView * .5f * Mathf.Deg2Rad);
                var dir = new Vector3(-.55f, .55f, -1).normalized;
                thumbnailCamera.transform.position = bounds.center + dir * d;
                thumbnailCamera.transform.LookAt(bounds.center);
                float depth = bounds.extents.magnitude * 1.5f;
                thumbnailCamera.nearClipPlane = Mathf.Max(.01f, d - depth);
                thumbnailCamera.farClipPlane = d + depth;
                thumbnailCamera.targetTexture = target;
                thumbnailCamera.Render();
                thumbnailCamera.targetTexture = null;
                go.SetActive(false);
                Destroy(go);
            }
        }
    }
}
