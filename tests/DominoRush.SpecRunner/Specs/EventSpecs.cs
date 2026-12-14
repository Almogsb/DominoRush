using DominoRush.Domain;

namespace DominoRush.SpecRunner;

/// <summary>Live events are half-open windows; validation refuses overlap and inverted windows.</summary>
internal static class EventSpecs
{
    [Spec("EVT-01", "Event windows are half-open [startsAt, endsAt); the active event is unique; validation refuses overlaps, inverted times and empty titles")]
    public static void WindowsAndValidation()
    {
        var config = ConfigCases.Repo.Find("v8")!;
        DateTimeOffset start = TestWorld.Epoch;
        var item = new GameEventDefinition("event-launch-week", "Launch week", start.AddHours(-1), start.AddHours(1));
        var withEvent = config with { Events = [item] };
        Check.Empty(GameConfigValidator.Validate(withEvent), "a valid event passes");
        Check.Equal("event-launch-week", EventRules.ActiveAt(withEvent.Events, start)?.Id, "active inside the window");
        Check.Equal("event-launch-week", EventRules.ActiveAt(withEvent.Events, start.AddHours(-1))?.Id, "the start is inclusive");
        Check.True(EventRules.ActiveAt(withEvent.Events, start.AddHours(1)) is null, "the end is exclusive");
        Check.True(EventRules.ActiveAt(withEvent.Events, start.AddHours(-2)) is null, "before the window");

        var overlap = new GameEventDefinition("event-overlap-week", "Overlap", start.AddMinutes(-30), start.AddHours(2));
        Check.True(GameConfigValidator.Validate(config with { Events = [item, overlap] }).Any(i => i.Message.Contains("overlaps")), "overlap refused");
        var inverted = new GameEventDefinition("event-inverted-week", "Bad", start.AddHours(1), start.AddHours(-1));
        Check.True(GameConfigValidator.Validate(config with { Events = [inverted] }).Any(i => i.Path.EndsWith(".endsAt")), "inverted window refused");
        var untitled = item with { Title = "" };
        Check.True(GameConfigValidator.Validate(config with { Events = [untitled] }).Any(i => i.Path.EndsWith(".title")), "empty title refused");
    }
}


