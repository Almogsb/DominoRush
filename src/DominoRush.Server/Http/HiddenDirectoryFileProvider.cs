using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace DominoRush.Server.Http;

/// <summary>
/// Static files without one directory. The check runs on the resolved physical path, not on the URL, so no
/// spelling of the path (double slashes, backslashes, trailing dots, letter case) can reach the directory.
/// </summary>
public sealed class HiddenDirectoryFileProvider(PhysicalFileProvider inner, string hiddenDirectory) : IFileProvider
{
    private readonly string _hidden = Path.TrimEndingDirectorySeparator(Path.GetFullPath(hiddenDirectory));

    public IFileInfo GetFileInfo(string subpath)
    {
        var info = inner.GetFileInfo(subpath);
        return IsHidden(info.PhysicalPath) ? new NotFoundFileInfo(subpath) : info;
    }

    public IDirectoryContents GetDirectoryContents(string subpath)
    {
        var contents = inner.GetDirectoryContents(subpath);
        if (!contents.Exists || IsHidden(Path.Combine(inner.Root, subpath.TrimStart('/', '\\'))))
        {
            return NotFoundDirectoryContents.Singleton;
        }

        return new FilteredContents(contents.Where(entry => !IsHidden(entry.PhysicalPath)).ToList());
    }

    public IChangeToken Watch(string filter) => inner.Watch(filter);

    private bool IsHidden(string? physicalPath)
    {
        if (string.IsNullOrEmpty(physicalPath))
        {
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(physicalPath);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return true;
        }

        return string.Equals(Path.TrimEndingDirectorySeparator(full), _hidden, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(_hidden + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FilteredContents(IReadOnlyList<IFileInfo> entries) : IDirectoryContents
    {
        public bool Exists => true;

        public IEnumerator<IFileInfo> GetEnumerator() => entries.GetEnumerator();

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
