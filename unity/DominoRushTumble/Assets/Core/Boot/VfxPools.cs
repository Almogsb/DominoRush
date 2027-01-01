using DominoRush.Features.Tumble;
using UnityEngine;
using UnityEngine.Rendering;

namespace DominoRush.Core.Boot
{
    public sealed class VfxQuad
    {
        public GameObject gameObject;
        public Transform transform;
        public MeshRenderer renderer;
        public MaterialPropertyBlock block;
    }

    public static class VfxPools
    {
        public static readonly int ColorId = Shader.PropertyToID("_Color");
        public static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        public static readonly int BeamColorId = Shader.PropertyToID("_BeamColor");
        public static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        public static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        public static readonly int IntensityId = Shader.PropertyToID("_Intensity");

        public static readonly Color Gold = new Color(1f, 0.84f, 0.32f, 1f);
        public static readonly Color TextGold = new Color(1f, 0.58f, 0.02f, 1f); // orange: the tone curve turns a true gold olive
        public static readonly Color WarmGold = new Color(1f, 0.93f, 0.64f, 1f);
        public static readonly Color Green = new Color(0.46f, 0.95f, 0.56f, 1f);
        public static readonly Color Red = new Color(1f, 0.4f, 0.3f, 1f);
        public static readonly Color Cyan = new Color(0.44f, 0.84f, 1f, 1f);
        public static readonly Color White = new Color(1f, 0.98f, 0.94f, 1f);
        public static readonly Color Pink = new Color(1f, 0.62f, 0.8f, 1f);
        public static readonly Color Stone = new Color(0.76f, 0.8f, 0.88f, 1f);
        public static readonly Color Wood = new Color(0.92f, 0.74f, 0.5f, 1f);

        private static Mesh quadMesh;
        private static Texture2D circleTexture;
        private static Texture2D sparkTexture;
        private static Texture2D starTexture;
        private static Texture2D ringTexture;
        private static Material circleMaterial;
        private static Material sparkMaterial;
        private static Material starMaterial;
        private static Material ringMaterial;
        private static Material beamMaterial;
        private static Material flashMaterial;
        private static bool initialized;

        public static Material SignMaterial(string sign)
        {
            return MakeSpriteMaterial(Resources.Load<Texture2D>("UiIcons/sign_" + sign));
        }

        public static Material CircleMaterial
        {
            get { EnsureInitialized(); return circleMaterial; }
        }

        public static Material SparkMaterial
        {
            get { EnsureInitialized(); return sparkMaterial; }
        }

        public static Material RingMaterial
        {
            get { EnsureInitialized(); return ringMaterial; }
        }

        public static Material StarMaterial
        {
            get { EnsureInitialized(); return starMaterial; }
        }

        public static Material BeamMaterial
        {
            get { EnsureInitialized(); return beamMaterial; }
        }

        public static Material FlashMaterial
        {
            get { EnsureInitialized(); return flashMaterial; }
        }

        public static void EnsureInitialized()
        {
            if (initialized && quadMesh != null && circleMaterial != null && sparkMaterial != null && starMaterial != null && ringMaterial != null && beamMaterial != null && flashMaterial != null)
            {
                return;
            }

            BuildQuadMesh();
            circleTexture = BuildTexture("VfxCircle", 16, 0);
            sparkTexture = BuildTexture("VfxSpark", 16, 1);
            starTexture = BuildTexture("VfxStar", 32, 3);
            ringTexture = BuildTexture("VfxRing", 32, 2);
            circleMaterial = MakeSpriteMaterial(circleTexture);
            sparkMaterial = MakeSpriteMaterial(sparkTexture);
            starMaterial = MakeSpriteMaterial(starTexture);
            ringMaterial = MakeSpriteMaterial(ringTexture);
            flashMaterial = MakeSpriteMaterial(circleTexture);
            beamMaterial = MakeBeamMaterial();
            initialized = true;
        }

        public static VfxQuad CreateQuad(string name, Transform parent, Material material)
        {
            EnsureInitialized();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = quadMesh;
            var renderer = go.AddComponent<MeshRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(false);
            return new VfxQuad
            {
                gameObject = go,
                transform = go.transform,
                renderer = renderer,
                block = new MaterialPropertyBlock(),
            };
        }

        public static void Tint(VfxQuad quad, Color color)
        {
            if (quad == null || quad.renderer == null) return;
            quad.block.SetColor(ColorId, color);
            quad.block.SetColor(BaseColorId, color);
            quad.block.SetColor(BeamColorId, color);
            quad.renderer.SetPropertyBlock(quad.block);
        }

        public static Color MaterialColor(string material)
        {
            if (string.IsNullOrEmpty(material)) return Wood;
            if (string.Equals(material, "gold", System.StringComparison.OrdinalIgnoreCase)) return Gold;
            if (string.Equals(material, "candy", System.StringComparison.OrdinalIgnoreCase)) return Pink;
            if (string.Equals(material, "stone", System.StringComparison.OrdinalIgnoreCase)) return Stone;
            return Wood;
        }

        public static Color OutcomeColor(string outcome)
        {
            if (outcome == TumbleOutcomes.Jackpot || outcome == TumbleOutcomes.CoinsLarge) return Gold;
            if (outcome == TumbleOutcomes.Raid) return Cyan;
            if (outcome == TumbleOutcomes.Wreck) return Red;
            if (outcome == TumbleOutcomes.Shield) return Cyan;
            if (outcome == TumbleOutcomes.Relic) return WarmGold;
            return WarmGold;
        }

