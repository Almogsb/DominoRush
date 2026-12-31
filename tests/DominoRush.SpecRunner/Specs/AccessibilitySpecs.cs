using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace DominoRush.SpecRunner;

/// <summary>
/// Static accessibility guarantees of the pages and style sheets (Phase 5, docs/accessibility.md): structure and
/// names from the HTML, focus, motion and touch targets from the CSS, and WCAG contrast of the colour pairs the
/// CSS actually uses, computed from its tokens.
/// </summary>
internal static class AccessibilitySpecs
{
    private static readonly string[] Pages = ["index.html", "lab.html", "dev/index.html"];

    [Spec("A11Y-01", "Pages declare language, title and a zoomable viewport; landmarks, one h1 on game and lab, named regions, unique ids and resolvable references")]
    public static void PageStructure()
    {
        foreach (string page in Pages)
        {
            var html = Html.Load(page);
            var root = html.Single("html", page);
            Check.True(root.Attr("lang") is { Length: > 0 }, $"{page}: <html lang>");
            Check.True(html.All("title").Any(t => t.Text.Length > 0), $"{page}: <title>");
            string viewport = html.All("meta").Single(m => m.Attr("name") == "viewport").Attr("content") ?? string.Empty;
            Check.True(viewport.Contains("width=device-width", StringComparison.Ordinal), $"{page}: responsive viewport");
            Check.False(Regex.IsMatch(viewport, @"user-scalable\s*=\s*(no|0)|maximum-scale\s*=\s*1(\.0)?\b"), $"{page}: zoom must stay possible ({viewport})");
            Check.Equal(1, html.All("main").Count, $"{page}: one <main> landmark");
            Check.True(html.All("header").Count >= 1, $"{page}: a <header> banner");
            Check.Empty(html.All("section").Where(s => s.Attr("aria-label") is not { Length: > 0 } && s.Attr("aria-labelledby") is not { Length: > 0 }).Select(s => s.Describe()), $"{page}: unnamed <section> regions");

            var ids = html.Elements.Select(e => e.Attr("id")).OfType<string>().ToList();
            Check.Empty(ids.GroupBy(i => i, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key), $"{page}: duplicate ids");
            var references = html.Elements
                .SelectMany(e => new[] { "aria-labelledby", "aria-describedby", "aria-controls", "for" }.SelectMany(a => (e.Attr(a) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)))
                .ToList();
            Check.Empty(references.Where(r => !ids.Contains(r, StringComparer.Ordinal)), $"{page}: references to missing ids");
            Check.Empty(html.Elements.Where(e => int.TryParse(e.Attr("tabindex"), CultureInfo.InvariantCulture, out int t) && t > 0).Select(e => e.Describe()), $"{page}: positive tabindex");
        }

        foreach (string page in new[] { "index.html", "lab.html" })
        {
            Check.Equal(1, Html.Load(page).All("h1").Count, $"{page}: exactly one <h1>");
        }
    }

