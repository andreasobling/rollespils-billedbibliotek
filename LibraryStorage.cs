using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RollespilsBilledbibliotek;

internal sealed record Preferences(string? Root = null, int Theme = 0);
internal sealed record Annotation(string Tags, string Notes);

internal sealed class LibraryStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    public static string DefaultRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "gdrive", "Rollespil", "Project X");

    private readonly string _directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RollespilsBilledbibliotek");

    public Preferences ReadPreferences()
    {
        return Read<Preferences>(Path.Combine(_directory, "settings.json")) ?? new();
    }

    public void SavePreferences(Preferences preferences) =>
        Write(Path.Combine(_directory, "settings.json"), preferences);

    public Dictionary<string, Annotation> ReadAnnotations(string root) =>
        Read<Dictionary<string, Annotation>>(AnnotationPath(root)) ?? [];

    public void SaveAnnotations(string root, Dictionary<string, Annotation> annotations) =>
        Write(AnnotationPath(root), annotations);

    private string AnnotationPath(string root)
    {
        string identity = OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root;
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        return Path.Combine(_directory, "biblioteker", hash + ".json");
    }

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, JsonOptions) ??
                throw new JsonException("Datafilen er tom.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void Write<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, data, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
