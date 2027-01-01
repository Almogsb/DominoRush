using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;
using Text = DominoRush.Core.UI.UiLabel;

namespace DominoRush.Core.UI
{
    public static class UiFonts
    {
        private static Font legacy;
        private static Font display;
        private static Font body;
        private static bool loaded;

        private static void Ensure()
        {
            if (loaded) return;
            loaded = true;
            legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // One geometric sans for the whole game; the earlier rounded pair stays as the fallback.
            display = Resources.Load<Font>("Fonts/Poppins-SemiBold");
            body = Resources.Load<Font>("Fonts/Poppins-Medium");
            if (display == null) display = Resources.Load<Font>("Fonts/LilitaOne-Regular");
            if (body == null) body = Resources.Load<Font>("Fonts/Sniglet-Regular"); // ExtraBold clogs at body sizes on phones
            if (body == null) body = Resources.Load<Font>("Fonts/Sniglet-ExtraBold");
            if (display == null) display = legacy;
            if (body == null) body = legacy;
        }

        public static Font Legacy { get { Ensure(); return legacy; } }
        public static Font Display { get { Ensure(); return display; } }
        public static Font Body { get { Ensure(); return body; } }
        public static Font Default { get { Ensure(); return body; } }

        public static bool IsFallbackLegacy(Font font)
        {
            Ensure();
            return font == null || font == legacy;
        }

        private static readonly Dictionary<Font, TMP_FontAsset> tmpAssets = new Dictionary<Font, TMP_FontAsset>();
        private static readonly Dictionary<string, Material> tmpMaterials = new Dictionary<string, Material>();

        // SDF font asset built from the bundled TTF on first use (dynamic atlas: glyphs are added as they appear).
        public static TMP_FontAsset Tmp(Font font)
        {
            Ensure();
            TMP_FontAsset asset;
            if (font != null && tmpAssets.TryGetValue(font, out asset) && asset != null) return asset;
            var fallback = TMP_Settings.defaultFontAsset;
            asset = font != null && font != legacy ? TMP_FontAsset.CreateFontAsset(font, 90, 12, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true) : null;
            if (asset == null) asset = fallback;
            else
            {
                asset.name = font.name + " SDF";
                if (fallback != null)
                {
                    asset.material.shader = fallback.material.shader; // the one TMP shader guaranteed to be in a player build
                    asset.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
                    if (font == display) asset.material.SetFloat("_FaceDilate", 0.14f); // a touch heavier: titles and buttons carry the hierarchy
                }
            }

            if (font != null) tmpAssets[font] = asset;
            return asset;
        }

        public static Material LabelMaterial(TMP_FontAsset asset, bool shadow, bool outline)
        {
            if (asset == null) return null;
            if (!shadow && !outline) return asset.material;
            var key = asset.name + (shadow ? "+s" : string.Empty) + (outline ? "+o" : string.Empty);
            Material material;
            if (tmpMaterials.TryGetValue(key, out material) && material != null) return material;
            material = new Material(asset.material) { name = key };
            if (shadow)
            {
                material.EnableKeyword("UNDERLAY_ON");
                material.SetColor("_UnderlayColor", new Color(0.09f, 0.08f, 0.23f, 0.8f));
                material.SetFloat("_UnderlayOffsetX", 0f);
                material.SetFloat("_UnderlayOffsetY", -0.5f);
                material.SetFloat("_UnderlayDilate", 0.4f);
                material.SetFloat("_UnderlaySoftness", 0.4f);
            }

            if (outline)
            {
                material.EnableKeyword("OUTLINE_ON");
                material.SetColor("_OutlineColor", new Color(0.10f, 0.04f, 0.13f, 1f));
                material.SetFloat("_OutlineWidth", 0.14f);
                material.SetFloat("_FaceDilate", 0.1f);
            }

            tmpMaterials[key] = material;
            return material;
        }

        public static TextAlignmentOptions Align(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.Left;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.Right;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.Center;
            }
        }

        public static Font ForLabel(int baseSize, bool bold)
        {
            Ensure();
            if (bold) return display;
            if (baseSize >= 40) return display;
            return body;
        }

