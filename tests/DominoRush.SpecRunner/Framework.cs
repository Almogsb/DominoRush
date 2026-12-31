using System.Globalization;
using DominoRush.Domain;

namespace DominoRush.SpecRunner;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class SpecAttribute(string id, string title) : Attribute
{
    public string Id { get; } = id;

    public string Title { get; } = title;
}

public sealed class SpecFailedException(string message) : Exception(message);

/// <summary>Thrown by fault hooks to simulate a process crash at a chosen write phase.</summary>
public sealed class SimulatedCrashException(string message) : Exception(message);

public static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new SpecFailedException(message);
        }
    }

    public static void False(bool condition, string message) => True(!condition, message);

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new SpecFailedException($"{what}: expected <{expected}> but was <{actual}>.");
        }
    }

    public static void NotEqual<T>(T unexpected, T actual, string what)
    {
        if (EqualityComparer<T>.Default.Equals(unexpected, actual))
        {
            throw new SpecFailedException($"{what}: did not expect <{actual}>.");
        }
    }

    public static void Empty<T>(IEnumerable<T> items, string what)
    {
        var list = items.ToList();
        if (list.Count > 0)
        {
            throw new SpecFailedException($"{what}: expected none but found {list.Count}: {string.Join("; ", list.Take(5))}");
        }
    }

    public static T Ok<T>(GameResult<T> result, string what)
    {
        if (!result.IsSuccess)
        {
            throw new SpecFailedException($"{what}: expected success but got {result.Error.Code}: {result.Error.Message}");
        }

        return result.Value;
    }

    public static GameError Fails<T>(GameResult<T> result, GameErrorCode expected, string what)
    {
        if (result.IsSuccess)
        {
            throw new SpecFailedException($"{what}: expected {expected} but the call succeeded.");
        }

        Equal(expected, result.Error.Code, what);
        return result.Error;
    }

    public static TException Throws<TException>(Action action, string what)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new SpecFailedException($"{what}: expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }

        throw new SpecFailedException($"{what}: expected {typeof(TException).Name} but nothing was thrown.");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action, string what)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new SpecFailedException($"{what}: expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }

        throw new SpecFailedException($"{what}: expected {typeof(TException).Name} but nothing was thrown.");
    }
}

public static class Measurements
{
    private static readonly List<string> Lines = [];

    public static IReadOnlyList<string> All
    {
        get
        {
            lock (Lines)
            {
                return Lines.ToList();
            }
        }
    }

    public static void Record(string id, string text)
    {
        lock (Lines)
        {
            Lines.Add($"{id}: {text}");
        }
    }

    public static double Percentile(IReadOnlyList<double> samples, double percentile)
    {
        var sorted = samples.OrderBy(s => s).ToList();
        int index = (int)Math.Ceiling(percentile / 100.0 * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    /// <summary>
    /// Fails when every one of three attempts has a p95 over the limit. Every commit waits for the disk, and a disk shared
    /// with other programs pauses for a second now and then: a pause spoils one attempt, a slow server fails all of them.
    /// </summary>
    public static async Task CheckLatencyAsync(string what, double limitMs, Func<Task<double>> p95OfOneAttempt)
    {
        const int Attempts = 3;
        var results = new List<double>();
        while (results.Count < Attempts)
        {
            results.Add(await p95OfOneAttempt());
            if (results[^1] < limitMs)
            {
                return;
            }
        }

        throw new SpecFailedException($"{what}: p95 stays over {Ms(limitMs)} in all {Attempts} attempts: {string.Join(", ", results.Select(Ms))}");
    }

    public static string Ms(double value) => value.ToString("F1", CultureInfo.InvariantCulture) + " ms";
}
