using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RollespilsBilledbibliotek;

public sealed record Entry(string RelativePath, string FullPath, bool IsFolder)
{
    public string Name
    {
        get
        {
            string name = Path.GetFileName(FullPath);
            return name.Length == 0 ? FullPath : name;
        }
    }
    public string DisplayPath => RelativePath == "." ? Name : RelativePath;
    public string Key => (IsFolder ? "folder:" : "image:") + RelativePath;
    public string Parent
    {
        get
        {
            int separator = RelativePath.LastIndexOf('/');
            return separator < 0 ? "." : RelativePath[..separator];
        }
    }
    public List<Entry> Folders { get; } = [];
}

internal sealed record Catalog(Entry Root, List<Entry> Entries, int Skipped)
{
    private static readonly HashSet<string> ImageTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".webp", ".gif", ".bmp", ".ico", ".avif"
    };

    private static readonly CompareInfo Danish = CultureInfo.GetCultureInfo("da-DK").CompareInfo;

    public static Catalog Scan(string path, CancellationToken cancellation)
    {
        var root = new Entry(".", path, true);
        var entries = new List<Entry>();
        var pending = new Stack<Entry>();
        pending.Push(root);
        int skipped = 0;
        var options = new EnumerationOptions
        {
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false
        };

        while (pending.TryPop(out var folder))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                foreach (var item in new DirectoryInfo(folder.FullPath).EnumerateFileSystemInfos("*", options))
                {
                    cancellation.ThrowIfCancellationRequested();
                    bool isFolder = item is DirectoryInfo;
                    if (!isFolder && !ImageTypes.Contains(item.Extension))
                        continue;

                    string relative = folder.RelativePath == "." ? item.Name : folder.RelativePath + "/" + item.Name;
                    var entry = new Entry(relative, item.FullName, isFolder);
                    entries.Add(entry);
                    if (isFolder)
                        folder.Folders.Add(entry);
                }
            }
            catch (Exception ex) when (folder != root && ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }

            folder.Folders.Sort(CompareEntries);
            foreach (var child in folder.Folders)
                pending.Push(child);
        }

        entries.Sort(CompareEntries);
        return new(root, entries, skipped);
    }

    private static int CompareEntries(Entry left, Entry right)
    {
        int compared = Danish.Compare(left.RelativePath, right.RelativePath, CompareOptions.IgnoreCase);
        return compared == 0 ? StringComparer.Ordinal.Compare(left.RelativePath, right.RelativePath) : compared;
    }

    public List<Entry> Search(Entry scope, string query, int kind, IReadOnlyDictionary<string, Annotation> annotations)
    {
        string[] words = Regex.Split(query.Normalize(), @"[^\p{L}\p{M}\p{N}]+")
            .Where(word => word.Length > 0).ToArray();
        var results = new List<Entry>();

        foreach (var entry in Entries.Prepend(Root))
        {
            if (scope != Root && entry != scope &&
                !entry.RelativePath.StartsWith(scope.RelativePath + "/", StringComparison.Ordinal))
                continue;
            if ((kind == 1 && entry.IsFolder) || (kind == 2 && !entry.IsFolder))
                continue;

            if (words.Length > 0)
            {
                var haystack = new StringBuilder(Root.Name).Append(' ').Append(entry.RelativePath);
                AppendAnnotation(entry.Key, annotations, haystack);
                if (entry != Root)
                {
                    string parent = entry.Parent;
                    while (true)
                    {
                        AppendAnnotation("folder:" + parent, annotations, haystack);
                        if (parent == ".")
                            break;
                        int separator = parent.LastIndexOf('/');
                        parent = separator < 0 ? "." : parent[..separator];
                    }
                }

                string text = haystack.ToString().Normalize();
                if (words.Any(word => Danish.IndexOf(text, word, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) < 0))
                    continue;
            }

            results.Add(entry);
        }

        return results;
    }

    private static void AppendAnnotation(string key, IReadOnlyDictionary<string, Annotation> annotations, StringBuilder text)
    {
        if (annotations.TryGetValue(key, out var item))
            text.Append(' ').Append(item.Tags).Append(' ').Append(item.Notes);
    }
}