    [Spec("A11Y-02", "Every control has an accessible name; canvases are named images or hidden; the dialog is labelled and returns focus; status and errors are live regions")]
    public static void ControlsNamed()
    {
        foreach (string page in Pages)
        {
            var html = Html.Load(page);
            var labelled = html.All("label").Select(l => l.Attr("for")).OfType<string>().ToHashSet(StringComparer.Ordinal);
            Check.Empty(html.All("button").Where(b => html.NameOf(b).Length == 0).Select(b => b.Describe()), $"{page}: buttons without a name");
            Check.Empty(html.All("a").Where(a => html.NameOf(a).Length == 0).Select(a => a.Describe()), $"{page}: links without a name");
            Check.Empty(
                html.Elements
                    .Where(e => e.Name is "input" or "select" or "textarea" && e.Attr("type") != "hidden")
                    .Where(e => !e.Ancestors.Contains("label") && e.Attr("aria-label") is not { Length: > 0 } && e.Attr("aria-labelledby") is not { Length: > 0 } && !(e.Attr("id") is { } id && labelled.Contains(id)))
                    .Select(e => e.Describe()),
                $"{page}: form fields without a label");
            Check.Empty(html.All("fieldset").Where(f => !html.Elements.Any(e => e.Name == "legend" && e.Parent == f && e.Text.Length > 0)).Select(f => f.Describe()), $"{page}: fieldsets without a legend");
            Check.Empty(
                html.All("canvas").Where(c => c.Attr("aria-hidden") != "true" && !(c.Attr("role") == "img" && c.Attr("aria-label") is { Length: > 0 })).Select(c => c.Describe()),
                $"{page}: canvases that are neither named images nor hidden");
        }

        // The lab is a silent preview tool; the game and the dev panel report results in a live region.
        foreach (string page in new[] { "index.html", "dev/index.html" })
        {
            Check.True(Html.Load(page).ById("status") is { } status && (status.Attr("role") == "status" || status.Attr("aria-live") is "polite" or "assertive"), $"{page}: #status is a live region");
        }

        var game = Html.Load("index.html");
        var dialog = game.Single("dialog", "index.html");
        Check.True(dialog.Attr("aria-labelledby") is { } title && game.ById(title)?.Text.Length > 0, "the summary dialog is labelled by its title");
        Check.Equal("alert", game.ById("retry-bar")?.Attr("role"), "the retry bar is announced as an alert");
        Check.Equal("polite", game.ById("sequence-detail")?.Attr("aria-live"), "the stone inspector announces the selected stone");
        Check.True(game.ById("turn-capacity") is not null, "the turn capacity sits on its own line under the current count");

        string indexSource = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "index.html"));
        var console = Regex.Match(indexSource, "<section class=\"controls\"[\\s\\S]*?</section>");
        Check.True(console.Success && !console.Value.Contains("animation-mode", StringComparison.Ordinal), "the main console holds only the two actions");
        var settings = Regex.Match(indexSource, "<section id=\"panel-settings\"[\\s\\S]*?</section>");
        Check.True(settings.Success && settings.Value.Contains("name=\"animation-mode\"", StringComparison.Ordinal), "the animation modes live in the Settings sheet");

        string app = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "js", "app.js"));
        var close = Regex.Match(app, @"ui\.dialog\.addEventListener\('close',[\s\S]*?\n\}\);");
        Check.True(close.Success && close.Value.Contains("restoreFocus()", StringComparison.Ordinal), "closing the summary moves keyboard focus back to the page controls");
        Check.True(Regex.IsMatch(app, @"function restoreFocus\(\)[\s\S]*?\[ui\.place, ui\.topple\][\s\S]*?\.focus\(\)"), "focus goes to the first enabled action, PLACE first");
    }

    [Spec("A11Y-03", "Visible focus on every control, no removed outlines, reduced motion stops CSS motion, primary touch targets of at least 44 px")]
    public static void FocusMotionAndTargets()
    {
        var css = Css.Load("css/app.css", "css/combos.css", "css/dev-strip.css", "css/progression.css", "css/theme-2.0.css", "css/premium.css");
        Check.Empty(css.Rules.Where(r => r.Declarations.TryGetValue("outline", out string? v) && Regex.IsMatch(v, @"^(none|0)\b")).Select(r => r.Selector), "rules that remove the focus outline");
        foreach (string selector in new[] { "button:focus-visible", "select:focus-visible", "input[type=\"checkbox\"]:focus-visible", ".modes input:focus-visible + span", ".sequence-grid:focus-visible", ".dev-strip-link:focus-visible" })
        {
            string outline = css.Value(selector, "outline") ?? string.Empty;
            Check.True(Css.Pixels(outline.Split(' ')[0]) >= 2 && outline.Contains("solid", StringComparison.Ordinal), $"{selector}: a solid focus outline of at least 2 px ('{outline}')");
        }

        string reduced = css.Media.FirstOrDefault(m => Regex.IsMatch(m.Condition, @"prefers-reduced-motion:\s*reduce")).Body ?? string.Empty;
        Check.True(Regex.IsMatch(reduced, @"\*\s*,\s*\*::before\s*,\s*\*::after\s*\{[^}]*animation:\s*none\s*!important[^}]*transition:\s*none\s*!important"), "reduced motion removes every CSS animation and transition");

        foreach (var (selector, property) in new[]
        {
            ("button.primary", "min-height"), ("button.primary.small", "min-height"), (".modes span", "min-height"),
            ("#retry-button", "min-height"), ("button.close-x", "width"), ("button.close-x", "height"),
            ("button.legacy-item", "min-height"),
        })
        {
            double size = Css.Pixels(css.Value(selector, property) ?? "0");
            Measurements.Record("A11Y-03", string.Create(CultureInfo.InvariantCulture, $"{selector} {property} {size} px"));
            Check.True(size >= 44, $"primary control {selector}: {property} {size} px is below 44 px");
        }

        // WCAG 2.5.8 (AA): every other button target is at least 24 px high.
        Check.Empty(
            css.Rules.Where(r => r.Selector.Contains("button", StringComparison.Ordinal) && r.Declarations.TryGetValue("min-height", out string? h) && Css.Pixels(h) is > 0 and < 24).Select(r => r.Selector),
            "buttons below the 24 px minimum");

        // WCAG 1.4.10 (reflow): the four HUD numbers stay whole on a 320 px screen.
        string layout = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, "css", "layout.css"));
        Check.True(layout.Contains("grid-auto-columns: minmax(max-content, 1fr)", StringComparison.Ordinal), "HUD pills grow to the width of their numbers");
        Check.True(layout.Contains("font-size: clamp(0.8rem, 4vw, 1.15rem)", StringComparison.Ordinal), "HUD numbers shrink on narrow phones instead of being cut");
        Check.True(layout.Contains("@media (max-width: 350px)", StringComparison.Ordinal), "the smallest phones tighten the HUD spacing");
    }

    [Spec("A11Y-04", "Contrast of the colour pairs in use: text 4.5:1, outlined text 4.5:1 against its outline, focus rings 3:1 against every background they sit on")]
    public static void Contrast()
    {
        var css = Css.Load("css/app.css", "css/combos.css", "css/dev-strip.css", "css/progression.css", "css/theme-2.0.css", "css/premium.css");
        var line = Css.Load("css/theme-2.0.css", "css/line.css", "css/premium.css");
        var failures = new List<string>();
        double minText = double.MaxValue, minOutlined = double.MaxValue, minRing = double.MaxValue;

        void Pair(string what, Rgb fg, IEnumerable<Rgb> backgrounds, double minimum, ref double lowest)
        {
            foreach (var bg in backgrounds)
            {
                double ratio = Rgb.Contrast(fg, bg);
                lowest = Math.Min(lowest, ratio);
                if (ratio < minimum)
                {
                    failures.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: {fg} on {bg} is {ratio:F2}:1 (needs {minimum}:1)"));
                }
            }
        }

        Rgb[] paper = [css.Token("--paper"), css.Token("--paper-light")];
        var console = css.Gradient(".controls", "background");
        var text = new (string What, Rgb Color, Rgb[] On)[]
        {
            ("body text", css.Token("--ink"), paper),
            ("muted text", css.Token("--ink-soft"), paper),
            ("preview card titles", css.Color(".preview-card h3", "color"), paper),
            ("Mystery bonus lines", css.Color(".reward-list li.possible", "color"), paper),
            ("combo lines", css.Color(".reward-list li.combo", "color"), paper),
            ("reaction lines", css.Color(".reward-list li.reaction", "color"), paper),
            ("Wild lines", css.Color(".reward-list li.wild", "color"), paper),
            ("caption", css.Color(".caption", "color"), [css.Color(".caption", "background")]),
            ("stone type chips", css.Color(".type-chip", "color"), [css.Color(".type-chip", "background")]),
            ("graphics select", css.Color(".settings select", "color"), [css.Color(".settings select", "background")]),
            ("animation modes", css.Color(".modes span", "color"), Css.TextBand(console)),
            ("selected animation mode", css.Color(".modes input:checked + span", "color"), Css.TextBand(css.Gradient(".modes input:checked + span", "background"))),
            ("progression notes", css.Color(".progress-note", "color"), paper),
            ("multiplier note", css.Color(".multiplier-note", "color"), paper),
            ("Perfect target", css.Color(".perfect-target", "color"), paper),
            ("progression lines", css.Color(".reward-list li.progression", "color"), paper),
            ("Legacy titles", css.Color(".legacy-area h3", "color"), paper),
            ("loadout slots", css.Color(".loadout-slot", "color"), [css.Color(".loadout-slot", "background")]),
            ("empty loadout slots", css.Color(".loadout-slot.empty", "color"), [css.Color(".loadout-slot", "background")]),
            ("Legacy item names", css.Color(".legacy-name", "color"), [css.Color("button.legacy-item", "background"), css.Color("button.legacy-item[aria-pressed=\"true\"]", "background"), css.Color("button.legacy-item:disabled", "background")]),
            ("Legacy item effects", css.Color(".legacy-effect", "color"), [css.Color("button.legacy-item", "background"), css.Color("button.legacy-item[aria-pressed=\"true\"]", "background"), css.Color("button.legacy-item:disabled", "background")]),
            ("line Open buttons", line.Color(".line-action", "color"), Css.TextBand(line.Gradient(".line-action", "background"))),
            ("line rail labels", line.Color(".line-rail-button", "color"), Css.TextBand(line.Gradient(".line-rail-button", "background"))),
            ("dr gold buttons", line.Color(".dr-btn", "color"), Css.TextBand(line.Gradient(".dr-btn", "background"))),
            ("dr green buttons", line.Color(".dr-btn-green", "color"), Css.TextBand(line.Gradient(".dr-btn-green", "background"))),
            ("dr blue buttons", line.Color(".dr-btn-blue", "color"), Css.TextBand(line.Gradient(".dr-btn-blue", "background"))),
            ("FTUE skip", line.Color(".line-fte-skip", "color"), Css.TextBand(line.Gradient(".line-fte-card", "background"))),
            ("toast install", css.Color(".toast-action", "color"), [css.Color(".toast-action", "background")]),
            ("toast text", css.Color(".toast", "color"), Css.TextBand(css.Gradient(".toast", "background"))),
            ("toast success", css.Color(".toast", "color"), Css.TextBand(css.Gradient(".toast-success", "background"))),
            ("toast error", css.Color(".toast", "color"), Css.TextBand(css.Gradient(".toast-error", "background"))),
            ("state titles", css.Color(".state-title", "color"), Css.TextBand(css.Gradient(".state-box", "background"))),
            ("state text", css.Color(".state-text", "color"), Css.TextBand(css.Gradient(".state-box", "background"))),
            ("error state text", css.Color(".state-error .state-text", "color"), Css.TextBand(css.Gradient(".state-error", "background"))),
            ("boot status", css.Color(".boot-status", "color"), [css.Token("--dr-cream"), css.Token("--dr-cream-2")]),
            ("line chip labels", line.Color(".line-chip-label", "color"), Css.TextBand(line.Gradient(".line-chip", "background"))),
            ("line chip values", line.Color(".line-chip-value", "color"), Css.TextBand(line.Gradient(".line-chip", "background"))),
            ("strike label plate", line.Color(".strike-label", "color"), Css.TextBand(line.Gradient(".strike-label", "background"))),
            ("line rail labels on accents", line.Color(".line-rail-label", "color"),
                Css.TextBand(line.Gradient(".line-rail-button", "background"))
                    .Concat(Css.TextBand(line.Gradient(".line-rail-right .line-rail-button", "background")))
                    .Concat(Css.TextBand(line.Gradient(".line-rail-left .line-rail-button", "background")))
                    .ToArray()),
            ("multiplier pill", line.Color(".strike-multiplier", "color"), Css.TextBand(line.Gradient(".strike-multiplier", "background"))),
        };
        foreach (var (what, color, on) in text)
        {
            Pair(what, color, on, 4.5, ref minText);
        }

        // Outlined lettering (style guide section 4): the outline is the background the fill is read against.
        var outlined = new (string What, string Fill, string Stroke)[]
        {
            ("HUD labels", ".hud-label", ".hud-label"),
            ("HUD values", ".hud-value", ".hud-value"),
            ("button labels", "button", "button"),
            ("PLACE and Retry labels", "button", "button.primary, #retry-button"),
            ("TOPPLE label", "button", "button.primary.topple"),
            ("status line", ".status", ".status"),
            ("ribbon titles", ".preview-panel > h2", ".preview-panel > h2"),
            ("summary title", ".preview-panel > h2", "#summary-title"),
            ("summary totals", ".summary-totals", ".summary-totals"),
            ("retry message", ".retry-bar", ".retry-bar"),
            ("placed-stones count", ".sequence-count", ".sequence-count"),
            ("lab note", ".lab-note", ".lab-note"),
            ("level and capacity badges", ".level-badge", ".level-badge"),
            ("Charge meter value", ".charge-meter-text", ".charge-meter-text"),
            ("Legacy rank badges", ".legacy-rank", ".legacy-rank"),
        };
        foreach (var (what, fill, stroke) in outlined)
        {
            var (width, ink) = css.Stroke(stroke);
            if (width < 3)
            {
                failures.Add($"{what}: outline {width} px is too thin to act as the background");
            }

            Pair(what, css.Color(fill, "color"), [ink], 4.5, ref minOutlined);
        }

        // Focus rings (WCAG 1.4.11): dark ink on sky and paper, light gold on the night console.
        var ring = css.Token("--color-focus");
        var lightRing = css.Token("--color-focus-on-dark");
        Pair("focus ring on sky and paper", ring, [css.Token("--sky-top"), css.Token("--sky-mid"), css.Token("--sky-low"), .. paper, css.Token("--paper-edge")], 3, ref minRing);
        Pair("focus ring on the console", lightRing, Css.Samples(console, 0, 0.25, 0.5, 0.75, 1), 3, ref minRing);
        Pair("light ring against its dark bands", lightRing, [ring], 3, ref minRing);

        // Retry bar and dialog close button: a light ring between dark bands; one of the two must stand out.
        foreach (string selector in new[] { "#retry-button:focus-visible", ".retry-bar button:focus-visible", "button.close-x:focus-visible" })
        {
            Check.True((css.Value(selector, "box-shadow") ?? string.Empty).Contains("var(--color-focus)", StringComparison.Ordinal), $"{selector}: dark bands around the light ring");
        }

        foreach (var bg in Css.Samples(css.Gradient(".retry-bar", "background"), 0, 0.25, 0.5, 0.75, 1).Concat([css.Token("--wood"), css.Token("--wood-light"), .. paper]))
        {
            double best = Math.Max(Rgb.Contrast(ring, bg), Rgb.Contrast(lightRing, bg));
            minRing = Math.Min(minRing, best);
            if (best < 3)
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"two-tone focus ring on {bg}: best {best:F2}:1"));
            }
        }

        Measurements.Record("A11Y-04", string.Create(CultureInfo.InvariantCulture, $"lowest contrast: text {minText:F2}:1, outlined text {minOutlined:F2}:1, focus rings {minRing:F2}:1"));
        Check.Empty(failures, "contrast failures");
    }
}

