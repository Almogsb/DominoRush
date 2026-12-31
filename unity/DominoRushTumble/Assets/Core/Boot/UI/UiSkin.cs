using System;
using System.Collections.Generic;
using UnityEngine;

namespace DominoRush.Core.UI
{
    // Runtime loader for the baked "Royal Storybook" skin. Reads Resources/UiSkin/ui-skin.json and
    // builds sprites at runtime with Sprite.Create, so there is no PNG importer dependency.
    public static class UiSkin
    {
        [Serializable]
        public sealed class SheetDef
        {
            public string id;
            public string file;
            public int width;
            public int height;
        }

        [Serializable]
        public sealed class SpriteDef
        {
            public string name;
            public string sheet;
            public int x;
            public int y;
            public int w;
            public int h;
            public float l;
            public float b;
            public float r;
            public float t;
            public float ppu = 100f;
            public float pivotX = 0.5f;
            public float pivotY = 0.5f;
        }

        [Serializable]
        public sealed class Manifest
        {
            public string version;
            public SheetDef[] sheets;
            public SpriteDef[] sprites;
        }

        private static bool attempted;
        private static Manifest manifest;
        private static readonly Dictionary<string, SpriteDef> defs = new Dictionary<string, SpriteDef>();
        private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        public static string Version
        {
            get { Ensure(); return manifest != null ? manifest.version : string.Empty; }
        }

        public static bool Ready
        {
            get { Ensure(); return defs.Count > 0; }
        }

        public static int SpriteCount
        {
            get { Ensure(); return defs.Count; }
        }

        private static void Ensure()
        {
            if (attempted) return;
            attempted = true;
            try
            {
                var asset = Resources.Load<TextAsset>("UiSkin/ui-skin");
                if (asset == null) return;
                var parsed = JsonUtility.FromJson<Manifest>(asset.text);
                if (parsed == null || parsed.sprites == null || parsed.sprites.Length == 0) return;
                manifest = parsed;
                for (var i = 0; i < parsed.sprites.Length; i++)
                {
                    var def = parsed.sprites[i];
                    if (def != null && !string.IsNullOrEmpty(def.name)) defs[def.name] = def;
                }
            }
            catch (Exception error)
            {
                Debug.Log("UiSkin manifest ignored: " + error.Message);
                defs.Clear();
            }
        }

        public static void ResetForTests()
        {
            attempted = false;
            manifest = null;
            defs.Clear();
            textures.Clear();
            sprites.Clear();
        }

        public static bool Has(string name)
        {
            Ensure();
            return !string.IsNullOrEmpty(name) && defs.ContainsKey(name);
        }

        public static Sprite Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Ensure();
            Sprite cached;
            if (sprites.TryGetValue(name, out cached)) return cached;
            SpriteDef def;
            if (!defs.TryGetValue(name, out def)) return null;
            var texture = TextureFor(def.sheet);
            if (texture == null) return null;
            var rect = new Rect(def.x, def.y, def.w, def.h);
            var border = new Vector4(def.l, def.b, def.r, def.t);
            var sprite = Sprite.Create(texture, rect, new Vector2(def.pivotX > 0f ? def.pivotX : 0.5f, def.pivotY > 0f ? def.pivotY : 0.5f), def.ppu > 0f ? def.ppu : 100f, 0, SpriteMeshType.FullRect, border);
            sprite.name = name;
            sprites[name] = sprite;
            return sprite;
        }

        public static Sprite Get(string name, Sprite fallback)
        {
            var sprite = Get(name);
            return sprite != null ? sprite : fallback;
        }

        public static Sprite Icon(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return null;
            return Get("icon_" + kind);
        }

        public static Sprite Rich(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return null;
            return Get("rich_" + kind);
        }

        public static bool IsSliced(string name)
        {
            Ensure();
            SpriteDef def;
            if (!defs.TryGetValue(name, out def)) return false;
            return def.l > 0f || def.b > 0f || def.r > 0f || def.t > 0f;
        }

        private static Texture2D TextureFor(string sheetId)
        {
            if (string.IsNullOrEmpty(sheetId)) return null;
            Texture2D cached;
            if (textures.TryGetValue(sheetId, out cached)) return cached;
            var file = sheetId;
            if (manifest != null && manifest.sheets != null)
            {
                for (var i = 0; i < manifest.sheets.Length; i++)
                {
                    var sheet = manifest.sheets[i];
                    if (sheet != null && sheet.id == sheetId && !string.IsNullOrEmpty(sheet.file)) { file = sheet.file; break; }
                }
            }

            var texture = Resources.Load<Texture2D>("UiSkin/" + file);
            if (texture == null) texture = Resources.Load<Texture2D>(file);
            if (texture != null)
            {
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                textures[sheetId] = texture;
            }

            return texture;
        }
    }
}