        private static void BuildQuadMesh()
        {
            quadMesh = new Mesh();
            quadMesh.name = "VfxUnitQuad";
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f),
            };
            quadMesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
            };
            quadMesh.colors = new[]
            {
                Color.white,
                Color.white,
                Color.white,
                Color.white,
            };
            quadMesh.normals = new[]
            {
                new Vector3(0f, 0f, -1f),
                new Vector3(0f, 0f, -1f),
                new Vector3(0f, 0f, -1f),
                new Vector3(0f, 0f, -1f),
            };
            quadMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            quadMesh.RecalculateBounds();
        }

        private static Material MakeSpriteMaterial(Texture2D texture)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("DominoRush/ToonDiorama");
            if (shader == null) return null;
            var material = new Material(shader);
            material.name = texture != null ? "Vfx_" + texture.name : "Vfx_White";
            if (texture != null)
            {
                if (material.HasProperty(MainTexId)) material.SetTexture(MainTexId, texture);
                if (material.HasProperty(BaseMapId)) material.SetTexture(BaseMapId, texture);
            }

            if (material.HasProperty(ColorId)) material.SetColor(ColorId, Color.white);
            if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, Color.white);
            material.renderQueue = 3000;
            return material;
        }

        private static Material MakeBeamMaterial()
        {
            var shader = Shader.Find("DominoRush/AdditiveBeam");
            if (shader == null) return MakeSpriteMaterial(circleTexture);
            var material = new Material(shader);
            material.name = "Vfx_Beam";
            if (material.HasProperty(BeamColorId)) material.SetColor(BeamColorId, Color.white);
            if (material.HasProperty(ColorId)) material.SetColor(ColorId, Color.white);
            if (material.HasProperty(IntensityId)) material.SetFloat(IntensityId, 1.35f);
            if (material.HasProperty("_CoreWidth")) material.SetFloat("_CoreWidth", 0.34f);
            if (material.HasProperty("_EdgePower")) material.SetFloat("_EdgePower", 1.9f);
            if (material.HasProperty("_PulseScale")) material.SetFloat("_PulseScale", 3f);
            if (material.HasProperty("_PulseSpeed")) material.SetFloat("_PulseSpeed", 3f);
            if (material.HasProperty("_Pulse")) material.SetFloat("_Pulse", 0.12f);
            if (material.HasProperty("_LengthFade")) material.SetVector("_LengthFade", new Vector4(0.08f, 0.22f, 0f, 0f));
            if (material.HasProperty("_ScrollSpeed")) material.SetVector("_ScrollSpeed", new Vector4(0f, 0f, 0f, 0f));
            material.renderQueue = 3000;
            return material;
        }

        private static Texture2D BuildTexture(string name, int size, int shape)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = name;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size * size];
            var center = (size - 1) * 0.5f;
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var nx = (x - center) / center;
                    var ny = (y - center) / center;
                    var alpha = AlphaFor(shape, nx, ny);
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static float AlphaFor(int shape, float nx, float ny)
        {
            var ax = Mathf.Abs(nx);
            var ay = Mathf.Abs(ny);
            switch (shape)
            {
                case 0:
                {
                    var r = Mathf.Sqrt((nx * nx) + (ny * ny));
                    var a = Mathf.Clamp01(1f - r);
                    return a * a * (3f - (2f * a));
                }
                case 1:
                {
                    var core = Mathf.Clamp01(1f - (Mathf.Sqrt((nx * nx) + (ny * ny)) * 2.5f));
                    var diamond = Mathf.Clamp01(1f - ((ax + ay) * 1.08f));
                    var rayH = Mathf.Clamp01(1f - (ay * 6.5f)) * Mathf.Clamp01(1f - ax);
                    var rayV = Mathf.Clamp01(1f - (ax * 6.5f)) * Mathf.Clamp01(1f - ay);
                    return Mathf.Clamp01(core + (diamond * 0.72f) + ((rayH + rayV) * 0.5f));
                }
                case 3:
                {
                    var r = Mathf.Sqrt((nx * nx) + (ny * ny));
                    var halo = Mathf.Clamp01(1f - r);
                    halo *= halo;
                    var vertical = Mathf.Pow(Mathf.Clamp01(1f - (ax * 8f)), 2.2f) * Mathf.Pow(Mathf.Clamp01(1f - ay), 1.35f);
                    var horizontal = Mathf.Pow(Mathf.Clamp01(1f - (ay * 8f)), 2.2f) * Mathf.Pow(Mathf.Clamp01(1f - ax), 1.35f);
                    var diagonal = Mathf.Pow(Mathf.Clamp01(1f - (Mathf.Abs(ax - ay) * 5.5f)), 2f) * Mathf.Clamp01(1f - ((ax + ay) * 1.35f));
                    var core = Mathf.Clamp01(1f - (r * 3.4f));
                    return Mathf.Clamp01(Mathf.Max(core, Mathf.Max(vertical, horizontal) + (diagonal * 0.45f) + (halo * 0.32f)));
                }
                default:
                {
                    var r = Mathf.Sqrt((nx * nx) + (ny * ny));
                    var t = Mathf.Clamp01(1f - (Mathf.Abs(r - 0.76f) / 0.13f));
                    return t * t * (3f - (2f * t));
                }
            }
        }
    }
}
