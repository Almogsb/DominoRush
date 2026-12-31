using System.Collections.Generic;
using UnityEngine;

namespace DominoRush.Core.UI
{
    public static class ProceduralTextures
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        private static readonly Vector2[] GemPoints =
        {
            new Vector2(-0.46f, 0.60f), new Vector2(0.46f, 0.60f), new Vector2(0.74f, 0.14f),
            new Vector2(0.00f, -0.72f), new Vector2(-0.74f, 0.14f),
        };

        private static readonly Vector2[] ShieldPoints =
        {
            new Vector2(-0.62f, 0.68f), new Vector2(0.62f, 0.68f), new Vector2(0.62f, 0.10f),
            new Vector2(0.00f, -0.74f), new Vector2(-0.62f, 0.10f),
        };

        private static readonly Vector2[] ShieldInnerPoints =
        {
            new Vector2(-0.45f, 0.50f), new Vector2(0.45f, 0.50f), new Vector2(0.45f, 0.12f),
            new Vector2(0.00f, -0.48f), new Vector2(-0.45f, 0.12f),
        };

        private static readonly Vector2[] SpeakerPoints =
        {
            new Vector2(-0.62f, 0.20f), new Vector2(-0.24f, 0.20f), new Vector2(0.26f, 0.58f),
            new Vector2(0.26f, -0.58f), new Vector2(-0.24f, -0.20f), new Vector2(-0.62f, -0.20f),
        };

        private static readonly Vector2[] TrophyCupPoints =
        {
            new Vector2(-0.44f, 0.68f), new Vector2(0.44f, 0.68f), new Vector2(0.36f, 0.20f),
            new Vector2(0.14f, 0.04f), new Vector2(-0.14f, 0.04f), new Vector2(-0.36f, 0.20f),
        };

        private static readonly Vector2[] HeartPoints =
        {
            new Vector2(-0.54f, 0.06f), new Vector2(0.54f, 0.06f), new Vector2(0.00f, -0.68f),
        };

        private static readonly Vector2[] ShieldOutlinePoints = ScalePoints(ShieldPoints, 1.14f);
        private static readonly Vector2[] ShieldLineOuter = ScalePoints(ShieldPoints, 0.86f);
        private static readonly Vector2[] ShieldLineInner = ScalePoints(ShieldPoints, 0.72f);
        private static readonly Vector2[] GemOutlinePoints = ScalePoints(GemPoints, 1.12f);

        private static Vector2[] ScalePoints(Vector2[] pts, float scale)
        {
            var result = new Vector2[pts.Length];
            for (var i = 0; i < pts.Length; i++) result[i] = pts[i] * scale;
            return result;
        }

