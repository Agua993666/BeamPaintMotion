using System.IO;
using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Baps;

public static class JsonUtil
{
    public static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonNodeOptions NodeOpts = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonDocumentOptions DocOpts = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static T Read<T>(string path) where T : new()
    {
        var text = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(text, ReadOpts) ?? new T();
    }

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(value, WriteOpts), new System.Text.UTF8Encoding(false));
    }

    public static JsonNode ParseLenient(string text)
    {
        if (text != null && text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
        return JsonNode.Parse(text, NodeOpts, DocOpts);
    }

    public static string GetString(JsonNode node, string key, string fallback = null)
    {
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    try { return kv.Value?.GetValue<string>(); }
                    catch { return fallback; }
                }
            }
        }
        return fallback;
    }

    public static bool GetBool(JsonNode node, string key, bool fallback = false)
    {
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    try { return kv.Value?.GetValue<bool>() ?? fallback; }
                    catch { return fallback; }
                }
            }
        }
        return fallback;
    }

    public static JsonArray GetArray(JsonNode node, string key)
    {
        if (node is JsonObject obj)
        {
            foreach (var kv in obj)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return kv.Value as JsonArray;
                }
            }
        }
        return null;
    }

    public static void SetString(JsonObject obj, string key, string value)
    {
        // Replace an existing property with the same (case-insensitive) name.
        string existing = null;
        foreach (var kv in obj)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) { existing = kv.Key; break; }
        }
        if (existing != null) obj.Remove(existing);
        obj[key] = value;
    }

    public static string ReadZipEntry(ZipArchive zip, string entryName)
    {
        var entry = zip.GetEntry(entryName);
        if (entry == null)
        {
            foreach (var e in zip.Entries)
            {
                if (string.Equals(e.FullName.Replace('\\', '/'), entryName.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
                {
                    entry = e;
                    break;
                }
            }
        }
        if (entry == null) return null;
        using var s = entry.Open();
        using var r = new StreamReader(s, System.Text.Encoding.UTF8, true);
        return r.ReadToEnd();
    }
}
