namespace DominoRush.Domain;

/// <summary>Player privacy choices (WP5.2); both default to false until the player opts in.</summary>
public sealed record ConsentState(bool Analytics, bool Personalization, DateTimeOffset UpdatedAt);
