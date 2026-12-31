using System;
using System.Collections.Generic;
using DominoRush.Core.Accessibility;
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;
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
            display = Resources.Load<Font>("Fonts/LilitaOne-Regular");
            body = Resources.Load<Font>("Fonts/Sniglet-Regular"); // ExtraBold clogs at body sizes on phones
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
                material.SetColor("_UnderlayColor", new Color(0.10f, 0.05f, 0.14f, 0.7f));
                material.SetFloat("_UnderlayOffsetX", 0f);
                material.SetFloat("_UnderlayOffsetY", -0.5f);
                material.SetFloat("_UnderlayDilate", 0.15f);
                material.SetFloat("_UnderlaySoftness", 0.12f);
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

    public enum PanelStyle { Parchment, Velvet, Gold }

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

        public static void AddShadow(Image image, float alpha = 0.32f, float y = -5f)
        {
            if (image == null) return;
            var shadow = image.gameObject.GetComponent<Shadow>();
            if (shadow == null) shadow = image.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.08f, 0.04f, 0.16f, alpha);
            shadow.effectDistance = new Vector2(0f, y);
            shadow.useGraphicAlpha = true;
        }

        public static Image AddOverlay(Transform parent, string name, Sprite sprite, Color color)
        {
            var rect = CreateRect(name, parent);
            Stretch(rect);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Image Panel(Transform parent, string name, Color color, int radius = 28)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = ProceduralTextures.RoundedRect(radius);
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = true;
            return image;
        }

        // Semantic skin-first panel. Returns the root Image (use its transform as the container).
        public static Image SkinPanel(Transform parent, string name, PanelStyle style, bool raycast = true)
        {
            var spriteName = style == PanelStyle.Velvet ? "panel_velvet" : style == PanelStyle.Gold ? "panel_gold" : "panel_parchment";
            var sprite = UiSkin.Get(spriteName);
            if (sprite != null && !AccessibilitySettings.HighContrast)
            {
                var rect = CreateRect(name, parent);
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = sprite;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
                image.raycastTarget = raycast;
                AddShadow(image, 0.40f, -10f);
                return image;
            }

            var fill = style == PanelStyle.Velvet
                ? GlassPanel(parent, name, 36, null, null)
                : FramedPanel(parent, name, style == PanelStyle.Gold ? UiTheme.PanelAlt : UiTheme.Panel, UiTheme.PanelFrame, 34, 4);
            return (Image)fill.transform.parent.GetComponent<Image>();
        }

        public static Image FramedPanel(Transform parent, string name, Color fill, Color frame, int radius = 30, int border = 6)
        {
            var hc = AccessibilitySettings.HighContrast;
            if (!hc && UiSkin.Has("panel_parchment"))
            {
                var skinRoot = SkinPanel(parent, name, PanelStyle.Parchment);
                skinRoot.name = name;
                var skinFillRect = CreateRect("Fill", skinRoot.transform);
                Stretch(skinFillRect);
                var skinInner = skinFillRect.gameObject.AddComponent<Image>();
                skinInner.sprite = ProceduralTextures.RoundedRect(radius);
                skinInner.type = Image.Type.Sliced;
                skinInner.color = new Color(1f, 1f, 1f, 0.001f);
                skinInner.raycastTarget = false;
                return skinInner;
            }

            var outlineColor = hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x2A, 0x14, 0x30, 0xFF);
            var outer = Panel(parent, name, outlineColor, radius);
            AddShadow(outer, 0.44f, -8f);
            var outlineW = hc ? 3f : 4f;
            var frameW = hc ? 3f : Mathf.Clamp(4f + border, 6f, 10f);
            var frameRadius = Mathf.Max(4, radius - (int)outlineW);
            var frameRect = CreateRect("Frame", outer.transform);
            Stretch(frameRect);
            frameRect.offsetMin = new Vector2(outlineW, outlineW);
            frameRect.offsetMax = new Vector2(-outlineW, -outlineW);
            var frameImage = frameRect.gameObject.AddComponent<Image>();
            frameImage.sprite = ProceduralTextures.RoundedRect(frameRadius);
            frameImage.type = Image.Type.Sliced;
            frameImage.color = frame;
            frameImage.raycastTarget = false;
            if (!hc)
            {
                AddOverlay(frameRect, "FrameShade", ProceduralTextures.RoundedShade(frameRadius), new Color(0.28f, 0.14f, 0.02f, 0.40f));
                AddOverlay(frameRect, "FrameHi", ProceduralTextures.RoundedHighlight(frameRadius), new Color(1f, 1f, 1f, 0.46f));
            }

            var inset = outlineW + frameW;
            var innerRadius = Mathf.Max(4, radius - (int)inset);
            var fillRect2 = CreateRect("Fill", outer.transform);
            Stretch(fillRect2);
            fillRect2.offsetMin = new Vector2(inset, inset);
            fillRect2.offsetMax = new Vector2(-inset, -inset);
            var inner2 = fillRect2.gameObject.AddComponent<Image>();
            inner2.sprite = ProceduralTextures.RoundedRect(innerRadius);
            inner2.type = Image.Type.Sliced;
            inner2.color = fill;
            inner2.raycastTarget = false;
            if (!hc)
            {
                AddOverlay(fillRect2, "InnerShade", ProceduralTextures.InnerShadow(innerRadius), new Color(0.30f, 0.17f, 0.06f, 0.22f));
                AddOverlay(fillRect2, "InnerHi", ProceduralTextures.RoundedHighlight(innerRadius), new Color(1f, 1f, 1f, 0.22f));
            }

            return inner2;
        }

        public static Image GlassPanel(Transform parent, string name, int radius, Color? tint = null, Color? stroke = null)
        {
            var hc = AccessibilitySettings.HighContrast;
            if (!hc && UiSkin.Has("panel_velvet"))
            {
                var vSkinRoot = SkinPanel(parent, name, PanelStyle.Velvet);
                vSkinRoot.name = name;
                var vSkinFillRect = CreateRect("Fill", vSkinRoot.transform);
                Stretch(vSkinFillRect);
                var vSkinInner = vSkinFillRect.gameObject.AddComponent<Image>();
                vSkinInner.sprite = ProceduralTextures.RoundedRect(radius);
                vSkinInner.type = Image.Type.Sliced;
                vSkinInner.color = new Color(1f, 1f, 1f, 0.001f);
                vSkinInner.raycastTarget = false;
                return vSkinInner;
            }

            var outlineColor = hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x19, 0x0B, 0x36, 0xFF);
            var outer = Panel(parent, name, outlineColor, radius);
            AddShadow(outer, 0.44f, -6f);
            var rimRect = CreateRect("Rim", outer.transform);
            Stretch(rimRect);
            rimRect.offsetMin = new Vector2(3f, 3f);
            rimRect.offsetMax = new Vector2(-3f, -3f);
            var rim = rimRect.gameObject.AddComponent<Image>();
            rim.sprite = ProceduralTextures.RoundedRect(Mathf.Max(4, radius - 3));
            rim.type = Image.Type.Sliced;
            rim.color = stroke ?? UiTheme.GlassStroke;
            rim.raycastTarget = false;
            var fillRect = CreateRect("Fill", outer.transform);
            Stretch(fillRect);
            fillRect.offsetMin = new Vector2(6f, 6f);
            fillRect.offsetMax = new Vector2(-6f, -6f);
            var innerRadius = Mathf.Max(4, radius - 6);
            var inner = fillRect.gameObject.AddComponent<Image>();
            inner.sprite = ProceduralTextures.RoundedRect(innerRadius);
            inner.type = Image.Type.Sliced;
            inner.color = tint ?? UiTheme.Glass;
            inner.raycastTarget = false;
            AddOverlay(fillRect, "Shade", ProceduralTextures.RoundedShade(innerRadius), new Color(0f, 0f, 0f, hc ? 0f : 0.32f));
            AddOverlay(fillRect, "Gloss", ProceduralTextures.GlossArc(innerRadius), new Color(1f, 1f, 1f, hc ? 0f : 0.14f));
            return inner;
        }

        public static Image Card(Transform parent, string name, int radius = 24, Color? fill = null, Color? border = null)
        {
            var hc = AccessibilitySettings.HighContrast;
            if (!hc && !UiTheme.OnDark && UiSkin.Has("card") && (fill == null || (Mathf.Abs(fill.Value.r - UiTheme.Card.r) < 0.02f && Mathf.Abs(fill.Value.g - UiTheme.Card.g) < 0.02f && Mathf.Abs(fill.Value.b - UiTheme.Card.b) < 0.02f))) // red alone also matched orange and gold fills
            {
                var cardSkinRoot = CreateRect(name, parent);
                var cardSkinRootImage = cardSkinRoot.gameObject.AddComponent<Image>();
                cardSkinRootImage.sprite = UiSkin.Get("card");
                cardSkinRootImage.type = Image.Type.Sliced;
                cardSkinRootImage.color = Color.white;
                cardSkinRootImage.raycastTarget = false;
                AddShadow(cardSkinRootImage, 0.26f, -6f);
                var cardSkinFillRect = CreateRect("Fill", cardSkinRoot);
                Stretch(cardSkinFillRect);
                var cardSkinInner = cardSkinFillRect.gameObject.AddComponent<Image>();
                cardSkinInner.sprite = ProceduralTextures.RoundedRect(radius);
                cardSkinInner.type = Image.Type.Sliced;
                cardSkinInner.color = new Color(1f, 1f, 1f, 0.001f);
                cardSkinInner.raycastTarget = false;
                return cardSkinInner;
            }

            var outer = Panel(parent, name, border ?? UiTheme.CardBorder, radius);
            AddShadow(outer, 0.26f, -4f);
            var innerRadius = Mathf.Max(4, radius - 2);
            var fillRect = CreateRect("Fill", outer.transform);
            Stretch(fillRect);
            var rim = UiTheme.OnDark && !hc ? 4f : 2f; // a readable gold rim on the blue menu cards
            fillRect.offsetMin = new Vector2(rim, rim);
            fillRect.offsetMax = new Vector2(-rim, -rim);
            var inner = fillRect.gameObject.AddComponent<Image>();
            inner.sprite = ProceduralTextures.RoundedRect(innerRadius);
            inner.type = Image.Type.Sliced;
            inner.color = fill ?? UiTheme.Card;
            inner.raycastTarget = false;
            if (!hc)
            {
                AddOverlay(fillRect, "Hi", ProceduralTextures.RoundedHighlight(innerRadius), new Color(1f, 1f, 1f, 0.38f));
                AddOverlay(fillRect, "Shade", ProceduralTextures.RoundedShade(innerRadius), new Color(0.35f, 0.22f, 0.06f, 0.10f));
            }

            return inner;
        }

        public static Image Card(Transform parent, string name, string state)
        {
            if (!AccessibilitySettings.HighContrast && UiSkin.Has("card_" + state))
            {
                var rootRect = CreateRect(name, parent);
                var rootImage = rootRect.gameObject.AddComponent<Image>();
                rootImage.sprite = UiSkin.Get("card_" + state);
                rootImage.type = Image.Type.Sliced;
                rootImage.color = Color.white;
                rootImage.raycastTarget = false;
                if (state == "selected" || state == "highlight") AddShadow(rootImage, 0.34f, -7f);
                else AddShadow(rootImage, 0.24f, -5f);
                var fillRect = CreateRect("Fill", rootRect);
                Stretch(fillRect);
                var inner = fillRect.gameObject.AddComponent<Image>();
                inner.sprite = ProceduralTextures.RoundedRect(24);
                inner.type = Image.Type.Sliced;
                inner.color = new Color(1f, 1f, 1f, 0.001f);
                inner.raycastTarget = false;
                return inner;
            }

            if (state == "highlight") return Card(parent, name, 24, UiTheme.Card, UiTheme.Gold);
            if (state == "selected") return Card(parent, name, 24, UiTheme.CreamV3, UiTheme.Gold);
            if (state == "locked") return Card(parent, name, 24, new Color(0.86f, 0.82f, 0.88f, 1f), new Color(0.62f, 0.56f, 0.70f, 1f));
            return Card(parent, name);
        }

        public static Image CandyPanel(Transform parent, string name, Color color, int radius = 22)
        {
            var hc = AccessibilitySettings.HighContrast;
            var outer = Panel(parent, name, hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x2A, 0x14, 0x30, 0xFF), radius);
            AddShadow(outer, 0.40f, -6f);
            var innerRadius = Mathf.Max(4, radius - 4);
            var fillRect = CreateRect("Fill", outer.transform);
            Stretch(fillRect);
            fillRect.offsetMin = new Vector2(4f, 4f);
            fillRect.offsetMax = new Vector2(-4f, -4f);
            var fill = fillRect.gameObject.AddComponent<Image>();
            fill.sprite = ProceduralTextures.RoundedRect(innerRadius);
            fill.type = Image.Type.Sliced;
            fill.color = color;
            fill.raycastTarget = false;
            AddOverlay(fillRect, "Shade", ProceduralTextures.RoundedShade(innerRadius), new Color(0f, 0f, 0f, hc ? 0f : 0.30f));
            AddOverlay(fillRect, "Gloss", ProceduralTextures.GlossArc(innerRadius), new Color(1f, 1f, 1f, hc ? 0f : 0.28f));
            AddOverlay(fillRect, "Bevel", ProceduralTextures.RoundedRectStroked(innerRadius, 2), new Color(1f, 1f, 1f, 0.18f));
            return outer;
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
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = ProceduralTextures.RadialGlow();
            image.type = Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Image Icon(Transform parent, string name, string kind, Color color, float size)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            var baked = UiSkin.Get("icon_" + kind);
            if (baked != null)
            {
                image.sprite = baked;
                image.color = AccessibilitySettings.HighContrast ? color : Color.white;
            }
            else
            {
                image.sprite = ProceduralTextures.Icon(kind);
                image.color = color;
            }

            image.raycastTarget = false;
            rect.sizeDelta = new Vector2(size, size);
            return image;
        }

        public static Image RichIcon(Transform parent, string name, string kind, float size)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = ProceduralTextures.RichIcon(kind);
            image.type = Image.Type.Simple;
            image.color = Color.white;
            image.raycastTarget = false;
            rect.sizeDelta = new Vector2(size, size);
            return image;
        }

        public static Image Badge(Transform parent, string name, string iconKind, Color fill, Color iconColor, float size, Color? frame = null)
        {
            var hc = AccessibilitySettings.HighContrast;
            var rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(size, size);
            var outer = rect.gameObject.AddComponent<Image>();
            outer.sprite = ProceduralTextures.Circle();
            outer.color = hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x2A, 0x14, 0x30, 0xFF);
            outer.raycastTarget = false;
            AddShadow(outer, 0.36f, -Mathf.Max(2f, size * 0.06f));
            var ringRect = CreateRect("Ring", rect);
            Stretch(ringRect);
            var ringInset = Mathf.Max(2f, size * 0.045f);
            ringRect.offsetMin = new Vector2(ringInset, ringInset);
            ringRect.offsetMax = new Vector2(-ringInset, -ringInset);
            var ring = ringRect.gameObject.AddComponent<Image>();
            ring.sprite = ProceduralTextures.Circle();
            ring.color = frame ?? new Color(fill.r * 0.72f, fill.g * 0.72f, fill.b * 0.72f, 1f);
            ring.raycastTarget = false;
            var innerRect = CreateRect("Fill", rect);
            Stretch(innerRect);
            var inset = Mathf.Max(3.5f, size * 0.1f);
            innerRect.offsetMin = new Vector2(inset, inset);
            innerRect.offsetMax = new Vector2(-inset, -inset);
            var inner = innerRect.gameObject.AddComponent<Image>();
            inner.sprite = ProceduralTextures.Circle();
            inner.color = fill;
            inner.raycastTarget = false;
            var glossRect = CreateRect("Gloss", innerRect);
            Stretch(glossRect);
            var gloss = glossRect.gameObject.AddComponent<Image>();
            gloss.sprite = ProceduralTextures.CircleGloss();
            gloss.color = new Color(1f, 1f, 1f, hc ? 0f : 0.85f);
            gloss.raycastTarget = false;
            if (!string.IsNullOrEmpty(iconKind))
            {
                var icon = Icon(innerRect, "Icon", iconKind, iconColor, size * 0.56f);
                Anchor(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                icon.rectTransform.anchoredPosition = new Vector2(0f, -size * 0.015f);
                var shadow = icon.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.10f, 0.05f, 0.02f, 0.45f);
                shadow.effectDistance = new Vector2(0f, -Mathf.Max(1.5f, size * 0.035f));
                shadow.useGraphicAlpha = true;
            }

            return outer;
        }

        public static Image Medallion(Transform parent, string name, string iconKind, Color ramp, float size)
        {
            var baked = UiSkin.Get(AccessibilitySettings.HighContrast ? null : "medallion_gold");
            if (baked != null)
            {
                var rect = CreateRect(name, parent);
                rect.sizeDelta = new Vector2(size, size);
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = baked;
                image.type = Image.Type.Simple;
                image.color = Color.white;
                image.raycastTarget = false;
                AddShadow(image, 0.36f, -Mathf.Max(2f, size * 0.06f));
                if (!string.IsNullOrEmpty(iconKind))
                {
                    var icon = Icon(rect, "Icon", iconKind, Color.white, size * 0.54f);
                    Anchor(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                    icon.rectTransform.anchoredPosition = new Vector2(0f, 0f);
                }

                return image;
            }

            return Badge(parent, name, iconKind, ramp, Color.white, size, UiTheme.Gold);
        }

        public static Image Ribbon(Transform parent, string name, string text, string spriteName, int fontSize, Color textColor)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            var baked = UiSkin.Get(AccessibilitySettings.HighContrast ? null : spriteName);
            if (baked != null)
            {
                image.sprite = baked;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
                image.raycastTarget = false;
                AddShadow(image, 0.32f, -5f);
            }
            else
            {
                image.sprite = ProceduralTextures.RoundedRect(20);
                image.type = Image.Type.Sliced;
                image.color = UiTheme.Gold;
                image.raycastTarget = false;
            }

            var label = Label(rect, "Text", text, fontSize, textColor, TextAnchor.MiddleCenter, true, true);
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(40f, 4f);
            label.rectTransform.offsetMax = new Vector2(-40f, -4f);
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return image;
        }

        public static Image SpeechBubble(Transform parent, string name)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            var baked = UiSkin.Get("speech");
            if (baked != null)
            {
                image.sprite = baked;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
                AddShadow(image, 0.34f, -8f);
            }
            else
            {
                image.sprite = ProceduralTextures.RoundedRect(30);
                image.type = Image.Type.Sliced;
                image.color = UiTheme.Cream;
                AddShadow(image, 0.34f, -8f);
            }

            image.raycastTarget = false;
            return image;
        }

        public static Image ToastBar(Transform parent, string name)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            var baked = UiSkin.Get(AccessibilitySettings.HighContrast ? null : "toast");
            if (baked != null)
            {
                image.sprite = baked;
                image.type = Image.Type.Sliced;
                image.color = Color.white;
            }
            else
            {
                image.sprite = ProceduralTextures.RoundedRect(28);
                image.type = Image.Type.Sliced;
                image.color = UiTheme.VelvetV3;
            }

            image.raycastTarget = false;
            return image;
        }

        public static Image ProgressBar(Transform parent, string name, float fraction, Color fill)
        {
            var hc = AccessibilitySettings.HighContrast;
            var back = Panel(parent, name + "Back", hc ? new Color(0.25f, 0.25f, 0.25f, 1f) : new Color(0.26f, 0.16f, 0.30f, 0.20f), 8);
            back.raycastTarget = false;
            var clamped = Mathf.Clamp01(fraction);
            var fillImage = Panel(back.transform, name + "Fill", fill, 8);
            Anchor(fillImage.rectTransform, new Vector2(0f, 0f), new Vector2(Mathf.Max(0.02f, clamped), 1f), new Vector2(0f, 0.5f));
            fillImage.rectTransform.offsetMin = new Vector2(2f, 2f);
            fillImage.rectTransform.offsetMax = new Vector2(-2f, -2f);
            fillImage.raycastTarget = false;
            var gloss = AddOverlay(fillImage.transform, "Gloss", ProceduralTextures.RoundedHighlight(8), new Color(1f, 1f, 1f, hc ? 0f : 0.35f));
            gloss.rectTransform.offsetMin = new Vector2(2f, 2f);
            gloss.rectTransform.offsetMax = new Vector2(-2f, -2f);
            return fillImage;
        }

        public static Image ProgressRing(Transform parent, string name, float fraction, float size, Color fill)
        {
            var rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(size, size);
            var back = rect.gameObject.AddComponent<Image>();
            back.sprite = ProceduralTextures.Ring();
            back.color = AccessibilitySettings.HighContrast ? new Color(0.3f, 0.3f, 0.3f, 1f) : new Color(0.26f, 0.16f, 0.30f, 0.22f);
            back.raycastTarget = false;
            var ringRect = CreateRect("Fill", rect);
            Stretch(ringRect);
            var ring = ringRect.gameObject.AddComponent<Image>();
            ring.sprite = ProceduralTextures.Ring();
            ring.color = fill;
            ring.raycastTarget = false;
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            ring.fillAmount = Mathf.Clamp01(fraction);
            return ring;
        }

        public static Button Switch(Transform parent, string name, bool on, Action onClick)
        {
            var rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(132f, 72f);
            var image = rect.gameObject.AddComponent<Image>();
            var baked = UiSkin.Get(AccessibilitySettings.HighContrast ? null : (on ? "switch_on" : "switch_off"));
            image.sprite = baked != null ? baked : ProceduralTextures.RoundedRect(30);
            image.type = Image.Type.Sliced;
            image.color = baked != null ? Color.white : (on ? UiTheme.Green : UiTheme.Disabled);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = PressColors();
            var press = rect.gameObject.AddComponent<UiButtonPress>();
            press.Configure(rect);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        public static Button IconMedallionButton(Transform parent, string name, string iconKind, Color fill, Action onClick, float size = 108f)
        {
            var button = CircleButton(parent, name, fill, AccessibilitySettings.HighContrast ? UiTheme.PanelFrame : UiTheme.Gold, onClick);
            var rect = button.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(size, size);
            var icon = Icon(button.transform, "Icon", iconKind, Color.white, size * 0.62f);
            Anchor(icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            icon.rectTransform.anchoredPosition = Vector2.zero;
            return button;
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
            if (shadow && color.grayscale > 0.55f)
            {
                label.SetShadow(true, !AccessibilitySettings.HighContrast && UiFonts.IsDisplay(font));
            }

            return label;
        }

        public static Text TitleLabel(Transform parent, string name, string text, int fontSize, Color color, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            return Label(parent, name, text, fontSize, color, anchor, true, true);
        }

        public static string Spaced(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            var builder = new System.Text.StringBuilder(text.Length * 2);
            for (var i = 0; i < text.Length; i++)
            {
                if (i > 0) builder.Append('\u2009');
                builder.Append(text[i]);
            }

            return builder.ToString();
        }

        public static Button Button(Transform parent, string name, string label, Color background, Color textColor, Action onClick, int fontSize = 30, bool primary = false, bool goldRim = false)
        {
            var hc = AccessibilitySettings.HighContrast;
            var isGreen = Mathf.Abs(background.g - UiTheme.GreenV3.g) < 0.08f && background.g > background.r + 0.15f && background.g > background.b + 0.1f;
            var skinName = !hc && primary && isGreen ? "btn_primary" : null;
            var skinSprite = skinName != null ? UiSkin.Get(skinName) : UiSkin.Get(hc ? null : "btn_generic");
            if (skinSprite != null)
            {
                var rect = CreateRect(name, parent);
                var image = rect.gameObject.AddComponent<Image>();
                image.sprite = skinSprite;
                image.type = Image.Type.Sliced;
                image.color = skinName != null ? Color.white : background;
                image.raycastTarget = true;
                AddShadow(image, 0.46f, primary ? -9f : -6f);
                var text = Label(rect, "Label", label, fontSize, textColor, TextAnchor.MiddleCenter, true, true);
                Stretch(text.rectTransform);
                text.rectTransform.offsetMin = new Vector2(20f, 6f);
                text.rectTransform.offsetMax = new Vector2(-20f, -10f);
                text.verticalOverflow = VerticalWrapMode.Truncate;
                var skinButton = rect.gameObject.AddComponent<Button>();
                skinButton.targetGraphic = image;
                skinButton.colors = PressColors();
                var skinPress = rect.gameObject.AddComponent<UiButtonPress>();
                skinPress.Configure(rect);
                if (onClick != null) skinButton.onClick.AddListener(() => onClick());
                return skinButton;
            }

            var radius = primary ? 38 : 30;
            var rim = hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x2A, 0x14, 0x30, 0xFF);
            var rimImage = Panel(parent, name, rim, radius);
            AddShadow(rimImage, 0.46f, primary ? -9f : -6f);
            var outlineW = primary ? 5f : 4f;
            var hasGold = !hc && (primary || goldRim);
            var goldW = hasGold ? (primary ? 6f : 5f) : 0f;

            RectTransform fillParent;
            if (hasGold)
            {
                var goldRect = CreateRect("Gold", rimImage.transform);
                Stretch(goldRect);
                goldRect.offsetMin = new Vector2(outlineW, outlineW);
                goldRect.offsetMax = new Vector2(-outlineW, -outlineW);
                var goldRadius = Mathf.Max(4, radius - (int)outlineW);
                var goldImg = goldRect.gameObject.AddComponent<Image>();
                goldImg.sprite = ProceduralTextures.RoundedRect(goldRadius);
                goldImg.type = Image.Type.Sliced;
                goldImg.color = UiTheme.Gold;
                goldImg.raycastTarget = false;
                AddOverlay(goldRect, "GoldShade", ProceduralTextures.RoundedShade(goldRadius), new Color(0.28f, 0.14f, 0.02f, 0.38f));
                AddOverlay(goldRect, "GoldHi", ProceduralTextures.RoundedHighlight(goldRadius), new Color(1f, 1f, 1f, 0.55f));
                fillParent = CreateRect("Fill", goldRect);
                Stretch(fillParent);
                fillParent.offsetMin = new Vector2(goldW, goldW);
                fillParent.offsetMax = new Vector2(-goldW, -goldW);
            }
            else
            {
                fillParent = CreateRect("Fill", rimImage.transform);
                Stretch(fillParent);
                fillParent.offsetMin = new Vector2(outlineW, outlineW);
                fillParent.offsetMax = new Vector2(-outlineW, -outlineW);
            }

            var innerRadius = Mathf.Max(4, radius - (int)(outlineW + goldW + 2f));
            var fill = fillParent.gameObject.AddComponent<Image>();
            fill.sprite = ProceduralTextures.RoundedRect(innerRadius);
            fill.type = Image.Type.Sliced;
            fill.color = background;
            fill.raycastTarget = false;
            AddOverlay(fillParent, "Shade", ProceduralTextures.RoundedShade(innerRadius), new Color(0f, 0f, 0f, hc ? 0f : (primary ? 0.42f : 0.32f)));
            AddOverlay(fillParent, "Gloss", ProceduralTextures.GlossArc(innerRadius), new Color(1f, 1f, 1f, hc ? 0f : (primary ? 0.42f : 0.32f)));
            AddOverlay(fillParent, "Bevel", ProceduralTextures.RoundedRectStroked(innerRadius, 2), new Color(1f, 1f, 1f, hc ? 0f : 0.24f));

            var text2 = Label(rimImage.transform, "Label", label, fontSize, textColor, TextAnchor.MiddleCenter, true, true);
            Stretch(text2.rectTransform);
            text2.rectTransform.offsetMin = new Vector2(16f, 6f);
            text2.rectTransform.offsetMax = new Vector2(-16f, -8f);
            text2.verticalOverflow = VerticalWrapMode.Truncate;
            var button = rimImage.gameObject.AddComponent<Button>();
            button.targetGraphic = fill;
            button.colors = PressColors();
            var buttonPress = rimImage.gameObject.AddComponent<UiButtonPress>();
            buttonPress.Configure(rimImage.rectTransform);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        public static Button ButtonPrimary(Transform parent, string name, string label, Action onClick, int fontSize = 34)
        {
            return Button(parent, name, label, UiTheme.ButtonPrimary, UiTheme.PrimaryText, onClick, fontSize, true);
        }

        public static Button ButtonSecondary(Transform parent, string name, string label, Action onClick, int fontSize = 30)
        {
            return Button(parent, name, label, UiTheme.Button, UiTheme.ButtonText, onClick, fontSize);
        }

        public static Button ButtonTertiary(Transform parent, string name, string label, Action onClick, int fontSize = 28)
        {
            return Button(parent, name, label, AccessibilitySettings.HighContrast ? UiTheme.Panel : UiTheme.CreamV3, UiTheme.Text, onClick, fontSize);
        }

        public static Button CircleButton(Transform parent, string name, Color fillColor, Color frameColor, Action onClick)
        {
            var hc = AccessibilitySettings.HighContrast;
            var rect = CreateRect(name, parent);
            rect.sizeDelta = new Vector2(108f, 108f);
            var outer = rect.gameObject.AddComponent<Image>();
            var medallion = UiSkin.Get(hc ? null : "medallion_ring");
            if (medallion != null)
            {
                outer.sprite = medallion;
                outer.color = Color.white;
                outer.raycastTarget = true;
                AddShadow(outer, 0.44f, -6f);
                var discRect = CreateRect("Fill", rect);
                Stretch(discRect);
                discRect.offsetMin = new Vector2(20f, 20f);
                discRect.offsetMax = new Vector2(-20f, -20f);
                var disc = discRect.gameObject.AddComponent<Image>();
                disc.sprite = ProceduralTextures.Circle();
                disc.color = fillColor;
                disc.raycastTarget = false;
                var glossRect = CreateRect("Gloss", discRect);
                Stretch(glossRect);
                var gloss0 = glossRect.gameObject.AddComponent<Image>();
                gloss0.sprite = ProceduralTextures.CircleGloss();
                gloss0.color = new Color(1f, 1f, 1f, hc ? 0f : 0.55f);
                gloss0.raycastTarget = false;
                var button0 = rect.gameObject.AddComponent<Button>();
                button0.targetGraphic = disc;
                button0.colors = PressColors();
                var press0 = rect.gameObject.AddComponent<UiButtonPress>();
                press0.Configure(rect);
                if (onClick != null) button0.onClick.AddListener(() => onClick());
                return button0;
            }

            outer.sprite = ProceduralTextures.Circle();
            outer.color = hc ? new Color(1f, 0.95f, 0.2f, 1f) : (Color)new Color32(0x2A, 0x14, 0x30, 0xFF);
            outer.raycastTarget = true;
            AddShadow(outer, 0.44f, -6f);
            var ringRect = CreateRect("Ring", rect);
            Stretch(ringRect);
            ringRect.offsetMin = new Vector2(4f, 4f);
            ringRect.offsetMax = new Vector2(-4f, -4f);
            var ring = ringRect.gameObject.AddComponent<Image>();
            ring.sprite = ProceduralTextures.Circle();
            ring.color = frameColor;
            ring.raycastTarget = false;
            var innerRect = CreateRect("Fill", rect);
            Stretch(innerRect);
            innerRect.offsetMin = new Vector2(9f, 9f);
            innerRect.offsetMax = new Vector2(-9f, -9f);
            var inner = innerRect.gameObject.AddComponent<Image>();
            inner.sprite = ProceduralTextures.Circle();
            inner.color = fillColor;
            inner.raycastTarget = false;
            var glossRect2 = CreateRect("Gloss", innerRect);
            Stretch(glossRect2);
            var gloss = glossRect2.gameObject.AddComponent<Image>();
            gloss.sprite = ProceduralTextures.CircleGloss();
            gloss.color = new Color(1f, 1f, 1f, hc ? 0f : 0.7f);
            gloss.raycastTarget = false;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = inner;
            button.colors = PressColors();
            var buttonPress = rect.gameObject.AddComponent<UiButtonPress>();
            buttonPress.Configure(rect);
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        private static ColorBlock PressColors()
        {
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.84f, 0.84f, 0.84f, 1f);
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
            if (label != null) label.text = text ?? string.Empty;
        }

        public static void SetButtonLabelColor(Button button, Color color)
        {
            if (button == null) return;
            var label = button.GetComponentInChildren<Text>();
            if (label != null) label.color = color;
        }

        public static void SetButtonInteractable(Button button, bool interactable, float alpha = 1f)
        {
            if (button == null) return;
            button.interactable = interactable;
            var style = button.GetComponent<UiButtonFill>();
            if (style == null) style = button.gameObject.AddComponent<UiButtonFill>();
            style.Capture(button.targetGraphic as Image, button.GetComponentInChildren<Text>());
            style.Apply(interactable, alpha);
        }

        public static void SetText(Text label, string text)
        {
            if (label != null && label.text != text) label.text = text ?? string.Empty;
        }

        public static ScrollRect Scroll(Transform parent, string name, out RectTransform content, float spacing = 16f, bool darkWell = false)
        {
            var viewportColor = AccessibilitySettings.HighContrast ? new Color(1f, 1f, 1f, 0.06f) : (darkWell ? new Color(0.15f, 0.09f, 0.52f, 1f) : new Color(0.30f, 0.18f, 0.34f, 0.06f)); // dark well makes cream cards stand out
            var viewportImage = Panel(parent, name, viewportColor, 24);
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
            layout.padding = new RectOffset(12, 12, 10, 18);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewportImage.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewportImage.rectTransform;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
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

    public sealed class UiButtonFill : MonoBehaviour
    {
        private Image fill;
        private Text label;
        private Color baseFill = Color.white;
        private Color baseLabel = Color.white;
        private bool captured;
        private bool onColour; // built on a vivid menu card: disabled is a dark glass pill, not grey

        public void Capture(Image image, Text text)
        {
            if (captured) return;
            onColour = UiTheme.OnDark;
            fill = image;
            label = text;
            if (fill != null) baseFill = fill.color;
            if (label != null) baseLabel = label.color;
            captured = true;
        }

        public void Recolor(Color? fillColor, Color? labelColor)
        {
            if (!captured) Capture(GetComponent<Image>(), GetComponentInChildren<Text>());
            if (fill != null && fillColor.HasValue)
            {
                baseFill = fillColor.Value;
                fill.color = baseFill;
            }

            if (label != null && labelColor.HasValue)
            {
                baseLabel = labelColor.Value;
                label.color = baseLabel;
            }
        }

        public void Apply(bool interactable, float alpha)
        {
            if (fill != null)
            {
                var c = interactable ? baseFill : (AccessibilitySettings.HighContrast ? UiTheme.Disabled : (onColour ? new Color(0.08f, 0.04f, 0.22f, 0.50f) : new Color(0.60f, 0.56f, 0.66f, 0.96f)));
                c.a = interactable ? alpha * baseFill.a : alpha * (onColour && !AccessibilitySettings.HighContrast ? 0.50f : 0.92f);
                if (interactable && AccessibilitySettings.HighContrast) c = baseFill;
                fill.color = c;
            }

            if (label != null)
            {
                // Dark text on the grey disabled fill was unreadable; soft white reads and still looks inactive.
                label.color = interactable ? baseLabel : (AccessibilitySettings.HighContrast ? UiTheme.DisabledText : new Color(1f, 1f, 1f, 0.86f));
            }
        }
    }

    public sealed class SafeAreaFitter : MonoBehaviour
    {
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

        public void Configure(RectTransform target)
        {
            rect = target;
        }

        private void OnDisable()
        {
            if (rect != null) rect.localScale = Vector3.one;
            scale = 1f;
            pressing = false;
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
            if (hovered)
            {
                if (!pressing) pressing = true;
                scale = Mathf.Lerp(scale, 0.95f, dt * 26f);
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

    // Sheet open: slide 26 px + fade + row cascade (24 ms stagger). Close remains instant (150 ms handled by callers).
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
            var slide = Mathf.Clamp(Mathf.Abs(slideFrom) * 0.4f, 22f, 40f);
            startY = targetY - slide;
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
            for (var i = 0; i < content.childCount && i < 24; i++)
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
                var delay = i * 0.024f;
                rows[i].alpha = Mathf.Clamp01((elapsed - delay) / 0.14f);
            }

            if (k >= 1f) enabled = false;
        }
    }
}