/// <summary>A small tag scanner for the project's own hand-written pages (no scripts generate markup here).</summary>
internal sealed class Html
{
    private static readonly HashSet<string> Void = new(StringComparer.Ordinal) { "meta", "link", "input", "br", "img", "hr", "source", "area", "base", "col", "embed", "track", "wbr" };
    private static readonly Regex Tag = new(@"<!--[\s\S]*?-->|<!doctype[^>]*>|<(?<close>/)?(?<name>[a-zA-Z][a-zA-Z0-9-]*)(?<attrs>(?:\s+[^\s=>/]+(?:\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+))?)*)\s*/?>", RegexOptions.IgnoreCase);
    private static readonly Regex Attribute = new(@"(?<name>[^\s=>/]+)(?:\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s>]+)))?");

    private Html(List<HtmlElement> elements) => Elements = elements;

    public List<HtmlElement> Elements { get; }

    public static Html Load(string page)
    {
        string source = File.ReadAllText(Path.Combine(RepoPaths.WebRoot, page.Replace('/', Path.DirectorySeparatorChar)));
        var elements = new List<HtmlElement>();
        var open = new List<(HtmlElement Element, int ContentStart)>();
        foreach (Match match in Tag.Matches(source))
        {
            if (!match.Groups["name"].Success)
            {
                continue;
            }

            string name = match.Groups["name"].Value.ToLowerInvariant();
            if (match.Groups["close"].Success)
            {
                int index = open.FindLastIndex(o => o.Element.Name == name);
                if (index >= 0)
                {
                    string inner = source[open[index].ContentStart..match.Index];
                    open[index].Element.Text = Normalize(WebUtility.HtmlDecode(Regex.Replace(inner, "<[^>]*>", " ")));
                    open.RemoveRange(index, open.Count - index);
                }

                continue;
            }

            var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match attribute in Attribute.Matches(match.Groups["attrs"].Value))
            {
                attributes[attribute.Groups["name"].Value] = attribute.Groups["value"].Success ? WebUtility.HtmlDecode(attribute.Groups["value"].Value) : string.Empty;
            }

            var element = new HtmlElement(name, attributes, open.Select(o => o.Element.Name).ToList(), open.Count > 0 ? open[^1].Element : null);
            elements.Add(element);
            if (!Void.Contains(name) && !match.Value.EndsWith("/>", StringComparison.Ordinal))
            {
                open.Add((element, match.Index + match.Length));
            }
        }