        public static Sprite RoundedRect(int radius, int width = 96, int height = 96)
        {
            var key = "rr:" + radius + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var coverage = RoundedCoverage(x + 0.5f, y + 0.5f, width, height, r);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, coverage);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite RoundedRectStroked(int radius, int border = 4, int width = 96, int height = 96)
        {
            var b = Mathf.Clamp(border, 1, Mathf.Min(width, height) / 3);
            var key = "rrs:" + radius + ":" + b + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            var innerRadius = Mathf.Max(1, r - b);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var sx = x + 0.5f;
                    var sy = y + 0.5f;
                    var dOuter = RoundedSdf(sx, sy, width, height, r);
                    var dInner = RoundedSdf(sx - b, sy - b, width - b * 2, height - b * 2, innerRadius);
                    var alpha = Mathf.Clamp01(0.5f - dOuter) * Mathf.Clamp01(0.5f + dInner);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite RoundedHighlight(int radius, int width = 96, int height = 96)
        {
            var key = "rrh:" + radius + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var coverage = RoundedCoverage(x + 0.5f, y + 0.5f, width, height, r);
                    var ny = (y + 0.5f) / height;
                    var glow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.34f, 1f, ny));
                    pixels[y * width + x] = new Color(1f, 1f, 1f, coverage * glow);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite RoundedShade(int radius, int width = 96, int height = 96)
        {
            var key = "rrd:" + radius + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var coverage = RoundedCoverage(x + 0.5f, y + 0.5f, width, height, r);
                    var ny = (y + 0.5f) / height;
                    var bottom = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0f, ny));
                    pixels[y * width + x] = new Color(1f, 1f, 1f, coverage * bottom);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite FadeDown()
        {
            Sprite cached;
            if (Cache.TryGetValue("fade-down", out cached) && cached != null) return cached;
            const int width = 4;
            const int height = 96;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            {
                var t = y / (float)(height - 1);
                var a = Mathf.SmoothStep(0f, 1f, t);
                for (var x = 0; x < width; x++) pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["fade-down"] = sprite;
            return sprite;
        }

        public static Sprite FadeUp()
        {
            Sprite cached;
            if (Cache.TryGetValue("fade-up", out cached) && cached != null) return cached;
            const int width = 4;
            const int height = 96;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            {
                var t = y / (float)(height - 1);
                var a = Mathf.SmoothStep(1f, 0f, t);
                for (var x = 0; x < width; x++) pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["fade-up"] = sprite;
            return sprite;
        }

        // Soft light rays for the burst behind a reward icon.
        public static Sprite Sunburst()
        {
            Sprite cached;
            if (Cache.TryGetValue("sunburst", out cached) && cached != null) return cached;
            const int size = 160;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var ray = Mathf.SmoothStep(0.25f, 0.75f, Mathf.Abs(Mathf.Sin(Mathf.Atan2(dy, dx) * 6f)));
                    var a = Mathf.Clamp01(1f - d) * Mathf.SmoothStep(0f, 0.25f, d) * ray;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache["sunburst"] = sprite;
            return sprite;
        }

        public static Sprite RadialGlow()
        {
            Sprite cached;
            if (Cache.TryGetValue("radial-glow", out cached) && cached != null) return cached;
            const int size = 96;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Clamp01(1f - d);
                    a = a * a;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache["radial-glow"] = sprite;
            return sprite;
        }

        public static Sprite CircleGloss()
        {
            Sprite cached;
            if (Cache.TryGetValue("circle-gloss", out cached) && cached != null) return cached;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x - center) / center;
                    var ny = (y - center) / center;
                    var inside = nx * nx + ny * ny <= 0.94f;
                    var gloss = Mathf.Clamp01((ny - 0.12f) * 1.9f) * Mathf.Clamp01(1f - Mathf.Abs(nx) * 1.05f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, inside ? gloss * 0.55f : 0f);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache["circle-gloss"] = sprite;
            return sprite;
        }

        public static Sprite GradientGoldOrange()
        {
            Sprite cached;
            if (Cache.TryGetValue("grad-gold-orange", out cached) && cached != null) return cached;
            const int width = 64;
            const int height = 4;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var gold = new Color32(0xFF, 0xC9, 0x3C, 0xFF);
            var orange = new Color32(0xFF, 0x7A, 0x1A, 0xFF);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    pixels[y * width + x] = Color.Lerp(gold, orange, x / (float)(width - 1));
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["grad-gold-orange"] = sprite;
            return sprite;
        }

        public static Sprite GradientGreen()
        {
            Sprite cached;
            if (Cache.TryGetValue("grad-green", out cached) && cached != null) return cached;
            const int width = 64;
            const int height = 4;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var top = new Color32(0x4B, 0xD2, 0x7E, 0xFF);
            var bottom = new Color32(0x22, 0x98, 0x4F, 0xFF);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    pixels[y * width + x] = Color.Lerp(bottom, top, x / (float)(width - 1));
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["grad-green"] = sprite;
            return sprite;
        }

        public static Sprite Circle()
        {
            Sprite cached;
            if (Cache.TryGetValue("circle", out cached) && cached != null) return cached;
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = x + 0.5f - (center + 0.5f);
                    var dy = y + 0.5f - (center + 0.5f);
                    var d = Mathf.Sqrt(dx * dx + dy * dy) - center + 0.5f;
                    var alpha = Mathf.Clamp01(0.5f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache["circle"] = sprite;
            return sprite;
        }

        public static Sprite GradientTop()
        {
            Sprite cached;
            if (Cache.TryGetValue("grad-top", out cached) && cached != null) return cached;
            const int width = 4;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            {
                var a = Mathf.SmoothStep(1f, 0f, y / (float)(height - 1));
                for (var x = 0; x < width; x++) pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["grad-top"] = sprite;
            return sprite;
        }

        public static Sprite Gloss()
        {
            Sprite cached;
            if (Cache.TryGetValue("gloss", out cached) && cached != null) return cached;
            const int width = 4;
            const int height = 64;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            for (var y = 0; y < height; y++)
            {
                var a = Mathf.SmoothStep(0f, 1f, y / (float)(height - 1));
                for (var x = 0; x < width; x++) pixels[y * width + x] = new Color(1f, 1f, 1f, a);
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
            Cache["gloss"] = sprite;
            return sprite;
        }

        public static Sprite Ring(int size = 96)
        {
            var key = "ring:" + size;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var c = size * 0.5f;
            var outer = c - 2f;
            var inner = outer * 0.72f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var dx = x + 0.5f - c;
                    var dy = y + 0.5f - c;
                    var r = Mathf.Sqrt(dx * dx + dy * dy);
                    var a = Mathf.Clamp01(outer - r + 0.5f) * Mathf.Clamp01(r - inner + 0.5f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite Icon(string kind)
        {
            var baked = UiSkin.Icon(kind);
            if (baked != null) return baked;
            var key = "icon:" + kind;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x - center) / center;
                    var ny = (y - center) / center;
                    var d = ShapeSdf(kind, nx, ny);
                    var alpha = Mathf.Clamp01(0.5f - d * (center * 0.92f));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite GlossArc(int radius, int width = 96, int height = 96)
        {
            var key = "rra:" + radius + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var coverage = RoundedCoverage(x + 0.5f, y + 0.5f, width, height, r);
                    var nx = ((x + 0.5f) / width) * 2f - 1f;
                    var ny = (y + 0.5f) / height;
                    var ex = nx / 0.98f;
                    var ey = (ny - 0.88f) / 0.5f;
                    var oval = Mathf.Clamp01((1f - Mathf.Sqrt(ex * ex + ey * ey)) * 5f);
                    pixels[y * width + x] = new Color(1f, 1f, 1f, coverage * oval);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite InnerShadow(int radius, int width = 96, int height = 96)
        {
            var key = "rri:" + radius + ":" + width + ":" + height;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color[width * height];
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            var band = Mathf.Min(width, height) * 0.16f;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var d = RoundedSdf(x + 0.5f, y + 0.5f, width, height, r);
                    var edge = Mathf.Clamp01(1f + d / band);
                    var a = edge * edge * edge;
                    pixels[y * width + x] = new Color(1f, 1f, 1f, a);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            var slice = Mathf.Min(r, Mathf.Min(width, height) / 2);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
            Cache[key] = sprite;
            return sprite;
        }

        public static Sprite RichIcon(string kind)
        {
            var baked = UiSkin.Rich(kind);
            if (baked != null) return baked;
            var key = "rich:" + kind;
            Sprite cached;
            if (Cache.TryGetValue(key, out cached) && cached != null) return cached;
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x - center) / center;
                    var ny = (y - center) / center;
                    pixels[y * size + x] = RichPixel(kind, nx, ny);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            Cache[key] = sprite;
            return sprite;
        }

        private struct PixelMixer
        {
            public float r, g, b, a;

            public void Blend(Color color, float coverage)
            {
                coverage *= color.a;
                if (coverage <= 0f) return;
                r = color.r * coverage + r * (1f - coverage);
                g = color.g * coverage + g * (1f - coverage);
                b = color.b * coverage + b * (1f - coverage);
                a = coverage + a * (1f - coverage);
            }

            public Color Result()
            {
                if (a <= 0.001f) return new Color(0f, 0f, 0f, 0f);
                return new Color(Mathf.Clamp01(r / a), Mathf.Clamp01(g / a), Mathf.Clamp01(b / a), Mathf.Clamp01(a));
            }
        }

        private static float Cov(float sdf)
        {
            return Mathf.Clamp01(0.5f - sdf * 62f);
        }

        private static Color Vary(Color bottom, Color top, float ny)
        {
            return Color.Lerp(bottom, top, Mathf.InverseLerp(-0.85f, 0.85f, ny));
        }

        private static Color RichPixel(string kind, float x, float y)
        {
            var m = new PixelMixer();
            var ny = y;
            switch (kind)
            {
                case "coin":
                {
                    m.Blend(new Color32(0x5A, 0x30, 0x0C, 0xFF), Cov(Circle(x, y, 0f, 0f, 0.95f)));
                    m.Blend(Vary(new Color32(0xEE, 0x93, 0x16, 0xFF), new Color32(0xFF, 0xEA, 0x8C, 0xFF), ny), Cov(Circle(x, y, 0f, 0f, 0.83f)));
                    var ring = Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 0.65f) - 0.035f;
                    m.Blend(new Color(0.78f, 0.47f, 0.08f, 0.78f), Cov(ring));
                    var diamond = Polygon(x, y, new[] { new Vector2(0f, 0.4f), new Vector2(0.22f, 0f), new Vector2(0f, -0.4f), new Vector2(-0.22f, 0f) });
                    m.Blend(new Color32(0xC4, 0x76, 0x10, 0xFF), Cov(diamond - 0.035f));
                    m.Blend(Vary(new Color32(0xFF, 0xD3, 0x5C, 0xFF), new Color32(0xFF, 0xF4, 0xB8, 0xFF), ny), Cov(diamond));
                    m.Blend(new Color(1f, 1f, 1f, 0.66f), Cov(Ellipse(x, y, -0.3f, 0.46f, 0.42f, 0.2f)) * Cov(Circle(x, y, 0f, 0f, 0.81f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.85f), Cov(Circle(x, y, 0.36f, 0.38f, 0.06f)));
                    break;
                }
                case "push":
                {
                    m.Blend(new Color32(0x3B, 0x1F, 0x0C, 0xFF), Cov(RoundBox(x, y, 0f, 0f, 0.43f, 0.77f, 0.17f)));
                    m.Blend(Vary(new Color32(0xE8, 0xD5, 0xB0, 0xFF), new Color32(0xFF, 0xF9, 0xE8, 0xFF), ny), Cov(RoundBox(x, y, 0f, 0f, 0.34f, 0.68f, 0.11f)));
                    m.Blend(new Color(0.42f, 0.29f, 0.16f, 0.85f), Cov(Segment(x, y, -0.32f, 0f, 0.32f, 0f, 0.032f)));
                    var pip = new Color32(0xE0, 0x4B, 0x2A, 0xFF);
                    m.Blend(pip, Cov(Circle(x, y, -0.13f, 0.36f, 0.095f)));
                    m.Blend(pip, Cov(Circle(x, y, 0.13f, 0.36f, 0.095f)));
                    m.Blend(pip, Cov(Circle(x, y, -0.14f, -0.34f, 0.095f)));
                    m.Blend(pip, Cov(Circle(x, y, 0f, -0.16f, 0.095f)));
                    m.Blend(pip, Cov(Circle(x, y, 0.14f, -0.52f, 0.095f)));
                    var shadow = new Color(0f, 0f, 0f, 0.28f);
                    m.Blend(shadow, Cov(Circle(x, y, -0.13f, 0.335f, 0.095f)) * Cov(Circle(x, y, -0.13f, 0.36f, 0.095f)));
                    m.Blend(shadow, Cov(Circle(x, y, 0.13f, 0.335f, 0.095f)) * Cov(Circle(x, y, 0.13f, 0.36f, 0.095f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.5f), Cov(Ellipse(x, y, -0.08f, 0.56f, 0.26f, 0.13f)) * Cov(RoundBox(x, y, 0f, 0f, 0.34f, 0.68f, 0.11f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.35f), Cov(Circle(x, y, -0.155f, 0.39f, 0.035f)));
                    break;
                }
                case "shield":
                {
                    m.Blend(new Color32(0x10, 0x20, 0x4F, 0xFF), Cov(Polygon(x, y, ShieldOutlinePoints)));
                    m.Blend(Vary(new Color32(0x2B, 0x58, 0xC8, 0xFF), new Color32(0x7A, 0xD2, 0xFF, 0xFF), ny), Cov(Polygon(x, y, ShieldPoints)));
                    m.Blend(new Color(0.82f, 0.94f, 1f, 0.72f), Cov(Subtract(Polygon(x, y, ShieldLineOuter), Polygon(x, y, ShieldLineInner))));
                    var check = Union(
                        Segment(x, y, -0.26f, 0.06f, -0.06f, -0.16f, 0.085f),
                        Segment(x, y, -0.06f, -0.16f, 0.3f, 0.26f, 0.085f));
                    m.Blend(new Color(0.05f, 0.12f, 0.34f, 0.6f), Cov(Union(
                        Segment(x, y, -0.26f, -0.02f, -0.06f, -0.24f, 0.085f),
                        Segment(x, y, -0.06f, -0.24f, 0.3f, 0.18f, 0.085f))));
                    m.Blend(Color.white, Cov(check));
                    m.Blend(new Color(1f, 1f, 1f, 0.55f), Cov(Ellipse(x, y, -0.24f, 0.44f, 0.3f, 0.16f)) * Cov(Polygon(x, y, ShieldPoints)));
                    break;
                }
                case "card":
                {
                    var back = RotatePoint(x, y, 0.12f, 0.08f, 9f);
                    m.Blend(new Color32(0x2A, 0x16, 0x48, 0xFF), Cov(RoundBox(back.x, back.y, 0f, 0f, 0.42f, 0.62f, 0.13f)));
                    m.Blend(Vary(new Color32(0x5A, 0x30, 0xB0, 0xFF), new Color32(0x8C, 0x5C, 0xE8, 0xFF), back.y), Cov(RoundBox(back.x, back.y, 0f, 0f, 0.35f, 0.55f, 0.09f)));
                    m.Blend(new Color32(0x2A, 0x16, 0x48, 0xFF), Cov(RoundBox(x, y, 0f, 0f, 0.46f, 0.66f, 0.14f)));
                    m.Blend(Vary(new Color32(0x7A, 0x46, 0xDE, 0xFF), new Color32(0xD0, 0xAB, 0xFF, 0xFF), ny), Cov(RoundBox(x, y, 0f, 0f, 0.39f, 0.59f, 0.1f)));
                    var cardBody = RoundBox(x, y, 0f, 0f, 0.39f, 0.59f, 0.1f);
                    m.Blend(new Color(1f, 0.86f, 0.45f, 0.95f), Cov(Subtract(RoundBox(x, y, 0f, 0f, 0.33f, 0.53f, 0.08f), RoundBox(x, y, 0f, 0f, 0.29f, 0.49f, 0.06f))));
                    m.Blend(new Color32(0xB8, 0x6A, 0x12, 0xFF), Cov(StarPolygon(x, y - 0.02f, 5, 0.28f, 0.13f) - 0.025f));
                    m.Blend(Vary(new Color32(0xFF, 0xD3, 0x5C, 0xFF), new Color32(0xFF, 0xF4, 0xB8, 0xFF), ny + 0.02f), Cov(StarPolygon(x, y - 0.02f, 5, 0.22f, 0.1f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.5f), Cov(Ellipse(x, y, -0.13f, 0.4f, 0.3f, 0.16f)) * Cov(cardBody));
                    break;
                }
                case "gem":
                {
                    m.Blend(new Color32(0x2A, 0x0F, 0x3A, 0xFF), Cov(Polygon(x, y, GemOutlinePoints)));
                    var body = Polygon(x, y, GemPoints);
                    Color top = new Color32(0xFF, 0xB8, 0xEE, 0xFF);
                    Color mid = new Color32(0xEC, 0x5F, 0xC8, 0xFF);
                    Color bottom = new Color32(0xA8, 0x33, 0xA8, 0xFF);
                    var bodyColor = ny > 0.14f ? Color.Lerp(top, mid, Mathf.InverseLerp(0.14f, 0.6f, ny)) : Color.Lerp(bottom, mid, Mathf.InverseLerp(-0.72f, 0.14f, ny));
                    m.Blend(bodyColor, Cov(body));
                    var cuts = Union(
                        Segment(x, y, -0.74f, 0.14f, 0.74f, 0.14f, 0.03f),
                        Union(
                            Segment(x, y, -0.46f, 0.6f, -0.2f, 0.14f, 0.028f),
                            Union(
                                Segment(x, y, 0.46f, 0.6f, 0.2f, 0.14f, 0.028f),
                                Union(
                                    Segment(x, y, -0.2f, 0.14f, 0f, -0.72f, 0.028f),
                                    Segment(x, y, 0.2f, 0.14f, 0f, -0.72f, 0.028f)))));
                    m.Blend(new Color(0.42f, 0.10f, 0.42f, 0.85f), Cov(cuts) * Cov(body));
                    m.Blend(new Color(1f, 1f, 1f, 0.3f), Cov(Polygon(x, y, new[] { new Vector2(-0.42f, 0.56f), new Vector2(-0.2f, 0.56f), new Vector2(0f, 0.2f), new Vector2(-0.2f, 0.2f) })));
                    m.Blend(new Color(1f, 1f, 1f, 0.75f), Cov(Ellipse(x, y, -0.3f, 0.44f, 0.16f, 0.09f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.7f), Cov(StarPolygon(x, y - 0.46f, 4, 0.14f, 0.05f)));
                    break;
                }
                case "star":
                {
                    m.Blend(new Color32(0x5A, 0x30, 0x0C, 0xFF), Cov(StarPolygon(x, y, 5, 0.99f, 0.48f)));
                    m.Blend(Vary(new Color32(0xF2, 0x9A, 0x1B, 0xFF), new Color32(0xFF, 0xEC, 0x9A, 0xFF), ny), Cov(StarPolygon(x, y, 5, 0.8f, 0.37f)));
                    m.Blend(new Color(1f, 1f, 1f, 0.55f), Cov(Ellipse(x, y, -0.16f, 0.26f, 0.24f, 0.12f)) * Cov(StarPolygon(x, y, 5, 0.8f, 0.37f)));
                    break;
                }
                case "heart":
                {
                    var outer = Union(Union(Circle(x, y, -0.27f, 0.22f, 0.34f), Circle(x, y, 0.27f, 0.22f, 0.34f)), Polygon(x, y, new[] { new Vector2(-0.6f, 0.06f), new Vector2(0.6f, 0.06f), new Vector2(0f, -0.76f) }));
                    m.Blend(new Color32(0x4A, 0x0F, 0x17, 0xFF), Cov(outer));
                    var inner = Union(Union(Circle(x, y, -0.25f, 0.2f, 0.27f), Circle(x, y, 0.25f, 0.2f, 0.27f)), Polygon(x, y, new[] { new Vector2(-0.49f, 0.08f), new Vector2(0.49f, 0.08f), new Vector2(0f, -0.62f) }));
                    m.Blend(Vary(new Color32(0xDC, 0x37, 0x44, 0xFF), new Color32(0xFF, 0x9C, 0x9C, 0xFF), ny), Cov(inner));
                    m.Blend(new Color(1f, 1f, 1f, 0.55f), Cov(Ellipse(x, y, -0.26f, 0.3f, 0.16f, 0.09f)) * Cov(inner));
                    break;
                }
                default:
                {
                    m.Blend(Color.white, Cov(ShapeSdf(kind, x, y)));
                    break;
                }
            }

            return m.Result();
        }

        private static Vector2 RotatePoint(float x, float y, float ax, float ay, float degrees)
        {
            var rad = degrees * Mathf.Deg2Rad;
            var cos = Mathf.Cos(rad);
            var sin = Mathf.Sin(rad);
            var px = x - ax;
            var py = y - ay;
            return new Vector2(px * cos - py * sin, px * sin + py * cos);
        }

        private static float ShapeSdf(string kind, float x, float y)
        {
            var ax = Mathf.Abs(x);
            var ay = Mathf.Abs(y);
            switch (kind)
            {
                case "coin":
                {
                    var ring = Subtract(Circle(x, y, 0f, 0f, 0.88f), Circle(x, y, 0f, 0f, 0.66f));
                    var diamond = Polygon(x, y, new[]
                    {
                        new Vector2(0f, 0.36f), new Vector2(0.2f, 0f), new Vector2(0f, -0.36f), new Vector2(-0.2f, 0f),
                    });
                    return Union(ring, diamond);
                }
                case "gem":
                {
                    var outer = Polygon(x, y, GemPoints);
                    var cuts = Union(
                        Segment(x, y, -0.74f, 0.14f, 0.74f, 0.14f, 0.034f),
                        Union(
                            Segment(x, y, -0.46f, 0.6f, -0.2f, 0.14f, 0.03f),
                            Union(
                                Segment(x, y, 0.46f, 0.6f, 0.2f, 0.14f, 0.03f),
                                Union(
                                    Segment(x, y, -0.2f, 0.14f, 0f, -0.72f, 0.03f),
                                    Segment(x, y, 0.2f, 0.14f, 0f, -0.72f, 0.03f)))));
                    return Subtract(outer, cuts);
                }
                case "push":
                {
                    var slab = RoundBox(x, y, 0f, 0f, 0.36f, 0.72f, 0.12f);
                    var split = Segment(x, y, -0.4f, 0f, 0.4f, 0f, 0.028f);
                    var pips = Union(
                        Circle(x, y, -0.1f, 0.36f, 0.075f),
                        Union(
                            Circle(x, y, 0.1f, 0.36f, 0.075f),
                            Union(Circle(x, y, -0.1f, -0.36f, 0.075f), Circle(x, y, 0.1f, -0.36f, 0.075f))));
                    return Subtract(Subtract(slab, split), pips);
                }
                case "shield":
                {
                    var outer = Polygon(x, y, ShieldPoints);
                    var inner = Polygon(x, y, ShieldInnerPoints);
                    var outline = Subtract(outer, inner);
                    var check = Union(
                        Segment(x, y, -0.24f, 0.06f, -0.06f, -0.14f, 0.065f),
                        Segment(x, y, -0.06f, -0.14f, 0.28f, 0.24f, 0.065f));
                    return Union(outline, check);
                }
                case "card":
                {
                    var outer = RoundBox(x, y, 0f, 0f, 0.5f, 0.72f, 0.16f);
                    var inner = RoundBox(x, y, 0f, 0f, 0.37f, 0.59f, 0.09f);
                    var outline = Subtract(outer, inner);
                    var spark = Polygon(x, y, new[]
                    {
                        new Vector2(0f, 0.32f), new Vector2(0.19f, 0f), new Vector2(0f, -0.32f), new Vector2(-0.19f, 0f),
                    });
                    return Union(outline, spark);
                }
                case "raid":
                {
                    var bladeA = Segment(x, y, -0.62f, -0.62f, 0.44f, 0.52f, 0.085f);
                    var bladeB = Segment(x, y, 0.62f, -0.62f, -0.44f, 0.52f, 0.085f);
                    var guardA = Segment(x, y, -0.66f, -0.34f, -0.34f, -0.66f, 0.06f);
                    var guardB = Segment(x, y, 0.66f, -0.34f, 0.34f, -0.66f, 0.06f);
                    return Union(Union(bladeA, bladeB), Union(guardA, guardB));
                }
                case "wreck":
                {
                    var head = RoundBox(x, y, 0.06f, 0.46f, 0.52f, 0.24f, 0.08f);
                    var handle = Segment(x, y, -0.02f, 0.26f, -0.2f, -0.62f, 0.1f);
                    return Union(head, handle);
                }
                case "guild":
                {
                    var center = Union(Circle(x, y, 0f, 0.18f, 0.24f), RoundBox(x, y, 0f, -0.46f, 0.4f, 0.26f, 0.18f));
                    var sideR = Union(Circle(x, y, 0.52f, 0.06f, 0.18f), RoundBox(x, y, 0.56f, -0.46f, 0.24f, 0.2f, 0.14f));
                    var sideL = Union(Circle(x, y, -0.52f, 0.06f, 0.18f), RoundBox(x, y, -0.56f, -0.46f, 0.24f, 0.2f, 0.14f));
                    return Union(center, Union(sideL, sideR));
                }
                case "league":
                {
                    var center = RoundBox(x, y, 0f, 0.02f, 0.2f, 0.54f, 0.06f);
                    var left = RoundBox(x, y, -0.46f, -0.18f, 0.2f, 0.36f, 0.06f);
                    var right = RoundBox(x, y, 0.46f, -0.3f, 0.2f, 0.24f, 0.06f);
                    return Union(center, Union(left, right));
                }
                case "pass":
                {
                    var ticket = RoundBox(x, y, 0f, 0f, 0.74f, 0.46f, 0.1f);
                    var notches = Union(Circle(x, y, 0f, 0.46f, 0.13f), Circle(x, y, 0f, -0.46f, 0.13f));
                    var stub = Segment(x, y, -0.28f, 0.5f, -0.28f, -0.5f, 0.018f);
                    return Subtract(Subtract(ticket, notches), stub);
                }
                case "event":
                {
                    var box = RoundBox(x, y, 0f, -0.24f, 0.52f, 0.4f, 0.08f);
                    var lid = RoundBox(x, y, 0f, 0.28f, 0.62f, 0.14f, 0.07f);
                    var gap = Segment(x, y, -0.7f, 0.08f, 0.7f, 0.08f, 0.035f);
                    var bow = Union(Circle(x, y, -0.2f, 0.58f, 0.16f), Circle(x, y, 0.2f, 0.58f, 0.16f));
                    return Union(Subtract(Union(box, lid), gap), bow);
                }
                case "shop":
                {
                    var body = Subtract(RoundBox(x, y, 0f, -0.2f, 0.5f, 0.4f, 0.05f), RoundBox(x, y, 0f, -0.22f, 0.41f, 0.32f, 0.03f));
                    var door = RoundBox(x, y, 0f, -0.44f, 0.13f, 0.2f, 0.04f);
                    var awning = RoundBox(x, y, 0f, 0.42f, 0.64f, 0.2f, 0.1f);
                    var scallops = Union(
                        Circle(x, y, -0.42f, 0.22f, 0.15f),
                        Union(Circle(x, y, 0f, 0.22f, 0.15f), Circle(x, y, 0.42f, 0.22f, 0.15f)));
                    return Union(Union(body, door), Subtract(awning, scallops));
                }
                case "settings":
                {
                    var r = Mathf.Sqrt(x * x + y * y);
                    var angle = Mathf.Atan2(y, x);
                    var teeth = 0.56f + 0.17f * Mathf.Abs(Mathf.Cos(angle * 4f));
                    return Mathf.Max(r - teeth, 0.24f - r);
                }
                case "close":
                    return Union(Segment(x, y, -0.48f, -0.48f, 0.48f, 0.48f, 0.125f), Segment(x, y, 0.48f, -0.48f, -0.48f, 0.48f, 0.125f));
                case "check":
                    return Union(
                        Segment(x, y, -0.56f, -0.04f, -0.18f, -0.44f, 0.135f),
                        Segment(x, y, -0.18f, -0.44f, 0.6f, 0.46f, 0.135f));
                case "sound":
                {
                    var speaker = Polygon(x, y, SpeakerPoints);
                    var r = Mathf.Sqrt(x * x + y * y);
                    var waveA = Mathf.Max(Mathf.Abs(r - 0.5f) - 0.06f, 0.12f - x);
                    var waveB = Mathf.Max(Mathf.Abs(r - 0.78f) - 0.06f, 0.12f - x);
                    return Union(speaker, Union(waveA, waveB));
                }
                case "info":
                {
                    var ring = Subtract(Circle(x, y, 0f, 0f, 0.86f), Circle(x, y, 0f, 0f, 0.72f));
                    var dot = Circle(x, y, 0f, 0.38f, 0.11f);
                    var stem = Segment(x, y, 0f, 0.1f, 0f, -0.46f, 0.1f);
                    return Union(ring, Union(dot, stem));
                }
                case "trophy":
                {
                    var cup = Polygon(x, y, TrophyCupPoints);
                    var r = Mathf.Sqrt((Mathf.Abs(x) - 0.55f) * (Mathf.Abs(x) - 0.55f) + (y - 0.46f) * (y - 0.46f));
                    var handle = Mathf.Max(Mathf.Abs(r - 0.16f) - 0.055f, 0.42f - Mathf.Abs(x));
                    var stem = RoundBox(x, y, 0f, -0.14f, 0.1f, 0.16f, 0.03f);
                    var basePlate = RoundBox(x, y, 0f, -0.46f, 0.42f, 0.12f, 0.06f);
                    var foot = RoundBox(x, y, 0f, -0.66f, 0.52f, 0.08f, 0.04f);
                    return Union(Union(cup, handle), Union(stem, Union(basePlate, foot)));
                }
                case "lock":
                {
                    var body = RoundBox(x, y, 0f, -0.28f, 0.5f, 0.38f, 0.1f);
                    var r = Mathf.Sqrt(x * x + (y - 0.06f) * (y - 0.06f));
                    var shackle = Mathf.Max(Mathf.Abs(r - 0.24f) - 0.06f, 0.02f - y);
                    var keyhole = Union(Circle(x, y, 0f, -0.2f, 0.1f), Segment(x, y, 0f, -0.2f, 0f, -0.44f, 0.055f));
                    return Subtract(Union(body, shackle), keyhole);
                }
                case "star":
                    return StarPolygon(x, y, 5, 0.86f, 0.38f);
                case "heart":
                    return Union(
                        Union(Circle(x, y, -0.27f, 0.22f, 0.3f), Circle(x, y, 0.27f, 0.22f, 0.3f)),
                        Polygon(x, y, HeartPoints));
                case "rocco":
                {
                    var head = Union(Circle(x, y, 0f, -0.06f, 0.56f), Union(Circle(x, y, -0.42f, 0.46f, 0.2f), Circle(x, y, 0.42f, 0.46f, 0.2f)));
                    var maskL = Ellipse(x, y, -0.22f, 0.02f, 0.2f, 0.13f);
                    var maskR = Ellipse(x, y, 0.22f, 0.02f, 0.2f, 0.13f);
                    var nose = Circle(x, y, 0f, -0.3f, 0.1f);
                    return Subtract(Subtract(Subtract(head, maskL), maskR), nose);
                }
                case "energy":
                case "pushAlt":
                    return ShapeSdf("push", x, y);
                case "chest":
                {
                    var body = RoundBox(x, y, 0f, -0.24f, 0.66f, 0.36f, 0.1f);
                    var lid = Union(Ellipse(x, y, 0f, 0.2f, 0.66f, 0.36f), RoundBox(x, y, 0f, 0.1f, 0.66f, 0.2f, 0.06f));
                    var band = Union(RoundBox(x, y, 0f, -0.04f, 0.72f, 0.07f, 0.04f), RoundBox(x, y, 0f, -0.2f, 0.12f, 0.2f, 0.04f));
                    return Union(lid, Union(body, band));
                }
                case "calendar":
                {
                    var body = RoundBox(x, y, 0f, -0.1f, 0.62f, 0.56f, 0.1f);
                    var knobs = Union(Circle(x, y, -0.3f, 0.5f, 0.1f), Circle(x, y, 0.3f, 0.5f, 0.1f));
                    var day = RoundBox(x, y, 0f, -0.16f, 0.24f, 0.2f, 0.06f);
                    return Subtract(Union(body, knobs), day);
                }
                case "flame":
                {
                    var bulb = Circle(x, y, 0f, -0.24f, 0.46f);
                    var tip = Polygon(x, y, new[] { new Vector2(-0.36f, -0.05f), new Vector2(0.06f, 0.8f), new Vector2(0.4f, 0.0f) });
                    var inner = Circle(x, y, 0.04f, -0.26f, 0.22f);
                    return Subtract(Union(bulb, tip), inner);
                }
                case "gift":
                {
                    var box = RoundBox(x, y, 0f, -0.24f, 0.52f, 0.44f, 0.06f);
                    var lid = RoundBox(x, y, 0f, 0.28f, 0.64f, 0.14f, 0.06f);
                    var vGap = RoundBox(x, y, 0f, -0.1f, 0.08f, 0.62f, 0.02f);
                    var hGap = RoundBox(x, y, 0f, 0.28f, 0.68f, 0.045f, 0.02f);
                    var bow = Union(Circle(x, y, -0.22f, 0.6f, 0.17f), Circle(x, y, 0.22f, 0.6f, 0.17f));
                    return Subtract(Union(Union(box, lid), bow), Union(vGap, hGap));
                }
                case "crown":
                {
                    var band = RoundBox(x, y, 0f, -0.46f, 0.62f, 0.14f, 0.05f);
                    var points = Polygon(x, y, new[]
                    {
                        new Vector2(-0.62f, -0.34f), new Vector2(-0.72f, 0.38f), new Vector2(-0.32f, 0.08f),
                        new Vector2(0f, 0.64f), new Vector2(0.32f, 0.08f), new Vector2(0.72f, 0.38f),
                        new Vector2(0.62f, -0.34f),
                    });
                    var gems = Union(Circle(x, y, -0.3f, -0.46f, 0.07f), Union(Circle(x, y, 0f, -0.46f, 0.07f), Circle(x, y, 0.3f, -0.46f, 0.07f)));
                    return Subtract(Union(points, band), gems);
                }
                case "compass":
                {
                    var ring = Subtract(Circle(x, y, 0f, 0f, 0.9f), Circle(x, y, 0f, 0f, 0.72f));
                    var needleA = Polygon(x, y, new[] { new Vector2(0f, 0.56f), new Vector2(0.16f, 0f), new Vector2(-0.16f, 0f) });
                    var needleB = Polygon(x, y, new[] { new Vector2(0f, -0.56f), new Vector2(0.16f, 0f), new Vector2(-0.16f, 0f) });
                    return Union(Union(ring, needleA), needleB);
                }
                case "clock":
                {
                    var ring = Subtract(Circle(x, y, 0f, 0f, 0.88f), Circle(x, y, 0f, 0f, 0.7f));
                    var hands = Union(Segment(x, y, 0f, 0f, 0f, 0.42f, 0.075f), Segment(x, y, 0f, 0f, 0.32f, -0.12f, 0.075f));
                    return Union(ring, Union(hands, Circle(x, y, 0f, 0f, 0.12f)));
                }
                case "plus":
                    return Union(Segment(x, y, -0.52f, 0f, 0.52f, 0f, 0.15f), Segment(x, y, 0f, -0.52f, 0f, 0.52f, 0.15f));
                case "back":
                    return Union(Segment(x, y, 0.5f, 0f, -0.5f, 0f, 0.12f), Union(Segment(x, y, -0.5f, 0f, -0.08f, 0.42f, 0.12f), Segment(x, y, -0.5f, 0f, -0.08f, -0.42f, 0.12f)));
                case "dots":
                case "more":
                    return Union(Circle(x, y, -0.52f, 0f, 0.15f), Union(Circle(x, y, 0f, 0f, 0.15f), Circle(x, y, 0.52f, 0f, 0.15f)));
                case "arrow":
                    return Union(Segment(x, y, 0f, 0.62f, 0f, -0.34f, 0.13f), Polygon(x, y, new[] { new Vector2(-0.44f, -0.18f), new Vector2(0.44f, -0.18f), new Vector2(0f, -0.72f) }));
                case "album":
                    return ShapeSdf("card", x, y);
                case "quests":
                    return ShapeSdf("check", x, y);
                case "world":
                    return ShapeSdf("compass", x, y);
                case "how":
                    return ShapeSdf("info", x, y);
                case "awards":
                    return ShapeSdf("trophy", x, y);
                default:
                    return RoundBox(x, y, 0f, 0f, 0.3f, 0.3f, 0.08f);
            }
        }

        // Exposes the icon silhouettes so the editor skin baker can render enamel medallion art.
        public static float IconShapeSdf(string kind, float x, float y)
        {
            return ShapeSdf(kind, x, y);
        }

        private static float Circle(float x, float y, float cx, float cy, float r)
        {
            var dx = x - cx;
            var dy = y - cy;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            var px = (x - cx) / rx;
            var py = (y - cy) / ry;
            var d = Mathf.Sqrt(px * px + py * py);
            return (d - 1f) * Mathf.Min(rx, ry);
        }

        private static float RoundBox(float x, float y, float cx, float cy, float hx, float hy, float r)
        {
            var qx = Mathf.Abs(x - cx) - (hx - r);
            var qy = Mathf.Abs(y - cy) - (hy - r);
            var ax = Mathf.Max(qx, 0f);
            var ay = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        private static float Segment(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            var pax = x - ax;
            var pay = y - ay;
            var bax = bx - ax;
            var bay = by - ay;
            var h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.0001f, bax * bax + bay * bay));
            var dx = pax - bax * h;
            var dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float Union(float a, float b)
        {
            return Mathf.Min(a, b);
        }

        private static float Subtract(float a, float b)
        {
            return Mathf.Max(a, -b);
        }

        private static float Polygon(float x, float y, Vector2[] pts)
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

        private static float StarPolygon(float x, float y, int points, float outer, float inner)
        {
            var angle = Mathf.Atan2(y, x) - Mathf.PI * 0.5f;
            var radius = Mathf.Sqrt(x * x + y * y);
            var step = 2f * Mathf.PI / points;
            var half = step * 0.5f;
            var folded = Mathf.Abs(Mathf.Repeat(angle + half, step) - half);
            var sinHalf = Mathf.Sin(half);
            var boundary = outer * inner * sinHalf / Mathf.Max(0.0001f, inner * Mathf.Sin(half - folded) + outer * Mathf.Sin(folded));
            return radius - boundary;
        }

        private static float RoundedSdf(float x, float y, float width, float height, float radius)
        {
            var r = Mathf.Min(radius, Mathf.Min(width, height) / 2);
            var px = Mathf.Abs(x - width * 0.5f) - (width * 0.5f - r);
            var py = Mathf.Abs(y - height * 0.5f) - (height * 0.5f - r);
            var ax = Mathf.Max(px, 0f);
            var ay = Mathf.Max(py, 0f);
            return Mathf.Sqrt(ax * ax + ay * ay) + Mathf.Min(Mathf.Max(px, py), 0f) - r;
        }

        private static float RoundedCoverage(float x, float y, float width, float height, float radius)
        {
            return Mathf.Clamp01(0.5f - RoundedSdf(x, y, width, height, radius));
        }
    }
}
