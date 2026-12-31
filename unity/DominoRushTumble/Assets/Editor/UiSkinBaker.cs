using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DominoRush.Core.UI;
using UnityEditor;
using UnityEngine;

namespace DominoRush.Editor
{
    // Deterministic first-party skin baker for the "Royal Storybook" UI.
    // Writes PNG atlases + ui-skin.json under Assets/Resources/UiSkin. No external art, no importer settings.
    public static class UiSkinBaker
    {
        private const string OutDir = "Assets/Resources/UiSkin";
        private const int Pad = 8;

        private sealed class SpriteArt
        {
            public string name;
            public int w;
            public int h;
            public float ppu;
            public float l, b, r, t;
            public Color[] px;
            public string sheet;
            public int ax, ay;
        }

        [MenuItem("Domino Rush/UI/Bake Skin")]
        public static void Bake()
        {
            Directory.CreateDirectory(OutDir);
            var components = new List<SpriteArt>();
            var icons = new List<SpriteArt>();

            BuildComponentSprites(components);
            BuildIconSprites(icons);
            BuildBrandSprites(icons);

            var manifest = new StringBuilder();
            manifest.Append("{\n  \"version\": \"royal-storybook-1\",\n  \"sheets\": [\n");
            var sheets = new List<string>();
            var sheetMeta = new List<string>();
            PackSheet("components", components, 2048, 2048, sheetMeta);
            PackSheet("icons", icons, 2048, 2048, sheetMeta);
            manifest.Append(string.Join(",\n", sheetMeta.ToArray()));
            manifest.Append("\n  ],\n  \"sprites\": [\n");
            var entries = new List<string>();
            foreach (var art in components) entries.Add(EntryJson(art));
            foreach (var art in icons) entries.Add(EntryJson(art));
            manifest.Append(string.Join(",\n", entries.ToArray()));
            manifest.Append("\n  ]\n}\n");

            File.WriteAllText(Path.Combine(OutDir, "ui-skin.json"), manifest.ToString(), new UTF8Encoding(false));
            AssetDatabase.Refresh();
            BuildBrandAssets();
            Debug.Log("UiSkinBaker: baked " + (components.Count + icons.Count) + " sprites into " + OutDir);
        }

        private static void BuildBrandAssets()
        {
            const int size = 512;
            var px = new Color[size * size];
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, c, c, 236f, 236f, 112f);
                    var ny = (fy - c) / 236f;
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var rim = Cov(d + 12f);
                    if (rim > 0f)
                    {
                        Color rimC = ny > 0.1f ? Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, Mathf.Clamp01((ny - 0.1f) / 0.9f)) : Color.Lerp(UiTheme.GoldLoV3, UiTheme.GoldV3, Mathf.Clamp01((ny + 1f) / 1.1f));
                        rimC = Color.Lerp(rimC, Color.white, Mathf.Exp(-Mathf.Pow((ny - 0.7f) / 0.08f, 2f)) * 0.5f);
                        col = Over(col, rimC, rim);
                    }

                    var inner = Cov(d + 42f);
                    if (inner > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(UiTheme.VelvetV3, UiTheme.VelvetHi, ny) : Color.Lerp(UiTheme.VelvetLo, UiTheme.VelvetV3, -ny);
                        col = Over(col, fill, inner);
                        col = Over(col, Color.white, inner * Mathf.Clamp01((ny - 0.05f) / 0.9f) * 0.16f);
                    }