        return new Html(elements);
    }

    public List<HtmlElement> All(string name) => Elements.Where(e => e.Name == name).ToList();

    public HtmlElement Single(string name, string page)
    {
        var all = All(name);
        Check.Equal(1, all.Count, $"{page}: number of <{name}> elements");
        return all[0];
    }

    public HtmlElement? ById(string id) => Elements.FirstOrDefault(e => e.Attr("id") == id);

    /// <summary>aria-labelledby, then aria-label, then the text content (title attributes are not names here).</summary>
    public string NameOf(HtmlElement element)
    {
        if (element.Attr("aria-labelledby") is { Length: > 0 } ids)
        {
            return Normalize(string.Join(" ", ids.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(id => ById(id)?.Text ?? string.Empty)));
        }

        return element.Attr("aria-label") is { Length: > 0 } label ? label.Trim() : element.Text;
    }

    private static string Normalize(string text) => Regex.Replace(text, @"\s+", " ").Trim();
}

internal sealed class HtmlElement(string name, Dictionary<string, string> attributes, List<string> ancestors, HtmlElement? parent)
{
    public string Name { get; } = name;

    public List<string> Ancestors { get; } = ancestors;

    public HtmlElement? Parent { get; } = parent;

    public string Text { get; set; } = string.Empty;