        public static bool IsDisplay(Font font)
        {
            Ensure();
            return font != null && font == display && display != legacy;
        }
    }

    public sealed class UiFactory
    {
        public readonly Canvas Canvas;
        public readonly RectTransform CanvasRect;
        public readonly RectTransform SafeRoot;
        public readonly Transform WorldLayer;
        public readonly Transform HudLayer;
        public readonly Transform SheetLayer;
        public readonly Transform ModalLayer;
        public readonly Transform ToastLayer;

        public UiFactory(Transform parent, int sortingOrder = 50)
        {
            var canvasGo = new GameObject("DominoRushCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            Canvas = canvasGo.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = sortingOrder;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = UiTheme.RefResolution;
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var eventSystemGo = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                eventSystemGo.transform.SetParent(parent, false);
            }

            var safeGo = canvasGo.AddComponent<SafeAreaFitter>();
            CanvasRect = canvasGo.GetComponent<RectTransform>();
            SafeRoot = CreateRect("SafeRoot", CanvasRect);
            Stretch(SafeRoot);
            safeGo.Configure(SafeRoot, CanvasRect);
            WorldLayer = CreateRect("WorldOverlay", SafeRoot);
            Stretch((RectTransform)WorldLayer);
            HudLayer = CreateRect("HUD", SafeRoot);
            Stretch((RectTransform)HudLayer);
            SheetLayer = CreateRect("Sheets", SafeRoot);
            Stretch((RectTransform)SheetLayer);
            ModalLayer = CreateRect("Modals", SafeRoot);
            Stretch((RectTransform)ModalLayer);
            ToastLayer = CreateRect("Toasts", SafeRoot);
            Stretch((RectTransform)ToastLayer);
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
        }

        private static bool Hc => AccessibilitySettings.HighContrast;

        public static Sprite Rounded(int radius)
        {
            var size = Mathf.Max(96, radius * 2 + 8);
            return ProceduralTextures.RoundedRect(radius, size, size);
        }

        // Pins a rect to one point of its parent.
        public static void Pin(RectTransform rect, float ax, float ay, float x, float y, float width, float height)
        {
            var a = new Vector2(ax, ay);
            Anchor(rect, a, a, a);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
        }

        public static Image AddOverlay(Transform parent, string name, Sprite sprite, Color color)
        {
            var rect = CreateRect(name, parent);
            Stretch(rect);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null && sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Image Panel(Transform parent, string name, Color color, int radius = 28)
        {
            var image = AddOverlay(parent, name, Rounded(radius), color);
            image.raycastTarget = true;
            return image;
        }

        // The one surface everything is built from: soft shadow, optional darker lip under it, then the face.
        // Returns the face; its parent is the root to position and to put content on.
        public static Image Surface(Transform parent, string name, int radius, Color fill, float shadow = 0.12f, float depth = 0f, Color? lip = null)
        {
            var root = CreateRect(name, parent);
            if (shadow > 0f && !Hc)
            {
                const int blur = 20;
                var soft = AddOverlay(root, "Shadow", ProceduralTextures.SoftShadow(radius, blur), new Color(0f, 0f, 0f, Mathf.Min(0.6f, shadow * 2f)));
                soft.rectTransform.offsetMin = new Vector2(-blur, -blur - 10f);
                soft.rectTransform.offsetMax = new Vector2(blur, blur - 10f);
            }

            if (Hc)
            {
                AddOverlay(root, "Lip", Rounded(radius), depth > 0f ? UiTheme.Frame : UiTheme.CardBorder);
                var hcFace = AddOverlay(root, "Fill", Rounded(Mathf.Max(4, radius - 3)), fill);
                hcFace.rectTransform.offsetMin = new Vector2(3f, 3f);
                hcFace.rectTransform.offsetMax = new Vector2(-3f, -3f);
                return hcFace;
            }

            if (depth > 0f) AddOverlay(root, "Lip", Rounded(radius), lip ?? UiTheme.Lip(fill));
            var face = AddOverlay(root, "Fill", Rounded(radius), fill);
            face.rectTransform.offsetMin = new Vector2(0f, depth);
            if (depth <= 0f && (fill == UiTheme.Card || fill == UiTheme.Panel))
            {
                var rim = AddOverlay(root, "Rim", Rounded(radius), UiTheme.CardBorder);
                rim.transform.SetSiblingIndex(face.transform.GetSiblingIndex());
                face.sprite = Rounded(radius - 2);
                face.rectTransform.offsetMin = new Vector2(2f, 2f);
                face.rectTransform.offsetMax = new Vector2(-2f, -2f);
            }

            return face;
        }

        public static Image Card(Transform parent, string name, int radius = 32)
        {
            return Surface(parent, name, radius, UiTheme.Card, 0.09f);
        }

        // Deep colour card for the one thing that matters most on a sheet, with a quiet domino-pip motif.
        public static Image HeroSurface(Transform parent, string name, Color color, int radius = 40)
        {
            if (Hc) return Surface(parent, name, radius, UiTheme.Card, 0f);
            var face = Surface(parent, name, radius, color, 0.20f);
            AddOverlay(face.transform, "Light", ProceduralTextures.RoundedHighlight(radius), new Color(1f, 1f, 1f, 0.10f));
            AddOverlay(face.transform, "Deep", ProceduralTextures.RoundedShade(radius), new Color(UiTheme.Ink.r, UiTheme.Ink.g, UiTheme.Ink.b, 0.30f));
            for (var i = 0; i < 3; i++)
            {
                var pip = AddOverlay(face.transform, "Pip" + i, ProceduralTextures.Circle(), new Color(1f, 1f, 1f, 0.07f));
                Pin(pip.rectTransform, 1f, 0.5f, -30f - i * 44f, 42f - i * 42f, 40f, 40f);
            }

            return face;
        }

        public static Image Solid(Transform parent, string name, Color color)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            return image;
        }

        public static Image Halo(Transform parent, string name, Color color)
        {
            return AddOverlay(parent, name, ProceduralTextures.RadialGlow(), color);
        }

        private static readonly Dictionary<string, Sprite> iconSprites = new Dictionary<string, Sprite>();

        // Original icon art: Resources/UiIcons, drawn by Tools~/make_ui_icons.py. The procedural set is the fallback.
        public static Sprite IconSprite(string kind)
        {
            if (string.IsNullOrEmpty(kind)) return null;
            Sprite sprite;
            if (iconSprites.TryGetValue(kind, out sprite) && sprite != null) return sprite;
            var texture = Resources.Load<Texture2D>("UiIcons/" + kind);
            if (texture != null) sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            else sprite = kind.StartsWith("glyph_") ? ProceduralTextures.Icon(kind.Substring(6)) : ProceduralTextures.RichIcon(kind);
            iconSprites[kind] = sprite;
            return sprite;
        }

        // Full-colour picture.
        public static Image RichIcon(Transform parent, string name, string kind, float size)
        {
            var image = AddOverlay(parent, name, IconSprite(kind), Color.white);
            image.preserveAspect = true;
            Pin(image.rectTransform, 0.5f, 0.5f, 0f, 0f, size, size);
            return image;
        }

        // One-colour control symbol (close, lock, back...).
        public static Image Glyph(Transform parent, string kind, Color color, float size)
        {
            var image = RichIcon(parent, "Glyph", "glyph_" + kind, size);
            image.color = color;
            return image;
        }

        // Picture on a tinted plate in the owner's accent.
        public static RectTransform IconPlate(Transform parent, string kind, Color accent, float size)
        {
            var plate = AddOverlay(parent, "Plate", Rounded(Mathf.RoundToInt(size * 0.29f)), UiTheme.Tint(accent));
            Pin(plate.rectTransform, 0f, 0.5f, 24f, 0f, size, size);
            RichIcon(plate.transform, "Icon", kind, size * 0.76f);
            return plate.rectTransform;
        }

        public static RectTransform CountBadge(Transform parent, out Text label, float size = 46f)
        {
            var ring = AddOverlay(parent, "Badge", ProceduralTextures.Circle(), UiTheme.Panel);
            Pin(ring.rectTransform, 1f, 1f, size * 0.26f, size * 0.26f, size, size);
            var disc = AddOverlay(ring.transform, "Fill", ProceduralTextures.Circle(), UiTheme.Alert);
            disc.rectTransform.offsetMin = new Vector2(4f, 4f);
            disc.rectTransform.offsetMax = new Vector2(-4f, -4f);
            label = Label(disc.transform, "Count", string.Empty, 25, UiTheme.PrimaryText, TextAnchor.MiddleCenter, true);
            Stretch(label.rectTransform);
            Fit(label);
            return ring.rectTransform;
        }

        // Rounded label sized to its text.
        public static RectTransform Pill(Transform parent, string name, string text, Color fill, Color textColor, int fontSize = 25, float height = 44f)
        {
            var pill = AddOverlay(parent, name, Rounded(Mathf.RoundToInt(height * 0.5f)), fill);
            var label = Label(pill.transform, "Text", text, fontSize, textColor, TextAnchor.MiddleCenter, true);
            Stretch(label.rectTransform);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            Pin(pill.rectTransform, 1f, 0.5f, 0f, 0f, TextWidth(label) + height * 0.8f, height);
            return pill.rectTransform;
        }

        public static Image ProgressBar(Transform parent, string name, float fraction, Color fill, float height = 20f)
        {
            var radius = Mathf.RoundToInt(height * 0.5f);
            var track = AddOverlay(parent, name, Rounded(radius), UiTheme.Track);
            var bar = AddOverlay(track.transform, "Fill", Rounded(radius), Hc ? UiTheme.Accent : fill);
            SetProgress(bar, fraction);
            return bar;
        }

        public static void SetProgress(Image bar, float fraction)
        {
            if (bar == null) return;
            var show = fraction > 0.001f;
            if (bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
            bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp(fraction, 0.05f, 1f), 1f); // never thinner than its round caps
        }

        // Domino pips: how the game counts small steps.
        public static Image[] Pips(Transform parent, int value, int count, float size, Color on, Color off, float gap = 8f)
        {
            var row = CreateRect("Pips", parent);
            Pin(row, 0f, 0.5f, 0f, 0f, count * (size + gap) - gap, size);
            var pips = new Image[count];
            for (var i = 0; i < count; i++)
            {
                pips[i] = AddOverlay(row, "Pip" + i, ProceduralTextures.Circle(), i < value ? on : off);
                Pin(pips[i].rectTransform, 0f, 0.5f, i * (size + gap), 0f, size, size);
            }

            return pips;
        }

        public static Button Switch(Transform parent, string name, bool on, Action onClick)
        {
            var track = AddOverlay(parent, name, Rounded(36), on ? (Hc ? UiTheme.Accent : UiTheme.Mint) : UiTheme.WellLip);
            track.rectTransform.sizeDelta = new Vector2(132f, 72f);
            track.raycastTarget = true;
            var knob = AddOverlay(track.transform, "Knob", ProceduralTextures.Circle(), Hc ? Color.black : Color.white);
            Pin(knob.rectTransform, on ? 1f : 0f, 0.5f, on ? -8f : 8f, 0f, 56f, 56f);
            return MakeButton(track.gameObject, track, null, 0f, onClick);
        }

        // Shrinks a one-line label instead of clipping or overflowing it.
        public static void Fit(Text label, float floor = 0.55f)
        {
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = label.fontSize * floor;
            label.enableAutoSizing = true;
        }

        // Shrinks wrapped text until it fits its box, for copy whose length we do not control.
        public static void FitBox(Text label, float floor = 0.72f)
        {
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.fontSizeMax = label.fontSize;
            label.fontSizeMin = label.fontSize * floor;
            label.enableAutoSizing = true;
            label.overflowMode = TextOverflowModes.Ellipsis;
        }

        // Row and card heights grow with the large text setting so nothing is squeezed.
        public static float Tall(float height)
        {
            return height * Mathf.Max(1f, UiTheme.Font(100) / 100f);
        }

        // Turns a surface root into a padded column that sizes itself to its content.
        public static RectTransform MakeColumn(RectTransform root, int padX, int padY, float spacing, bool selfSize = false)
        {
            for (var i = 0; i < root.childCount; i++) root.GetChild(i).gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(padX, padX, padY, padY);
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            if (selfSize) root.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return root;
        }

        public static RectTransform MakeRow(Transform parent, string name, float height, float spacing, bool equalWidths = true)
        {
            var row = CreateRect(name, parent);
            PreferredHeight(row.gameObject, height);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = equalWidths;
            layout.childControlHeight = equalWidths;
            layout.childForceExpandWidth = equalWidths;
            layout.childForceExpandHeight = equalWidths;
            return row;
        }

        // Darkens everything behind a sheet or dialog, notch included. A tap on it backs out when that is safe.
        public static void Dim(Transform parent, Action onTap)
        {
            var dim = Solid(parent, "Dim", UiTheme.Backdrop);
            Stretch(dim.rectTransform);
            dim.rectTransform.offsetMin = new Vector2(-2000f, -400f);
            dim.rectTransform.offsetMax = new Vector2(2000f, 400f);
            if (onTap == null) return;
            var button = dim.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => onTap());
        }

        // Every dialog and prompt: picture, title, message, then whatever the caller adds to the returned column.
        // anchorY 0.5 centres it over a dimmed screen; anchorY 0 parks it `lift` above the bottom with the game still live.
        public static RectTransform Dialog(Transform layer, string name, string icon, string title, string body, out RectTransform root, float anchorY = 0.5f, float lift = 0f)
        {
            root = CreateRect(name, layer);
            Stretch(root);
            if (anchorY > 0f) Dim(root, null);
            var face = Surface(root, "Panel", 52, UiTheme.Card, 0.30f);
            face.raycastTarget = true;
            var panel = (RectTransform)face.transform.parent;
            Anchor(panel, new Vector2(0f, anchorY), new Vector2(1f, anchorY), new Vector2(0.5f, anchorY));
            panel.offsetMin = new Vector2(anchorY > 0f ? 56f : 24f, 0f);
            panel.offsetMax = new Vector2(anchorY > 0f ? -56f : -24f, 0f);
            panel.anchoredPosition = new Vector2(0f, lift);
            MakeColumn(panel, 44, 40, 20f, true);
            if (!string.IsNullOrEmpty(icon))
            {
                var holder = CreateRect("Art", panel);
                PreferredHeight(holder.gameObject, 170f);
                RichIcon(holder, "Icon", icon, 170f);
            }

            Label(panel, "Title", title, UiTheme.Title, UiTheme.Text, TextAnchor.MiddleCenter, true);
            if (!string.IsNullOrEmpty(body)) Label(panel, "Body", body, UiTheme.Body, UiTheme.Muted, TextAnchor.MiddleCenter);
            UiMotion.Pop(panel, 0.92f, 0.22f, 1.4f);
            return panel;
        }

        // The full-height sheet frame: rounded panel, picture, title, close button and a scrolling list.
        public static ScrollRect Sheet(Transform layer, string name, string icon, string title, string subtitle, Action onClose, out RectTransform root, out RectTransform panel, out RectTransform content)
        {
            root = CreateRect(name, layer);
            Stretch(root);
            Dim(root, onClose);
            var face = Surface(root, "Panel", 60, UiTheme.Panel, 0.34f);
            face.raycastTarget = true;
            panel = (RectTransform)face.transform.parent;
            Stretch(panel);
            panel.offsetMin = new Vector2(0f, -300f); // runs past the bottom edge and the home indicator
            panel.offsetMax = new Vector2(0f, -72f);

            Pin(RichIcon(panel, "Icon", icon, 104f).rectTransform, 0f, 1f, 32f, -28f, 104f, 104f);
            HeaderLine(Label(panel, "Title", title, UiTheme.Display, UiTheme.Text, TextAnchor.MiddleLeft, true), -26f, 72f);
            HeaderLine(Label(panel, "Subtitle", subtitle, UiTheme.Caption, UiTheme.Muted, TextAnchor.MiddleLeft), -96f, 40f);
            var close = IconButton(panel, "Close", "close", UiTheme.ButtonDark, Color.white, onClose, 96f);
            Pin((RectTransform)close.transform, 1f, 1f, -32f, -32f, 96f, 96f);

            var area = CreateRect("ContentArea", panel);
            Stretch(area);
            area.offsetMin = new Vector2(0f, 300f);
            area.offsetMax = new Vector2(0f, -156f);
            var scroll = Scroll(area, "Scroll", out content);
            if (Hc) return scroll;
            var fade = AddOverlay(area, "TopFade", ProceduralTextures.FadeDown(), UiTheme.Panel);
            Anchor(fade.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f));
            fade.rectTransform.offsetMin = new Vector2(0f, -22f);
            fade.rectTransform.offsetMax = Vector2.zero;
            return scroll;
        }

        private static void HeaderLine(Text label, float top, float height)
        {
            Anchor(label.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            label.rectTransform.offsetMin = new Vector2(156f, top - height);
            label.rectTransform.offsetMax = new Vector2(-150f, top);
            Fit(label);
        }

        public static float TextWidth(Text label)
        {
            return label.GetPreferredValues(label.text, 10000f, 1000f).x;
        }

        public static Text Label(Transform parent, string name, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, bool bold = false, bool shadow = false)
        {
            var rect = CreateRect(name, parent);
            var label = rect.gameObject.AddComponent<Text>();
            var font = UiFonts.ForLabel(fontSize, bold);
            label.font = UiFonts.Tmp(font);
            label.fontSize = UiTheme.Font(fontSize);
            label.color = color;
            label.alignment = UiFonts.Align(anchor);
            label.richText = false; // game strings contain "<=" and are never markup
            label.text = text ?? string.Empty;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            if (shadow) label.SetShadow(true, false); // only for text drawn straight over the 3D world

            return label;
        }

        // Tile button: a coloured face over a darker lip; pressing pushes the face down onto it.
        public static Button Button(Transform parent, string name, string label, Color background, Color textColor, Action onClick, int fontSize = 32, bool primary = false)
        {
            var depth = primary ? 12f : 8f;
            var radius = primary ? 40 : 30;
            var face = Surface(parent, name, radius, background, background == UiTheme.Well ? 0f : 0.14f, depth);
            face.raycastTarget = true;
            if (!Hc && background != UiTheme.Well && background != UiTheme.ButtonDark && background != UiTheme.Card && background != Color.white) AddOverlay(face.transform, "Light", ProceduralTextures.RoundedHighlight(radius), new Color(1f, 1f, 1f, 0.11f));
            var text = Label(face.transform, "Label", label, fontSize, textColor, TextAnchor.MiddleCenter, true);
            Stretch(text.rectTransform);
            text.rectTransform.offsetMin = new Vector2(18f, 2f);
            text.rectTransform.offsetMax = new Vector2(-18f, -2f);
            Fit(text);
            return MakeButton(face.transform.parent.gameObject, face, face.rectTransform, depth, onClick);
        }

        public static Button ButtonPrimary(Transform parent, string name, string label, Action onClick, int fontSize = 36)
        {
            return Button(parent, name, label, UiTheme.ButtonPrimary, UiTheme.PrimaryText, onClick, fontSize, true);
        }

        // The button that starts a topple is a golden domino lying on its side: a line and three pips at each end.
        public static Button ButtonGo(Transform parent, string name, string label, Action onClick, int fontSize, float end = 148f)
        {
            var button = Button(parent, name, label, UiTheme.ButtonGo, UiTheme.AccentText, onClick, fontSize, true);
            if (Hc) return button;
            var face = button.targetGraphic.transform;
            var ink = new Color(UiTheme.Ink.r, UiTheme.Ink.g, UiTheme.Ink.b, 1f);
            for (var side = 0; side < 2; side++)
            {
                var sign = side == 0 ? 1f : -1f;
                var line = AddOverlay(face, "Line" + side, Rounded(3), new Color(ink.r, ink.g, ink.b, 0.28f));
                Pin(line.rectTransform, side, 0.5f, sign * end, 0f, 6f, 92f);
                for (var k = -1; k <= 1; k++)
                {
                    var pip = AddOverlay(face, "Pip" + side + k, ProceduralTextures.Circle(), ink);
                    Pin(pip.rectTransform, side, 0.5f, sign * (end * 0.5f - 10f + k * 32f), sign * k * 32f, 26f, 26f);
                }
            }

            var text = button.GetComponentInChildren<Text>().rectTransform;
            text.offsetMin = new Vector2(end + 18f, 2f);
            text.offsetMax = new Vector2(-end - 18f, -2f);
            return button;
        }

        public static Button ButtonDark(Transform parent, string name, string label, Action onClick, int fontSize = 32)
        {
            return Button(parent, name, label, UiTheme.ButtonDark, Color.white, onClick, fontSize);
        }

        public static Button ButtonQuiet(Transform parent, string name, string label, Action onClick, int fontSize = 32)
        {
            return Button(parent, name, label, UiTheme.ButtonQuiet, UiTheme.QuietText, onClick, fontSize);
        }

        // Picture before the label, the pair centred together. Call after the final label is set.
        public static Image AddButtonIcon(Button button, string kind, float size)
        {
            var label = button.GetComponentInChildren<Text>();
            var icon = RichIcon(label.transform.parent, "Icon", kind, size);
            var width = string.IsNullOrEmpty(label.text) ? 0f : TextWidth(label);
            icon.rectTransform.anchoredPosition = new Vector2(width > 0f ? -(width + 10f) * 0.5f : 0f, 0f);
            label.rectTransform.offsetMin = new Vector2(18f + size + 10f, 2f);
            return icon;
        }

        // Square tile holding one glyph.
        public static Button IconButton(Transform parent, string name, string glyph, Color fill, Color glyphColor, Action onClick, float size = 92f)
        {
            var face = Surface(parent, name, Mathf.RoundToInt(size * 0.31f), fill, 0.14f, 7f);
            face.raycastTarget = true;
            Glyph(face.transform, glyph, glyphColor, size * 0.46f);
            var root = face.transform.parent.gameObject;
            ((RectTransform)root.transform).sizeDelta = new Vector2(size, size);
            return MakeButton(root, face, face.rectTransform, 7f, onClick);
        }

        public static Button MakeButton(GameObject root, Image target, RectTransform face, float depth, Action onClick)
        {
            target.raycastTarget = true;
            target.raycastPadding = new Vector4(-12f, -12f, -12f, -12f); // a finger is wider than the drawn button
            var button = root.AddComponent<Button>();
            button.targetGraphic = target;
            button.colors = PressColors();
            root.AddComponent<UiButtonPress>().Configure((RectTransform)root.transform, face, depth);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        private static ColorBlock PressColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(0.96f, 0.96f, 0.98f, 1f);
            colors.pressedColor = new Color(0.90f, 0.90f, 0.92f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = Color.white;
            colors.fadeDuration = 0.08f;
            colors.colorMultiplier = 1f;
            return colors;
        }

        public static void SetButtonLabel(Button button, string text)
        {
            if (button == null) return;
            var label = button.GetComponentInChildren<Text>();
            SetText(label, text);
        }

        private static UiButtonFill StyleOf(Button button)
        {
            var style = button.GetComponent<UiButtonFill>();
            if (style != null) return style;
            style = button.gameObject.AddComponent<UiButtonFill>();
            style.Capture(button.targetGraphic as Image, button.GetComponentInChildren<Text>());
            return style;
        }

        public static void SetButtonColors(Button button, Color fill, Color text)
        {
            if (button != null) StyleOf(button).Recolor(fill, text);
        }

        public static void SetButtonInteractable(Button button, bool interactable)
        {
            if (button == null) return;
            var style = StyleOf(button);
            if (button.interactable == interactable && style.Applied == interactable) return;
            button.interactable = interactable;
            style.Apply(interactable);
        }

        public static void SetText(Text label, string text)
        {
            if (label != null && label.text != text) label.text = text ?? string.Empty;
        }

        public static ScrollRect Scroll(Transform parent, string name, out RectTransform content, float spacing = 20f)
        {
            var viewportImage = Panel(parent, name, new Color(1f, 1f, 1f, 0f), 24);
            viewportImage.rectTransform.anchorMin = new Vector2(0f, 0f);
            viewportImage.rectTransform.anchorMax = new Vector2(1f, 1f);
            viewportImage.rectTransform.offsetMin = new Vector2(0f, 0f);
            viewportImage.rectTransform.offsetMax = new Vector2(0f, 0f);
            viewportImage.gameObject.AddComponent<RectMask2D>();
            content = CreateRect("Content", viewportImage.transform);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 10f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.padding = new RectOffset(28, 28, 14, 60);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewportImage.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewportImage.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.08f;
            scroll.scrollSensitivity = 40f;
            return scroll;
        }

        public static LayoutElement PreferredHeight(GameObject go, float minHeight)
        {
            var element = go.GetComponent<LayoutElement>();
            if (element == null) element = go.AddComponent<LayoutElement>();
            element.minHeight = minHeight;
            element.preferredHeight = minHeight;
            return element;
        }
    }

    // Keeps a button's own colours so it can go to the shared disabled look and back.
    public sealed class UiButtonFill : MonoBehaviour
    {
        private Image fill;
        private Image lip;
        private Image sheen;
        private Text label;
        private Color baseFill = Color.white;
        private Color baseLabel = Color.white;
        private bool captured;
        private bool enabledLook = true;
        public bool Applied => enabledLook;

        public void Capture(Image image, Text text)
        {
            if (captured) return;
            fill = image;
            label = text;
            var lipTransform = transform.Find("Lip");
            if (lipTransform != null) lip = lipTransform.GetComponent<Image>();
            if (fill != null)
            {
                baseFill = fill.color;
                var lightTransform = fill.transform.Find("Light");
                if (lightTransform != null) sheen = lightTransform.GetComponent<Image>();
            }

            if (label != null) baseLabel = label.color;
            captured = true;
        }

        public void Recolor(Color fillColor, Color labelColor)
        {
            if (captured && fillColor == baseFill && labelColor == baseLabel) return;
            baseFill = fillColor;
            baseLabel = labelColor;
            Apply(enabledLook);
        }

        public void Apply(bool interactable)
        {
            enabledLook = interactable;
            if (fill != null) fill.color = interactable ? baseFill : UiTheme.Disabled;
            if (lip != null && !AccessibilitySettings.HighContrast) lip.color = interactable ? UiTheme.Lip(baseFill) : UiTheme.Inset;
            if (sheen != null) sheen.enabled = interactable; // a dead button has no shine
            if (label != null) label.color = interactable ? baseLabel : UiTheme.DisabledText;
        }
    }

    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private const float MaxAspect = 0.75f;
        private RectTransform target;
        private RectTransform canvasRect;
        private Rect lastSafeArea;

        public void Configure(RectTransform safeRoot, RectTransform canvas)
        {
            target = safeRoot;
            canvasRect = canvas;
            Apply();
        }

        private void Update()
        {
            if (Screen.safeArea != lastSafeArea) Apply();
        }

        private void Apply()
        {
            if (target == null || canvasRect == null) return;
            lastSafeArea = Screen.safeArea;
            var width = Screen.width;
            var height = Screen.height;
            if (width <= 0 || height <= 0) return;
            var anchorMin = new Vector2(lastSafeArea.xMin / width, lastSafeArea.yMin / height);
            var anchorMax = new Vector2(lastSafeArea.xMax / width, lastSafeArea.yMax / height);
            // Landscape and fullscreen PC windows: the portrait UI stays a centred tablet-shaped column over the full-width world.
            var wide = width > height * MaxAspect;
            var scaler = canvasRect.GetComponent<CanvasScaler>();
            scaler.referenceResolution = wide ? new Vector2(UiTheme.RefResolution.x, 1663f) : UiTheme.RefResolution; // 1663 = canvas height at MaxAspect
            scaler.matchWidthOrHeight = wide ? 1f : 0.5f;
            if (wide)
            {
                var half = height * MaxAspect * 0.5f / width;
                anchorMin.x = Mathf.Max(anchorMin.x, 0.5f - half);
                anchorMax.x = Mathf.Min(anchorMax.x, 0.5f + half);
            }
            target.anchorMin = anchorMin;
            target.anchorMax = anchorMax;
            target.offsetMin = Vector2.zero;
            target.offsetMax = Vector2.zero;
        }
    }

    // Press 0.95 -> release overshoot 1.03 -> settle. Disabled buttons and reduced motion do not animate.
    public sealed class UiButtonPress : MonoBehaviour
    {
        private RectTransform rect;
        private Button button;
        private float scale = 1f;
        private bool pressing;
        private float releaseAt = -10f;
        private RectTransform face; // the tile face that sinks onto its lip
        private float depth;

        public void Configure(RectTransform target, RectTransform tileFace = null, float lipDepth = 0f)
        {
            rect = target;
            face = tileFace;
            depth = lipDepth;
        }

        private void Sink(bool down)
        {
            if (face == null || depth <= 0f || AccessibilitySettings.HighContrast) return;
            var y = down ? 2f : depth;
            if (face.offsetMin.y == y) return;
            face.offsetMax = new Vector2(0f, y - depth);
            face.offsetMin = new Vector2(0f, y);
        }

        private void OnDisable()
        {
            if (rect != null) rect.localScale = Vector3.one;
            scale = 1f;
            pressing = false;
            Sink(false);
        }

        private void Update()
        {
            if (rect == null) return;
            if (button == null) button = GetComponent<Button>();
            if (AccessibilitySettings.ReducedMotion)
            {
                if (scale != 1f) { scale = 1f; rect.localScale = Vector3.one; }
                return;
            }

            var dt = Time.unscaledDeltaTime;
            var interactable = button == null || button.interactable;
            var hovered = interactable && Input.GetMouseButton(0) && RectTransformUtility.RectangleContainsScreenPoint(rect, Input.mousePosition, null);
            Sink(hovered);
            if (hovered)
            {
                if (!pressing) pressing = true;
                scale = Mathf.Lerp(scale, 0.97f, dt * 26f);
            }
            else
            {
                if (pressing)
                {
                    pressing = false;
                    releaseAt = Time.unscaledTime;
                }

                var age = Time.unscaledTime - releaseAt;
                if (age >= 0f && age < 0.18f)
                {
                    var k = age / 0.18f;
                    var overshoot = 1f + 0.03f * Mathf.Sin(k * Mathf.PI);
                    scale = Mathf.Lerp(scale, overshoot, dt * 30f);
                }
                else
                {
                    scale = Mathf.Lerp(scale, 1f, dt * 18f);
                    if (Mathf.Abs(scale - 1f) < 0.002f) scale = 1f;
                }
            }

            rect.localScale = new Vector3(scale, scale, 1f);
        }
    }

    // Sheet open: slide up + fade + row cascade (24 ms stagger).
    public sealed class UiSheetAnimator : MonoBehaviour
    {
        private RectTransform rect;
        private CanvasGroup group;
        private float elapsed;
        private float startY;
        private float targetY;
        private float duration;
        private readonly List<CanvasGroup> rows = new List<CanvasGroup>();

        public void Begin(float slideFrom)
        {
            rect = GetComponent<RectTransform>();
            group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            targetY = rect != null ? rect.anchoredPosition.y : 0f;
            startY = targetY - Mathf.Abs(slideFrom);
            elapsed = 0f;
            duration = UiStyle.DurationSlide;
            rows.Clear();
            if (AccessibilitySettings.ReducedMotion)
            {
                group.alpha = 1f;
                if (rect != null) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, targetY);
                enabled = false;
                return;
            }

            CollectRows(transform);
            for (var i = 0; i < rows.Count; i++) rows[i].alpha = 0f;
            group.alpha = 0f;
            if (rect != null) rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, startY);
        }

        private void CollectRows(Transform root)
        {
            // Rows live under the sheet's scroll content; find it by name.
            var content = FindDeep(root, "Content");
            if (content == null) return;
            for (var i = 0; i < content.childCount && i < 12; i++) // about one screen; anything further is simply there
            {
                var child = content.GetChild(i);
                var cg = child.GetComponent<CanvasGroup>();
                if (cg == null) cg = child.gameObject.AddComponent<CanvasGroup>();
                rows.Add(cg);
            }
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            for (var i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name == name) return c;
                var found = FindDeep(c, name);
                if (found != null) return found;
            }

            return null;
        }

        private void Update()
        {
            if (rect == null || group == null) return;
            elapsed += Time.unscaledDeltaTime;
            var k = Mathf.Clamp01(elapsed / duration);
            group.alpha = Mathf.Clamp01(k * 2.2f);
            var eased = UiStyle.EaseOutCubic(k);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, Mathf.LerpUnclamped(startY, targetY, eased));
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i].alpha = Mathf.Clamp01((elapsed - i * 0.018f) / 0.12f);
            }

            if (k >= 1f) enabled = false;
        }
    }
}
