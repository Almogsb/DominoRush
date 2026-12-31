namespace DominoRush.Infrastructure;

public enum AtomicWritePhase
{
    BeforeTempWrite,
    TempPartiallyWritten,
    TempWritten,
    BackupWritten,
    Replaced,
}

/// <summary>
/// Write to a temporary file, flush it to disk, keep one backup, then atomically rename over the target.
/// Until the rename the previous file is untouched, so a crash leaves either the old or the new content.
/// The one flush before the rename is what makes the content durable. Do not add FileOptions.WriteThrough: it forces
/// every single write as well, adds no safety, and stalls the disk for seconds when many players save at once (LOAD-01).
/// The optional fault hook lets the spec runner simulate a crash at every phase.
/// </summary>
public sealed class AtomicFileWriter(Action<string, AtomicWritePhase>? faultHook = null)
{
    public const string TempSuffix = ".tmp";
    public const string BackupSuffix = ".bak";
    private const int MaxAttempts = 10;

    public void WriteAllBytes(string path, ReadOnlySpan<byte> content, bool keepBackup)
    {
        string temp = path + TempSuffix;
        faultHook?.Invoke(path, AtomicWritePhase.BeforeTempWrite);

        byte[] bytes = content.ToArray();
        WithRetry(() =>
        {
            using var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1);
            int half = bytes.Length / 2;
            stream.Write(bytes, 0, half);
            faultHook?.Invoke(path, AtomicWritePhase.TempPartiallyWritten);
            stream.Write(bytes, half, bytes.Length - half);
            stream.Flush(flushToDisk: true);
        });

        faultHook?.Invoke(path, AtomicWritePhase.TempWritten);
        if (keepBackup && File.Exists(path))
        {
            WithRetry(() => File.Copy(path, path + BackupSuffix, overwrite: true));
            faultHook?.Invoke(path, AtomicWritePhase.BackupWritten);
        }

        WithRetry(() => File.Move(temp, path, overwrite: true));
        faultHook?.Invoke(path, AtomicWritePhase.Replaced);
    }

    /// <summary>
    /// Create-only write for files that are never replaced and that several writers may create at the same time
    /// (content-addressed config snapshots, identity bindings): each writer flushes its own temporary file and renames
    /// it onto <paramref name="path"/> without overwrite. Returns false when the file already existed or another writer
    /// renamed first; its content then stays as that writer committed it.
    /// </summary>
    public bool WriteOnce(string path, ReadOnlySpan<byte> content)
    {
        string temp = $"{path}.{Guid.NewGuid():N}{TempSuffix}";
        faultHook?.Invoke(path, AtomicWritePhase.BeforeTempWrite);
        byte[] bytes = content.ToArray();
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1))
            {
                int half = bytes.Length / 2;
                stream.Write(bytes, 0, half);
                faultHook?.Invoke(path, AtomicWritePhase.TempPartiallyWritten);
                stream.Write(bytes, half, bytes.Length - half);
                stream.Flush(flushToDisk: true);
            }

            faultHook?.Invoke(path, AtomicWritePhase.TempWritten);
            for (int attempt = 1; ; attempt++)
            {
                if (File.Exists(path))
                {
                    return false;
                }

                try
                {
                    File.Move(temp, path, overwrite: false);
                    faultHook?.Invoke(path, AtomicWritePhase.Replaced);
                    return true;
                }
                catch (IOException) when (File.Exists(path))
                {
                    return false;
                }
                catch (Exception ex) when (attempt < MaxAttempts && ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(attempt * 15);
                }
            }
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover *.tmp is ignored by every read and skipped by backups.
        }
    }

    /// <summary>
    /// On Windows another process (for example an endpoint scanner) can briefly hold a freshly written
    /// file open, which makes copy or rename fail. Each step is retried a few times; a persistent failure
    /// still surfaces, and the target is never left partially written because only the rename replaces it.
    /// </summary>
    private static void WithRetry(Action step)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                step();
                return;
            }
            catch (Exception ex) when (attempt < MaxAttempts && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(attempt * 15);
            }
        }
    }
}

/// <summary>Prevents two server processes from writing the same data directory.</summary>
public sealed class DataDirectoryLock : IDisposable
{
    private readonly FileStream _stream;

    private DataDirectoryLock(FileStream stream) => _stream = stream;

    public static DataDirectoryLock Acquire(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        string path = Path.Combine(dataDirectory, ".server.lock");
        try
        {
            return new DataDirectoryLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
        }
        catch (IOException ex)
        {
            throw new IOException($"Another server instance is already using the data directory '{dataDirectory}'.", ex);
        }
    }

    public void Dispose() => _stream.Dispose();
}