    public string? Attr(string attribute) => attributes.GetValueOrDefault(attribute);

    public string Describe() => $"<{Name}{(Attr("id") is { } id ? $" id=\"{id}\"" : string.Empty)}{(Attr("class") is { } c ? $" class=\"{c}\"" : string.Empty)}>";
}

internal readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb Parse(string hex)
    {
        string h = hex.TrimStart('#');
        if (h.Length == 3)
        {
            h = string.Concat(h.Select(c => $"{c}{c}"));
        }

        Check.True(h.Length == 6, $"a #rgb or #rrggbb colour: '{hex}'");
        return new Rgb(
            int.Parse(h[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(h[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(h[4..], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    /// <summary>WCAG 2 contrast ratio from relative luminance.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double la = a.Luminance(), lb = b.Luminance();
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static Rgb Mix(Rgb a, Rgb b, double t) => new(a.R + ((b.R - a.R) * t), a.G + ((b.G - a.G) * t), a.B + ((b.B - a.B) * t));

    public double Luminance() => (0.2126 * Channel(R)) + (0.7152 * Channel(G)) + (0.0722 * Channel(B));

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{(int)Math.Round(R):x2}{(int)Math.Round(G):x2}{(int)Math.Round(B):x2}");

    private static double Channel(double value)
    {
        double c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}

/// <summary>Rules of the project's style sheets: selector lists, declarations and @media blocks.</summary>
internal sealed class Css
{
    private Css(List<CssRule> rules, List<(string Condition, string Body)> media, Dictionary<string, string> tokens)
    {
        Rules = rules;
        Media = media;
        Tokens = tokens;
    }

    public List<CssRule> Rules { get; }

    public List<(string Condition, string Body)> Media { get; }

    public Dictionary<string, string> Tokens { get; }

    public static Css Load(params string[] files)
    {
        var rules = new List<CssRule>();
        var media = new List<(string, string)>();
        foreach (string file in files)
        {
            string text = Regex.Replace(File.ReadAllText(Path.Combine(RepoPaths.WebRoot, file.Replace('/', Path.DirectorySeparatorChar))), @"/\*[\s\S]*?\*/", string.Empty);
            Parse(text, rules, media, inMedia: false);
        }

        var tokens = rules.Where(r => r.Selector == ":root").SelectMany(r => r.Declarations).Where(d => d.Key.StartsWith("--", StringComparison.Ordinal))
            .GroupBy(d => d.Key).ToDictionary(g => g.Key, g => g.First().Value, StringComparer.Ordinal);
        return new Css(rules, media, tokens);
    }

    public static double Pixels(string value)
    {
        var match = Regex.Match(value.Trim(), @"^(?<n>[0-9.]+)(?<unit>px|rem|em)?$");
        if (!match.Success)
        {
            return 0;
        }

        double n = double.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
        return match.Groups["unit"].Value is "rem" or "em" ? n * 16 : n;
    }

    /// <summary>Where text sits in a control: the middle half of its vertical gradient.</summary>
    public static Rgb[] TextBand(List<(Rgb Color, double At)> gradient) => Samples(gradient, 0.25, 0.5, 0.75);

    public static Rgb[] Samples(List<(Rgb Color, double At)> stops, params double[] at) => at.Select(t => Sample(stops, t)).ToArray();

    /// <summary>The declaration of a rule whose selector list contains <paramref name="selector"/> exactly (the last one wins).</summary>
    public string? Value(string selector, string property) =>
        Rules.Where(r => !r.InMedia && r.Selectors.Contains(selector) && r.Declarations.ContainsKey(property)).Select(r => r.Declarations[property]).LastOrDefault();

    public Rgb Token(string name) => Resolve($"var({name})");

    public Rgb Color(string selector, string property)
    {
        string value = Value(selector, property) ?? throw new SpecFailedException($"{selector} has no {property}.");
        var color = Regex.Match(value, @"#[0-9a-fA-F]{3,6}\b|var\(--[a-z0-9-]+\)");
        Check.True(color.Success, $"{selector} {property}: a colour in '{value}'");
        return Resolve(color.Value);
    }

    /// <summary>Width and colour of the text outline, from -webkit-text-stroke and its longhands.</summary>
    public (double Width, Rgb Ink) Stroke(string selectorList)
    {
        var rule = Rules.LastOrDefault(r => !r.InMedia && (r.Selector == selectorList || r.Selectors.Contains(selectorList))
                && (r.Declarations.ContainsKey("-webkit-text-stroke") || r.Declarations.ContainsKey("-webkit-text-stroke-color")))
            ?? throw new SpecFailedException($"{selectorList} has no text outline.");
        string shorthand = rule.Declarations.GetValueOrDefault("-webkit-text-stroke") ?? string.Empty;
        string width = rule.Declarations.GetValueOrDefault("-webkit-text-stroke-width") ?? Regex.Match(shorthand, @"^[0-9.]+px").Value;
        string ink = rule.Declarations.GetValueOrDefault("-webkit-text-stroke-color") ?? Regex.Replace(shorthand, @"^[0-9.]+px\s*", string.Empty);
        if (width.Length == 0)
        {
            // A colour-only override keeps the width of the base rule of the same element type.
            string baseSelector = selectorList.Split(',')[0].Trim().Split('.')[0];
            width = Regex.Match(Value(baseSelector, "-webkit-text-stroke") ?? string.Empty, @"^[0-9.]+px").Value;
        }

        return (Pixels(width), Resolve(ink.Trim()));
    }

    /// <summary>Colour stops of the first linear-gradient in a declaration, positions 0..1 as CSS assigns them.</summary>
    public List<(Rgb Color, double At)> Gradient(string selector, string property)
    {
        string value = Value(selector, property) ?? throw new SpecFailedException($"{selector} has no {property}.");
        int start = value.IndexOf("linear-gradient(", StringComparison.Ordinal);
        Check.True(start >= 0, $"{selector} {property}: a linear gradient");
        var args = new List<string>();
        int depth = 0, from = start + "linear-gradient(".Length;
        for (int i = from; i < value.Length; i++)
        {
            if (value[i] == '(')
            {
                depth++;
            }
            else if (value[i] == ')' && depth-- == 0)
            {
                args.Add(value[from..i].Trim());
                break;
            }
            else if (value[i] == ',' && depth == 0)
            {
                args.Add(value[from..i].Trim());
                from = i + 1;
            }
        }

        if (Regex.IsMatch(args[0], @"^(-?[0-9.]+deg|to\s)"))
        {
            args.RemoveAt(0);
        }

        var stops = args.Select(a =>
        {
            var position = Regex.Match(a, @"\s(?<p>[0-9.]+)%$");
            return (Color: Resolve(position.Success ? a[..position.Index].Trim() : a), At: position.Success ? double.Parse(position.Groups["p"].Value, CultureInfo.InvariantCulture) / 100 : double.NaN);
        }).ToList();
        if (double.IsNaN(stops[0].At))
        {
            stops[0] = (stops[0].Color, 0);
        }

        if (double.IsNaN(stops[^1].At))
        {
            stops[^1] = (stops[^1].Color, 1);
        }

        for (int i = 1; i < stops.Count - 1; i++)
        {
            if (double.IsNaN(stops[i].At))
            {
                int next = stops.FindIndex(i, s => !double.IsNaN(s.At));
                stops[i] = (stops[i].Color, stops[i - 1].At + ((stops[next].At - stops[i - 1].At) / (next - i + 1)));
            }
        }

        return stops;
    }

    private static Rgb Sample(List<(Rgb Color, double At)> stops, double t)
    {
        if (t <= stops[0].At)
        {
            return stops[0].Color;
        }

        for (int i = 1; i < stops.Count; i++)
        {
            if (t <= stops[i].At)
            {
                double span = stops[i].At - stops[i - 1].At;
                return span <= 0 ? stops[i].Color : Rgb.Mix(stops[i - 1].Color, stops[i].Color, (t - stops[i - 1].At) / span);
            }
        }

        return stops[^1].Color;
    }

    private Rgb Resolve(string value)
    {
        for (int depth = 0; depth < 10; depth++)
        {
            var reference = Regex.Match(value.Trim(), @"^var\((?<name>--[a-z0-9-]+)\)$");
            if (!reference.Success)
            {
                return Rgb.Parse(value.Trim());
            }

            value = Tokens.GetValueOrDefault(reference.Groups["name"].Value) ?? throw new SpecFailedException($"Unknown CSS token {reference.Groups["name"].Value}.");
        }

        throw new SpecFailedException($"CSS token chain too deep: {value}");
    }

    private static void Parse(string text, List<CssRule> rules, List<(string, string)> media, bool inMedia)
    {
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('{', i);
            if (open < 0)
            {
                break;
            }

            string head = text[i..open].Trim();
            int depth = 1, j = open + 1;
            while (j < text.Length && depth > 0)
            {
                depth += text[j] == '{' ? 1 : text[j] == '}' ? -1 : 0;
                j++;
            }

            string body = text[(open + 1)..(j - 1)];
            if (head.StartsWith("@media", StringComparison.Ordinal))
            {
                media.Add((head, body));
                Parse(body, rules, media, inMedia: true);
            }
            else if (!head.StartsWith('@'))
            {
                var declarations = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string declaration in body.Split(';'))
                {
                    int colon = declaration.IndexOf(':', StringComparison.Ordinal);
                    if (colon > 0)
                    {
                        declarations[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
                    }
                }

                rules.Add(new CssRule(Regex.Replace(head, @"\s+", " "), declarations, inMedia));
            }

            i = j;
        }
    }
}

internal sealed record CssRule(string Selector, Dictionary<string, string> Declarations, bool InMedia)
{
    public IReadOnlyList<string> Selectors { get; } = Selector.Split(',').Select(s => s.Trim()).ToList();
}