                    px[y * size + x] = col;
                }
            }

            // Rocco emblem in gold.
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x + 0.5f - c) / (c - 120f);
                    var ny2 = (y + 0.5f - c + 6f) / (c - 120f);
                    var d = ProceduralTextures.IconShapeSdf("rocco", nx * 0.9f, ny2 * 0.9f) * (c - 120f) * 0.9f;
                    var outline = Cov(d - 14f);
                    if (outline <= 0f) continue;
                    var col = Over(px[y * size + x], UiTheme.InkV3, outline * 0.9f);
                    var fill = Cov(d);
                    if (fill > 0f)
                    {
                        Color ring = ny2 >= 0f ? Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, ny2) : Color.Lerp(UiTheme.GoldLoV3, UiTheme.GoldV3, -ny2);
                        col = Over(col, ring, fill);
                        var gloss = Mathf.Clamp01((ny2 - 0.1f) / 0.8f) * 0.45f;
                        col = Over(col, Color.white, fill * gloss);
                    }

                    px[y * size + x] = col;
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(px);
            texture.Apply();
            var png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);
            var brandDir = "Assets/Brand";
            Directory.CreateDirectory(brandDir);
            File.WriteAllBytes(Path.Combine(brandDir, "app_icon.png"), png);
            AssetDatabase.Refresh();
            try
            {
                PlayerSettings.productName = "Domino Rush: Tumble Kingdoms";
                PlayerSettings.companyName = "DominoRush";
                var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Brand/app_icon.png");
                if (icon != null)
                {
                    PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Standalone, new[] { icon }, IconKind.Any);
                    AssetDatabase.SaveAssets();
                }
            }
            catch (Exception error)
            {
                Debug.Log("UiSkinBaker: brand settings skipped (" + error.Message + ")");
            }
        }

        private static string EntryJson(SpriteArt art)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return string.Format(inv,
                "    {{\"name\":\"{0}\",\"sheet\":\"{1}\",\"x\":{2},\"y\":{3},\"w\":{4},\"h\":{5},\"l\":{6:0.###},\"b\":{7:0.###},\"r\":{8:0.###},\"t\":{9:0.###},\"ppu\":{10:0.###},\"pivotX\":0.5,\"pivotY\":0.5}}",
                art.name, art.sheet, art.ax, art.ay, art.w, art.h, art.l, art.b, art.r, art.t, art.ppu);
        }

        private static void PackSheet(string id, List<SpriteArt> sprites, int sheetW, int sheetH, List<string> meta)
        {
            var index = 0;
            var sheetNumber = 0;
            while (index < sprites.Count)
            {
                var sheetId = sheetNumber == 0 ? id : id + (sheetNumber + 1);
                var buffer = new Color[sheetW * sheetH];
                var x = Pad;
                var y = Pad;
                var shelf = 0;
                var packed = 0;
                while (index < sprites.Count)
                {
                    var art = sprites[index];
                    if (x + art.w + Pad > sheetW)
                    {
                        x = Pad;
                        y += shelf + Pad;
                        shelf = 0;
                    }

                    if (y + art.h + Pad > sheetH) break;
                    art.sheet = sheetId;
                    art.ax = x;
                    art.ay = y;
                    for (var py = 0; py < art.h; py++)
                    {
                        var src = py * art.w;
                        var dst = (y + py) * sheetW + x;
                        for (var pxi = 0; pxi < art.w; pxi++) buffer[dst + pxi] = art.px[src + pxi];
                    }

                    x += art.w + Pad;
                    if (art.h > shelf) shelf = art.h;
                    index++;
                    packed++;
                }

                if (packed == 0) throw new InvalidOperationException("UiSkinBaker: sprite " + sprites[index].name + " is larger than a sheet");
                var texture = new Texture2D(sheetW, sheetH, TextureFormat.RGBA32, false);
                texture.SetPixels(buffer);
                texture.Apply();
                var png = texture.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(texture);
                File.WriteAllBytes(Path.Combine(OutDir, sheetId + ".png"), png);
                meta.Add(string.Format("    {{\"id\":\"{0}\",\"file\":\"{0}\",\"width\":{1},\"height\":{2}}}", sheetId, sheetW, sheetH));
                sheetNumber++;
            }
        }

        // ====================== COMPONENTS ======================

        private static void BuildComponentSprites(List<SpriteArt> list)
        {
            // Panels (2x resolution, ppu 200 -> 1 px atlas == 0.5 reference px).
            list.Add(PanelArt("panel_parchment", 480, 200, Style.Parchment(UiTheme.GoldV3, UiTheme.GoldEdge, 0.5f, true)));
            list.Add(PanelArt("panel_velvet", 480, 200, Style.Velvet(UiTheme.GoldV3)));
            list.Add(PanelArt("panel_gold", 480, 200, Style.Gold(UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldLoV3, UiTheme.GoldEdge)));
            list.Add(PanelArt("sheet_frame", 640, 260, Style.Parchment(UiTheme.GoldV3, UiTheme.GoldEdge, 0f, true)));

            // Cards.
            list.Add(PanelArt("card", 256, 88, Style.Card(new Color(1f, 0.988f, 0.957f), UiTheme.PaperLine)));
            list.Add(PanelArt("card_highlight", 256, 88, Style.Card(new Color(1f, 0.965f, 0.86f), UiTheme.GoldV3)));
            list.Add(PanelArt("card_selected", 256, 96, Style.Card(new Color(1f, 0.976f, 0.90f), UiTheme.GoldV3)));
            list.Add(PanelArt("card_locked", 256, 88, Style.Card(new Color(0.86f, 0.82f, 0.88f), new Color(0.62f, 0.56f, 0.70f))));

            // Buttons.
            list.Add(ButtonArt("btn_primary", 640, 200, UiTheme.GreenHiV3, UiTheme.GreenV3, UiTheme.GreenLoV3, UiTheme.GreenEdge, true));
            list.Add(ButtonArt("btn_secondary", 640, 200, UiTheme.BlueHiV3, UiTheme.BlueV3, UiTheme.BlueLoV3, UiTheme.BlueEdge, true));
            list.Add(ButtonArt("btn_tertiary", 640, 200, UiTheme.CreamHi, UiTheme.CreamV3, UiTheme.CreamLo, UiTheme.PaperLine, false));
            list.Add(ButtonArt("btn_danger", 640, 200, UiTheme.RedHi, UiTheme.RedV3, UiTheme.RedLo, new Color32(0x62, 0x13, 0x1A, 0xFF), false));
            list.Add(ButtonArt("btn_generic", 640, 200, Color.white, new Color(0.86f, 0.86f, 0.86f), new Color(0.62f, 0.62f, 0.62f), new Color(0.28f, 0.28f, 0.28f), false));

            // Chips and pills.
            list.Add(ChipArt("chip_velvet", 240, 112, UiTheme.VelvetHi, UiTheme.VelvetV3, UiTheme.VelvetLo, UiTheme.GoldV3));
            list.Add(ChipArt("chip_ivory", 240, 112, UiTheme.CreamHi, UiTheme.CreamV3, UiTheme.CreamLo, UiTheme.PaperLine));
            list.Add(ChipArt("chip_gold", 240, 112, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldLoV3, UiTheme.GoldEdge));

            // Ribbons.
            list.Add(RibbonArt("ribbon_rose", 384, 128, UiTheme.RoseHi, UiTheme.RoseV3, UiTheme.RoseLo));
            list.Add(RibbonArt("ribbon_gold", 384, 128, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldLoV3));
            list.Add(RibbonArt("ribbon_velvet", 384, 128, UiTheme.VelvetHi, UiTheme.VelvetV3, UiTheme.VelvetLo));
            list.Add(RibbonArt("ribbon_jade", 384, 128, UiTheme.JadeHi, UiTheme.Jade, UiTheme.JadeLo));

            // Medallions / badges.
            list.Add(MedallionArt("medallion_ring", 256, false));
            list.Add(MedallionArt("medallion_gold", 256, true));
            list.Add(BadgeArt("badge_count", 112));
            list.Add(BadgeArt("badge_gold", 112));

            // Controls.
            list.Add(SwitchArt("switch_on", 200, 112, true));
            list.Add(SwitchArt("switch_off", 200, 112, false));
            list.Add(StepperArt("stepper", 112));

            // Surfaces & FX.
            list.Add(ToastArt("toast", 512, 144));
            list.Add(SpeechArt("speech", 384, 168));
            list.Add(GlowArt("spotlight", 512, 0.74f, 0.9f));
            list.Add(GlowArt("glow_soft", 256, 0f, 1f));
            list.Add(ShadowBlobArt("shadow_blob", 128, 64));
            list.Add(VignetteArt("vignette_scrim", 256));
            list.Add(ScrollFadeArt("scroll_fade", 64, 256));
            list.Add(SparkleArt("sparkle", 96));
        }

        private sealed class Style
        {
            public Color hi, baseC, lo, edge;
            public Color rimHi, rimBase, rimLo;
            public float outline, rim, radius, gloss, grain, innerTop;
            public bool studs;
            public bool scallop;

            public static Style Parchment(Color rim, Color rimEdge, float grain, bool studs)
            {
                return new Style
                {
                    hi = UiTheme.CreamHi, baseC = UiTheme.CreamV3, lo = UiTheme.CreamLo, edge = UiTheme.PaperLine,
                    rimHi = new Color(1f, 0.97f, 0.88f), rimBase = rim, rimLo = rimEdge,
                    outline = 10f, rim = 10f, radius = 72f, gloss = 0.16f, grain = grain > 0 ? 0.035f : 0f, innerTop = 0.20f, studs = studs,
                };
            }

            public static Style Velvet(Color rim)
            {
                return new Style
                {
                    hi = UiTheme.VelvetHi, baseC = UiTheme.VelvetV3, lo = UiTheme.VelvetLo, edge = new Color32(0x0D, 0x05, 0x20, 0xFF),
                    rimHi = UiTheme.GoldHiV3, rimBase = rim, rimLo = UiTheme.GoldEdge,
                    outline = 10f, rim = 6f, radius = 72f, gloss = 0.14f, grain = 0f, innerTop = 0.28f, studs = true,
                };
            }

            public static Style Gold(Color hi, Color baseC, Color lo, Color edge)
            {
                return new Style
                {
                    hi = hi, baseC = baseC, lo = lo, edge = edge,
                    rimHi = UiTheme.GoldHiV3, rimBase = UiTheme.GoldV3, rimLo = UiTheme.GoldEdge,
                    outline = 10f, rim = 12f, radius = 64f, gloss = 0.45f, grain = 0f, innerTop = 0.2f, studs = false, scallop = true,
                };
            }

            public static Style Card(Color fill, Color border)
            {
                return new Style
                {
                    hi = Color.Lerp(fill, Color.white, 0.35f), baseC = fill, lo = Color.Lerp(fill, UiTheme.CreamLo, 0.55f), edge = border,
                    rimHi = Color.Lerp(border, Color.white, 0.4f), rimBase = border, rimLo = Color.Lerp(border, UiTheme.InkV3, 0.35f),
                    outline = 4f, rim = 5f, radius = 48f, gloss = 0.28f, grain = 0f, innerTop = 0.12f, studs = false,
                };
            }
        }

        private static SpriteArt PanelArt(string name, int size, float border, Style style)
        {
            var art = NewArt(name, size, size, 200f);
            art.l = art.r = art.b = art.t = border;
            var px = art.px;
            var half = size * 0.5f;
            var margin = 6f;
            var hx = half - margin;
            var hy = half - margin;
            var radius = Mathf.Min(style.radius, Mathf.Min(hx, hy) * 0.8f);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, half, half, hx, hy, radius);
                    var ny = (fy - half) / hy;
                    var col = PaintStyled(fx, fy, d, ny, style, x, y, half);
                    if (col.a > 0f) px[y * size + x] = col;
                }
            }

            if (style.studs)
            {
                var inset = margin + style.outline + style.rim + 30f;
                var r = 9f;
                DrawDisc(px, size, size, inset, inset, r, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldEdge, 4f);
                DrawDisc(px, size, size, size - inset, inset, r, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldEdge, 4f);
                DrawDisc(px, size, size, inset, size - inset, r, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldEdge, 4f);
                DrawDisc(px, size, size, size - inset, size - inset, r, UiTheme.GoldHiV3, UiTheme.GoldV3, UiTheme.GoldEdge, 4f);
            }

            return art;
        }

        private static Color PaintStyled(float fx, float fy, float d, float ny, Style s, int ix, int iy, float half)
        {
            var outlineCov = Cov(d);
            if (outlineCov <= 0f) return new Color(0f, 0f, 0f, 0f);
            var inset = d + s.outline;
            var rimCov = Cov(inset);
            var fillD = inset + s.rim;
            var fillCov = Cov(fillD);

            var col = new Color(0f, 0f, 0f, 0f);
            // Ink outline.
            col = Over(col, UiTheme.InkV3, outlineCov);
            if (rimCov > 0f)
            {
                var t = Mathf.InverseLerp(-1f, 1f, ny);
                Color rim = t > 0.55f ? Color.Lerp(s.rimBase, s.rimHi, (t - 0.55f) / 0.45f) : Color.Lerp(s.rimLo, s.rimBase, t / 0.55f);
                var spec = Mathf.Exp(-Mathf.Pow((t - 0.78f) / 0.07f, 2f)) * 0.55f;
                rim = Color.Lerp(rim, Color.white, spec);
                col = Over(col, rim, rimCov);
            }

            if (fillCov > 0f)
            {
                Color fill;
                if (ny >= 0f) fill = Color.Lerp(s.baseC, s.hi, Mathf.Pow(ny, 1.2f));
                else fill = Color.Lerp(s.baseC, s.lo, Mathf.Pow(-ny, 1.1f));
                if (s.grain > 0f)
                {
                    var n = Hash(ix, iy) - 0.5f;
                    fill = new Color(Mathf.Clamp01(fill.r + n * s.grain), Mathf.Clamp01(fill.g + n * s.grain), Mathf.Clamp01(fill.b + n * s.grain * 1.15f), fill.a);
                }

                col = Over(col, fill, fillCov);
                // Top gloss band.
                var glossBand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.9f, ny)) * s.gloss;
                if (glossBand > 0.001f) col = Over(col, Color.white, fillCov * glossBand);
                // Inner top shadow.
                if (s.innerTop > 0f)
                {
                    var band = Mathf.Clamp01(1f + fillD / 26f);
                    var shadow = band * band * s.innerTop * Mathf.Clamp01(ny + 0.25f);
                    if (shadow > 0.001f) col = Over(col, new Color(0.16f, 0.08f, 0.20f, 1f), fillCov * shadow);
                }
            }

            return col;
        }

        private static SpriteArt ButtonArt(string name, int w, int h, Color hi, Color baseC, Color lo, Color edge, bool goldRim)
        {
            var art = NewArt(name, w, h, 200f);
            art.l = art.r = 150f;
            art.b = art.t = 90f;
            var px = art.px;
            var margin = 10f;
            var hx = w * 0.5f - margin;
            var hy = h * 0.5f - margin;
            var radius = hy * 0.95f;
            var outline = goldRim ? 10f : 8f;
            var rim = goldRim ? 14f : 0f;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f, hx, hy, radius);
                    var ny = (fy - h * 0.5f) / hy;
                    var outlineCov = Cov(d);
                    if (outlineCov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, outlineCov);
                    var inset = d + outline;
                    if (goldRim)
                    {
                        var rimCov = Cov(inset);
                        if (rimCov > 0f)
                        {
                            var t = Mathf.InverseLerp(-1f, 1f, ny);
                            Color rimC = t > 0.5f ? Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, (t - 0.5f) * 2f) : Color.Lerp(UiTheme.GoldEdge, UiTheme.GoldV3, t * 2f);
                            rimC = Color.Lerp(rimC, Color.white, Mathf.Exp(-Mathf.Pow((t - 0.76f) / 0.06f, 2f)) * 0.6f);
                            col = Over(col, rimC, rimCov);
                        }

                        inset += rim;
                    }

                    var fillCov = Cov(inset);
                    if (fillCov > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(baseC, hi, Mathf.Pow(ny, 1.35f)) : Color.Lerp(baseC, lo, Mathf.Pow(-ny, 1.1f));
                        col = Over(col, fill, fillCov);
                        // Bottom lip shade + top gloss.
                        var lip = Mathf.Clamp01(-ny - 0.35f) * 0.5f;
                        if (lip > 0.001f) col = Over(col, edge, fillCov * lip);
                        var gloss = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.85f, ny)) * 0.42f;
                        if (gloss > 0.001f) col = Over(col, Color.white, fillCov * gloss);
                        var innerEdge = Mathf.Clamp01(1f + inset / 10f) * 0.35f;
                        col = Over(col, edge, fillCov * innerEdge);
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt ChipArt(string name, int w, int h, Color hi, Color baseC, Color lo, Color rim)
        {
            var art = NewArt(name, w, h, 200f);
            art.l = art.r = 56f;
            art.b = art.t = 56f;
            var px = art.px;
            var margin = 8f;
            var hx = w * 0.5f - margin;
            var hy = h * 0.5f - margin;
            var radius = hy;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f, hx, hy, radius);
                    var ny = (fy - h * 0.5f) / hy;
                    var outlineCov = Cov(d);
                    if (outlineCov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, outlineCov);
                    var inset = d + 7f;
                    var rimCov = Cov(inset);
                    if (rimCov > 0f) col = Over(col, Color.Lerp(rim, Color.white, Mathf.Clamp01(ny) * 0.35f), rimCov);
                    inset += 5f;
                    var fillCov = Cov(inset);
                    if (fillCov > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(baseC, hi, Mathf.Pow(ny, 1.2f)) : Color.Lerp(baseC, lo, -ny);
                        col = Over(col, fill, fillCov);
                        var gloss = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.1f, 0.9f, ny)) * 0.32f;
                        if (gloss > 0.001f) col = Over(col, Color.white, fillCov * gloss);
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt RibbonArt(string name, int w, int h, Color hi, Color baseC, Color lo)
        {
            var art = NewArt(name, w, h, 200f);
            art.l = art.r = 100f;
            art.b = art.t = 44f;
            var px = art.px;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var nx = (fx - w * 0.5f) / (w * 0.5f);
                    // Swallowtail cut on the left/right edges in the middle band.
                    var tail = Mathf.Abs(nx) > 0.62f ? Mathf.Abs(fy - h * 0.5f) - Mathf.Lerp(0f, h * 0.42f, (Mathf.Abs(nx) - 0.62f) / 0.38f) : -9999f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f, w * 0.5f - 8f, h * 0.5f - 26f, 26f);
                    d = Mathf.Max(d, tail);
                    var ny = (fy - h * 0.5f) / (h * 0.5f);
                    var outer = Cov(d);
                    if (outer <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, outer);
                    var inner = Cov(d + 6f);
                    if (inner > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(baseC, hi, ny) : Color.Lerp(baseC, lo, -ny);
                        col = Over(col, fill, inner);
                        var gloss = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.05f, 0.85f, ny)) * 0.3f;
                        if (gloss > 0.001f) col = Over(col, Color.white, inner * gloss);
                        var fold = Mathf.Clamp01((Mathf.Abs(nx) - 0.58f) / 0.12f) * 0.28f;
                        if (fold > 0.001f) col = Over(col, UiTheme.InkV3, inner * fold);
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt MedallionArt(string name, int size, bool filled)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = x + 0.5f - c;
                    var fy = y + 0.5f - c;
                    var r = Mathf.Sqrt(fx * fx + fy * fy);
                    var ny = fy / c;
                    var outer = r - (c - 6f);
                    var ringIn = r - (c - 24f);
                    var cov = Cov(outer);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var ringCov = Cov(ringIn);
                    if (ringCov > 0f)
                    {
                        Color ring = ny > 0.1f ? Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, (ny - 0.1f) / 0.9f) : Color.Lerp(UiTheme.GoldLoV3, UiTheme.GoldV3, (ny + 1f) / 1.1f);
                        ring = Color.Lerp(ring, Color.white, Mathf.Exp(-Mathf.Pow((ny - 0.72f) / 0.1f, 2f)) * 0.55f);
                        col = Over(col, ring, ringCov);
                    }

                    var innerCov = Cov(ringIn + 20f);
                    if (filled && innerCov > 0f)
                    {
                        Color inner = ny >= 0f ? Color.Lerp(UiTheme.VelvetHi, UiTheme.VelvetV3, ny) : Color.Lerp(UiTheme.VelvetLo, UiTheme.VelvetV3, -ny);
                        col = Over(col, inner, innerCov);
                        var gloss = Mathf.Clamp01((ny - 0.15f) / 0.7f) * 0.18f;
                        if (gloss > 0f) col = Over(col, Color.white, innerCov * gloss);
                    }

                    px[y * size + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt BadgeArt(string name, int size)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var c = size * 0.5f;
            var gold = name == "badge_gold";
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = x + 0.5f - c;
                    var fy = y + 0.5f - c;
                    var r = Mathf.Sqrt(fx * fx + fy * fy);
                    var ny = fy / c;
                    var d = r - (c - 6f);
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var ringCov = Cov(r - (c - 15f));
                    if (ringCov > 0f) col = Over(col, Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, Mathf.Clamp01(ny * 0.5f + 0.5f)), ringCov);
                    var innerCov = Cov(r - (c - 24f));
                    if (innerCov > 0f)
                    {
                        Color inner = gold
                            ? Color.Lerp(UiTheme.GoldHiV3, UiTheme.GoldV3, Mathf.Clamp01(0.5f - ny * 0.5f))
                            : Color.Lerp(UiTheme.RedV3, UiTheme.RedLo, Mathf.Clamp01(0.4f - ny * 0.6f));
                        col = Over(col, inner, innerCov);
                        var gloss = Mathf.Clamp01((ny - 0.1f) / 0.7f) * 0.35f;
                        if (gloss > 0f) col = Over(col, Color.white, innerCov * gloss);
                    }

                    px[y * size + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt SwitchArt(string name, int w, int h, bool on)
        {
            var art = NewArt(name, w, h, 200f);
            var px = art.px;
            var margin = 8f;
            var hx = w * 0.5f - margin;
            var hy = h * 0.5f - margin;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f, hx, hy, hy);
                    var ny = (fy - h * 0.5f) / hy;
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var inner = Cov(d + 7f);
                    if (inner > 0f)
                    {
                        Color track = on ? Color.Lerp(UiTheme.GreenLoV3, UiTheme.GreenHiV3, Mathf.Clamp01(ny * 0.5f + 0.5f)) : new Color(0.42f, 0.36f, 0.50f, 1f);
                        col = Over(col, track, inner);
                        col = Over(col, new Color(0.1f, 0.05f, 0.14f, 1f), inner * Mathf.Clamp01(1f + (d + 7f) / 14f) * 0.4f);
                    }

                    var kx = on ? w * 0.5f + hy - 6f : w * 0.5f - hy + 6f;
                    var kd = Mathf.Sqrt((fx - kx) * (fx - kx) + (fy - h * 0.5f) * (fy - h * 0.5f)) - (hy - 12f);
                    var kcov = Cov(kd);
                    if (kcov > 0f)
                    {
                        col = Over(col, UiTheme.InkV3, kcov);
                        var kfill = Cov(kd + 5f);
                        if (kfill > 0f)
                        {
                            Color knob = ny >= 0f ? Color.Lerp(UiTheme.CreamLo, UiTheme.CreamHi, ny) : Color.Lerp(UiTheme.PaperLine, UiTheme.CreamLo, -ny);
                            col = Over(col, knob, kfill);
                            var gloss = Mathf.Clamp01((ny - 0.1f) / 0.8f) * 0.4f;
                            if (gloss > 0f) col = Over(col, Color.white, kfill * gloss);
                        }
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt StepperArt(string name, int size)
        {
            var art = NewArt(name, size, size, 200f);
            var px = art.px;
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = x + 0.5f - c;
                    var fy = y + 0.5f - c;
                    var r = Mathf.Sqrt(fx * fx + fy * fy);
                    var ny = fy / c;
                    var d = r - (c - 6f);
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var ringCov = Cov(r - (c - 16f));
                    if (ringCov > 0f) col = Over(col, Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, Mathf.Clamp01(ny * 0.5f + 0.5f)), ringCov);
                    var innerCov = Cov(r - (c - 26f));
                    if (innerCov > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(UiTheme.CreamV3, UiTheme.CreamHi, ny) : Color.Lerp(UiTheme.CreamLo, UiTheme.CreamV3, -ny);
                        col = Over(col, fill, innerCov);
                        var gloss = Mathf.Clamp01((ny - 0.1f) / 0.8f) * 0.3f;
                        if (gloss > 0f) col = Over(col, Color.white, innerCov * gloss);
                    }

                    px[y * size + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt ToastArt(string name, int w, int h)
        {
            var art = NewArt(name, w, h, 200f);
            art.l = art.r = 120f;
            art.b = art.t = 64f;
            var px = art.px;
            var margin = 8f;
            var hx = w * 0.5f - margin;
            var hy = h * 0.5f - margin;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f, hx, hy, 44f);
                    var ny = (fy - h * 0.5f) / hy;
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var rimCov = Cov(d + 6f);
                    if (rimCov > 0f) col = Over(col, Color.Lerp(UiTheme.GoldV3, UiTheme.GoldHiV3, Mathf.Clamp01(ny * 0.5f + 0.5f)), rimCov);
                    var inner = Cov(d + 11f);
                    if (inner > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(UiTheme.VelvetHi, UiTheme.VelvetV3, ny) : Color.Lerp(UiTheme.VelvetLo, UiTheme.VelvetV3, -ny);
                        col = Over(col, fill, inner);
                        var gloss = Mathf.Clamp01((ny - 0.1f) / 0.8f) * 0.2f;
                        if (gloss > 0f) col = Over(col, Color.white, inner * gloss);
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt SpeechArt(string name, int w, int h)
        {
            var art = NewArt(name, w, h, 200f);
            art.l = art.r = 96f;
            art.b = art.t = 64f;
            var px = art.px;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = RoundBox(fx, fy, w * 0.5f, h * 0.5f + 10f, w * 0.5f - 10f, h * 0.5f - 40f, 46f);
                    // Tail.
                    var tailX = fx - w * 0.16f;
                    var tailY = fy - 26f;
                    var tail = Mathf.Max(Mathf.Abs(tailX) * 1.25f + tailY * 0.9f - 30f, -tailY - 4f);
                    if (tailX < 0f) tail = Mathf.Max(tail, tailY - 0.5f);
                    d = Mathf.Min(d, tail);
                    var ny = (fy - h * 0.5f) / (h * 0.5f);
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, cov);
                    var inner = Cov(d + 7f);
                    if (inner > 0f)
                    {
                        Color fill = ny >= 0f ? Color.Lerp(UiTheme.CreamV3, UiTheme.CreamHi, ny) : Color.Lerp(UiTheme.CreamLo, UiTheme.CreamV3, -ny);
                        col = Over(col, fill, inner);
                        var gloss = Mathf.Clamp01((ny - 0.1f) / 0.8f) * 0.22f;
                        if (gloss > 0f) col = Over(col, Color.white, inner * gloss);
                    }

                    px[y * w + x] = col;
                }
            }

            return art;
        }

        private static SpriteArt GlowArt(string name, int size, float ringCenter, float falloff)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = (x + 0.5f - c) / c;
                    var fy = (y + 0.5f - c) / c;
                    var r = Mathf.Sqrt(fx * fx + fy * fy);
                    float a;
                    if (ringCenter > 0f)
                    {
                        a = Mathf.Clamp01(1f - Mathf.Abs(r - ringCenter) / falloff);
                        a = a * a * (3f - 2f * a);
                        a += Mathf.Clamp01((1f - r) * 0.25f) * 0.2f;
                    }
                    else
                    {
                        a = Mathf.Clamp01(1f - r);
                        a = a * a * a;
                    }

                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                }
            }

            return art;
        }

        private static SpriteArt ShadowBlobArt(string name, int w, int h)
        {
            var art = NewArt(name, w, h, 100f);
            var px = art.px;
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var nx = (x + 0.5f - w * 0.5f) / (w * 0.5f);
                    var ny = (y + 0.5f - h * 0.5f) / (h * 0.5f);
                    var r = Mathf.Sqrt(nx * nx + ny * ny);
                    var a = Mathf.Clamp01(1f - r);
                    px[y * w + x] = new Color(1f, 1f, 1f, a * a * 0.85f);
                }
            }

            return art;
        }

        private static SpriteArt VignetteArt(string name, int size)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = (x + 0.5f - c) / c;
                    var fy = (y + 0.5f - c) / c;
                    var r = Mathf.Sqrt(fx * fx + fy * fy);
                    var a = Mathf.Clamp01((r - 0.45f) / 0.85f);
                    px[y * size + x] = new Color(1f, 1f, 1f, a * a);
                }
            }

            return art;
        }

        private static SpriteArt ScrollFadeArt(string name, int w, int h)
        {
            var art = NewArt(name, w, h, 100f);
            var px = art.px;
            for (var y = 0; y < h; y++)
            {
                var t = 1f - (y + 0.5f) / h;
                var a = Mathf.SmoothStep(0f, 1f, t);
                for (var x = 0; x < w; x++) px[y * w + x] = new Color(1f, 1f, 1f, a);
            }

            return art;
        }

        private static SpriteArt SparkleArt(string name, int size)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var c = size * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var fx = Mathf.Abs((x + 0.5f - c) / c);
                    var fy = Mathf.Abs((y + 0.5f - c) / c);
                    var a = Mathf.Clamp01(1f - (Mathf.Pow(fx, 0.55f) + Mathf.Pow(fy, 0.55f)));
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            return art;
        }

        // ====================== ICONS ======================

        private static readonly string[] SystemIcons = { "raid", "album", "quests", "events", "pass", "shop", "guild", "league", "awards", "world", "how", "settings", "close", "check", "lock", "clock", "sound", "info", "plus", "back", "star", "heart", "rocco", "trophy", "event", "card", "wreck", "dots", "more", "arrow", "compass", "chest", "calendar", "flame", "gift", "crown" };
        private static readonly string[] RichIcons = { "coin", "gem", "energy", "push", "shield", "card", "chest", "calendar", "flame", "gift", "crown", "star", "compass", "heart" };

        private static void BuildIconSprites(List<SpriteArt> list)
        {
            var seen = new HashSet<string>();
            foreach (var kind in SystemIcons)
            {
                if (!seen.Add(kind)) continue;
                list.Add(IconArt("icon_" + kind, kind, 128, false));
            }

            foreach (var kind in RichIcons)
            {
                if (!seen.Add("rich_" + kind)) continue;
                list.Add(IconArt("rich_" + kind, kind, 128, true));
            }
        }

        private static UiRamp RampFor(string kind)
        {
            switch (kind)
            {
                case "coin": case "crown": case "chest": case "star": case "trophy": case "awards": case "calendar": return UiTheme.GoldRamp;
                case "gem": case "gift": return UiTheme.GemRamp;
                case "energy": case "push": return UiTheme.OrangeRamp;
                case "shield": case "sound": case "how": case "info": return UiTheme.AzureRamp;
                case "card": case "album": case "events": case "event": return UiTheme.AmethystRamp;
                case "flame": case "close": case "raid": case "heart": case "wreck": return UiTheme.RedRamp;
                case "pass": case "clock": return UiTheme.RoyalRamp;
                case "shop": case "plus": case "world": return UiTheme.JadeRamp;
                case "guild": case "league": case "compass": return UiTheme.AmberRamp;
                case "quests": case "check": return UiTheme.JadeRamp;
                case "rocco": return UiTheme.AmberRamp;
                default: return UiTheme.SlateRamp;
            }
        }

        private static SpriteArt IconArt(string name, string kind, int size, bool rich)
        {
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var ramp = RampFor(kind);
            var half = size * 0.5f;
            var scale = size / 128f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x + 0.5f - half) / half;
                    var ny = (y + 0.5f - half) / half;
                    var d = ProceduralTextures.IconShapeSdf(kind, nx * 0.86f, ny * 0.86f) * (half * 0.86f);
                    var inside = Cov(d);
                    var outline = Cov(d - 3.2f * scale);
                    if (outline <= 0f) continue;
                    // Drop shadow.
                    var sd = ProceduralTextures.IconShapeSdf(kind, (nx + 0.02f) * 0.86f, (ny + 0.05f) * 0.86f) * (half * 0.86f);
                    var shadow = Cov(sd - 3.2f * scale) * 0.30f;
                    var col = Over(new Color(0f, 0f, 0f, 0f), UiTheme.InkV3, shadow);
                    col = Over(col, UiTheme.InkV3, outline);
                    if (inside > 0f)
                    {
                        Color fill = ny >= 0f
                            ? Color.Lerp(ramp.Base, ramp.Hi, Mathf.Pow(ny, 1.2f))
                            : Color.Lerp(ramp.Base, ramp.Lo, Mathf.Pow(-ny, 1.1f));
                        col = Over(col, fill, inside);
                        // Top-left gloss.
                        var gx = (nx + 0.3f) / (0.42f * (rich ? 1.05f : 0.8f));
                        var gy = (ny - 0.42f) / (0.2f * (rich ? 1.05f : 0.8f));
                        var gloss = Mathf.Clamp01(1f - Mathf.Sqrt(gx * gx + gy * gy)) * (rich ? 0.62f : 0.48f);
                        if (gloss > 0f) col = Over(col, Color.white, inside * gloss);
                        // Bottom shade.
                        var shade = Mathf.Clamp01(-ny - 0.2f) * 0.28f;
                        if (shade > 0f) col = Over(col, ramp.Edge, inside * shade);
                    }

                    if (rich)
                    {
                        // 4-point sparkle in the top-right.
                        var sx = Mathf.Abs(nx - 0.5f);
                        var sy = Mathf.Abs(ny - 0.5f);
                        var sp = Mathf.Clamp01(1f - (Mathf.Pow(sx / 0.16f, 0.5f) + Mathf.Pow(sy / 0.16f, 0.5f)));
                        if (sp > 0f) col = Over(col, new Color(1f, 0.98f, 0.9f, 1f), sp);
                    }

                    px[y * size + x] = col;
                }
            }

            return art;
        }

        // ====================== BRAND / HERO ART ======================

        private static void BuildBrandSprites(List<SpriteArt> list)
        {
            list.Add(HeroRocco());
            list.Add(HeroChest("hero_chest", false));
            list.Add(HeroChest("hero_royal_chest", true));
        }

        private static SpriteArt HeroRocco()
        {
            const int size = 320;
            var art = NewArt("hero_rocco", size, size, 100f);
            var px = art.px;
            var ink = 6f;
            Shape(px, size, size, (x, y) =>
            {
                // Tail behind body.
                var tx = x - 62f;
                var ty = y - 74f;
                var t1 = Mathf.Sqrt(tx * tx + ty * ty) - 46f;
                return t1;
            }, FurHi(), FurLo(), ink, 0.25f);
            // Body / vest.
            Shape(px, size, size, (x, y) => RoundBox(x, y, 160f, 270f, 92f, 66f, 40f), new Color32(0x6E, 0x45, 0xD8, 0xFF), new Color32(0x3A, 0x22, 0x8C, 0xFF), ink, 0.3f);
            // Waving paw.
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 268f) * (x - 268f) + (y - 166f) * (y - 166f)) - 38f, FurHi(), FurLo(), ink, 0.25f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 286f) * (x - 286f) + (y - 132f) * (y - 132f)) - 15f, FurHi(), FurLo(), ink, 0.2f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 296f) * (x - 296f) + (y - 162f) * (y - 162f)) - 15f, FurHi(), FurLo(), ink, 0.2f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 286f) * (x - 286f) + (y - 194f) * (y - 194f)) - 14f, FurHi(), FurLo(), ink, 0.2f);
            // Ears.
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 100f) * (x - 100f) + (y - 96f) * (y - 96f)) - 40f, FurHi(), FurLo(), ink, 0.2f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 220f) * (x - 220f) + (y - 96f) * (y - 96f)) - 40f, FurHi(), FurLo(), ink, 0.2f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 100f) * (x - 100f) + (y - 96f) * (y - 96f)) - 21f, new Color32(0xFF, 0xC4, 0xDE, 0xFF), new Color32(0xE8, 0x8C, 0xB8, 0xFF), 0f, 0.1f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 220f) * (x - 220f) + (y - 96f) * (y - 96f)) - 21f, new Color32(0xFF, 0xC4, 0xDE, 0xFF), new Color32(0xE8, 0x8C, 0xB8, 0xFF), 0f, 0.1f);
            // Head.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 140f, 92f, 84f), FurHi(), FurLo(), ink, 0.3f);
            // Mask patches.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 122f, 150f, 38f, 28f), new Color32(0x5B, 0x46, 0x80, 0xFF), new Color32(0x2A, 0x1F, 0x4A, 0xFF), 0f, 0.12f);
            Shape(px, size, size, (x, y) => Ellipse(x, y, 198f, 150f, 38f, 28f), new Color32(0x5B, 0x46, 0x80, 0xFF), new Color32(0x2A, 0x1F, 0x4A, 0xFF), 0f, 0.12f);
            // Eyes.
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 122f) * (x - 122f) + (y - 152f) * (y - 152f)) - 15f, Color.white, new Color(0.92f, 0.94f, 1f), 3f, 0.1f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 198f) * (x - 198f) + (y - 152f) * (y - 152f)) - 15f, Color.white, new Color(0.92f, 0.94f, 1f), 3f, 0.1f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 126f) * (x - 126f) + (y - 150f) * (y - 150f)) - 8f, UiTheme.InkV3, UiTheme.InkV3, 0f, 0f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 202f) * (x - 202f) + (y - 150f) * (y - 150f)) - 8f, UiTheme.InkV3, UiTheme.InkV3, 0f, 0f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 129f) * (x - 129f) + (y - 155f) * (y - 155f)) - 3f, Color.white, Color.white, 0f, 0f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 205f) * (x - 205f) + (y - 155f) * (y - 155f)) - 3f, Color.white, Color.white, 0f, 0f);
            // Muzzle.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 190f, 46f, 32f), UiTheme.CreamHi, UiTheme.CreamLo, 3f, 0.15f);
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 172f, 15f, 11f), new Color32(0x3A, 0x22, 0x40, 0xFF), UiTheme.InkV3, 0f, 0.5f);
            // Smile.
            Shape(px, size, size, (x, y) =>
            {
                if (y > 186f) return 999f;
                var rr = Mathf.Sqrt((x - 160f) * (x - 160f) + (y - 186f) * (y - 186f));
                return Mathf.Abs(rr - 20f) - 3f;
            }, UiTheme.InkV3, UiTheme.InkV3, 0f, 0f);
            // Vest collar and buttons.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 220f, 44f, 18f), UiTheme.GoldHiV3, UiTheme.GoldV3, 4f, 0.3f);
            Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 160f) * (x - 160f) + (y - 262f) * (y - 262f)) - 8f, UiTheme.GoldHiV3, UiTheme.GoldV3, 3f, 0.3f);
            // Sparkle.
            Shape(px, size, size, (x, y) => Mathf.Abs(x - 262f) * 0.9f + Mathf.Abs(y - 62f) * 0.9f - 12f, Color.white, Color.white, 0f, 0f);
            return art;
        }

        private static SpriteArt HeroChest(string name, bool royal)
        {
            const int size = 320;
            var art = NewArt(name, size, size, 100f);
            var px = art.px;
            var ink = 6f;
            var bodyHi = royal ? new Color32(0xB8, 0x84, 0xFF, 0xFF) : new Color32(0xE0, 0x9A, 0x4C, 0xFF);
            var bodyLo = royal ? new Color32(0x5A, 0x34, 0xB8, 0xFF) : new Color32(0x8C, 0x50, 0x1E, 0xFF);
            var bandHi = UiTheme.GoldHiV3;
            var bandLo = UiTheme.GoldLoV3;
            // Body.
            Shape(px, size, size, (x, y) => RoundBox(x, y, 160f, 208f, 110f, 76f, 22f), bodyHi, bodyLo, ink, 0.35f);
            // Lid.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 140f, 112f, 76f), bodyHi, bodyLo, ink, 0.4f);
            Shape(px, size, size, (x, y) => Mathf.Max(RoundBox(x, y, 160f, 166f, 112f, 30f, 8f), -Ellipse(x, y, 160f, 166f, 112f, 30f)), bodyHi, bodyLo, 0f, 0.2f);
            // Gold bands.
            Shape(px, size, size, (x, y) => RoundBox(x, y, 160f, 208f, 20f, 78f, 6f), bandHi, bandLo, 4f, 0.4f);
            Shape(px, size, size, (x, y) => Mathf.Max(RoundBox(x, y, 160f, 204f, 114f, 18f, 6f), 0f), bandHi, bandLo, 4f, 0.35f);
            Shape(px, size, size, (x, y) => Mathf.Max(RoundBox(x, y, 160f, 268f, 114f, 16f, 6f), 0f), bandHi, bandLo, 4f, 0.35f);
            // Lock plate.
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 204f, 34f, 34f), bandHi, bandLo, 5f, 0.45f);
            Shape(px, size, size, (x, y) => Ellipse(x, y, 160f, 208f, 10f, 10f), UiTheme.InkV3, UiTheme.InkV3, 0f, 0f);
            Shape(px, size, size, (x, y) => Mathf.Max(RoundBox(x, y, 160f, 194f, 6f, 14f, 3f), 0f), UiTheme.InkV3, UiTheme.InkV3, 0f, 0f);
            if (royal)
            {
                // Crown.
                Shape(px, size, size, (x, y) => Mathf.Max(PolySdf(x, y, new[] { new Vector2(102f, 104f), new Vector2(88f, 40f), new Vector2(134f, 72f), new Vector2(160f, 26f), new Vector2(186f, 72f), new Vector2(232f, 40f), new Vector2(218f, 104f) }), 0f), UiTheme.GoldHiV3, UiTheme.GoldV3, ink, 0.45f);
                Shape(px, size, size, (x, y) => RoundBox(x, y, 160f, 104f, 60f, 13f, 6f), UiTheme.GoldHiV3, UiTheme.GoldV3, 4f, 0.4f);
                Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 160f) * (x - 160f) + (y - 104f) * (y - 104f)) - 10f, UiTheme.RoseHi, UiTheme.RoseV3, 3f, 0.4f);
            }
            else
            {
                // Gems peeking from the seam.
                Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 100f) * (x - 100f) + (y - 160f) * (y - 160f)) - 13f, UiTheme.JadeHi, UiTheme.Jade, ink, 0.4f);
                Shape(px, size, size, (x, y) => Mathf.Sqrt((x - 224f) * (x - 224f) + (y - 158f) * (y - 158f)) - 12f, UiTheme.RoseHi, UiTheme.RoseV3, ink, 0.4f);
            }

            // Sparkles.
            Sparkle(px, size, 54, 60, 16);
            Sparkle(px, size, 268, 76, 13);
            Sparkle(px, size, 258, 24, 9);
            return art;
        }

        private static void Sparkle(Color[] px, int size, float cx, float cy, float r)
        {
            Shape(px, size, size, (x, y) => (Mathf.Abs(x - cx) + Mathf.Abs(y - cy) * 2.4f) / 2.4f - r * 0.5f, Color.white, new Color(1f, 0.97f, 0.85f), 2f, 0.5f);
        }

        private static Color FurHi() { return new Color32(0xC9, 0xBE, 0xE0, 0xFF); }
        private static Color FurLo() { return new Color32(0x6E, 0x5C, 0x96, 0xFF); }

        private static void Shape(Color[] px, int w, int h, Func<float, float, float> sdf, Color top, Color bottom, float inkWidth, float gloss)
        {
            for (var y = 0; y < h; y++)
            {
                var ny = 1f - 2f * (y + 0.5f) / h;
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f;
                    var fy = y + 0.5f;
                    var d = sdf(fx, fy);
                    var outlineCov = inkWidth > 0f ? Cov(d - inkWidth) : Cov(d);
                    if (outlineCov <= 0f) continue;
                    var col = px[y * w + x];
                    if (inkWidth > 0f) col = Over(col, UiTheme.InkV3, outlineCov);
                    var fillCov = Cov(d);
                    if (fillCov > 0f)
                    {
                        var fill = Color.Lerp(bottom, top, Mathf.Clamp01(ny * 0.5f + 0.5f));
                        col = Over(col, fill, fillCov);
                        var g = Mathf.Clamp01((ny - 0.1f) / 0.9f) * gloss;
                        if (g > 0f) col = Over(col, Color.white, fillCov * g);
                    }

                    px[y * w + x] = col;
                }
            }
        }

        private static SpriteArt NewArt(string name, int w, int h, float ppu)
        {
            return new SpriteArt { name = name, w = w, h = h, ppu = ppu, px = new Color[w * h] };
        }

        private static void DrawDisc(Color[] px, int w, int h, float cx, float cy, float r, Color hi, Color baseC, Color lo, float ink)
        {
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var fx = x + 0.5f - cx;
                    var fy = y + 0.5f - cy;
                    var d = Mathf.Sqrt(fx * fx + fy * fy) - r;
                    var cov = Cov(d);
                    if (cov <= 0f) continue;
                    var col = Over(px[y * w + x], UiTheme.InkV3, Cov(d - ink));
                    var fill = Cov(d + ink * 0.6f);
                    if (fill > 0f)
                    {
                        var t = Mathf.Clamp01(fy / r * 0.5f + 0.5f);
                        col = Over(col, Color.Lerp(lo, hi, t), fill);
                        col = Over(col, Color.white, fill * Mathf.Clamp01((t - 0.55f) * 2f) * 0.5f);
                    }

                    px[y * w + x] = col;
                }
            }
        }

        // ====================== PRIMITIVES ======================

        private static Color Over(Color dst, Color src, float coverage)
        {
            coverage = Mathf.Clamp01(coverage) * src.a;
            if (coverage <= 0f) return dst;
            var outA = coverage + dst.a * (1f - coverage);
            if (outA <= 0.00001f) return new Color(0f, 0f, 0f, 0f);
            var r = (src.r * coverage + dst.r * dst.a * (1f - coverage)) / outA;
            var g = (src.g * coverage + dst.g * dst.a * (1f - coverage)) / outA;
            var b = (src.b * coverage + dst.b * dst.a * (1f - coverage)) / outA;
            return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), Mathf.Clamp01(outA));
        }

        private static float Cov(float d)
        {
            return Mathf.Clamp01(0.5f - d);
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                var n = (uint)(x * 374761393 + y * 668265263 + 1337 * 1274126177);
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        private static float RoundBox(float x, float y, float cx, float cy, float hx, float hy, float r)
        {
            var qx = Mathf.Abs(x - cx) - (hx - r);
            var qy = Mathf.Abs(y - cy) - (hy - r);
            var ax = Mathf.Max(qx, 0f);
            var ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            var px = (x - cx) / rx;
            var py = (y - cy) / ry;
            return (Mathf.Sqrt(px * px + py * py) - 1f) * Mathf.Min(rx, ry);
        }

        private static float PolySdf(float x, float y, Vector2[] pts)
        {
            var n = pts.Length;
            var d = (x - pts[0].x) * (x - pts[0].x) + (y - pts[0].y) * (y - pts[0].y);
            var s = 1f;
            var j = n - 1;
            for (var i = 0; i < n; i++)
            {
                var ex = pts[j].x - pts[i].x;
                var ey = pts[j].y - pts[i].y;
                var wx = x - pts[i].x;
                var wy = y - pts[i].y;
                var t = Mathf.Clamp01((wx * ex + wy * ey) / Mathf.Max(0.0001f, ex * ex + ey * ey));
                var bx = wx - ex * t;
                var by = wy - ey * t;
                d = Mathf.Min(d, bx * bx + by * by);
                var c1 = y >= pts[i].y;
                var c2 = y < pts[j].y;
                var c3 = ex * wy > ey * wx;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
                j = i;
            }

            return s * Mathf.Sqrt(d);
        }
    }
}
