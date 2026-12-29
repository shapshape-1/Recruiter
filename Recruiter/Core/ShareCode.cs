using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Recruiter.Core;

public sealed record SharedContact(string Player, DateTime LastContactUtc, bool DoNotContact);

/// <summary>
/// Packs who was contacted into text that can be pasted to another officer. Conversations are never included.
/// </summary>
public static class ShareCode
{
    private const string Prefix = "RECRUITER1:";
    private const int MaxTextLength = 8_000_000;
    private const int MaxJsonBytes = 20_000_000;

    public static string Create(IEnumerable<SharedContact> contacts)
    {
        using var output = new MemoryStream();
        using (var zip = new GZipStream(output, CompressionLevel.SmallestSize))
            JsonSerializer.Serialize(zip, contacts);
        return Prefix + Convert.ToBase64String(output.ToArray());
    }

    /// <summary>Reads a code from someone else, so anything unexpected is refused.</summary>
    public static bool TryRead(string text, out List<SharedContact> contacts)
    {
        contacts = [];
        text = text.Trim();
        if (!text.StartsWith(Prefix, StringComparison.Ordinal) || text.Length > MaxTextLength)
            return false;

        try
        {
            using var zip = new GZipStream(new MemoryStream(Convert.FromBase64String(text[Prefix.Length..])), CompressionMode.Decompress);
            using var json = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = zip.Read(buffer)) > 0;)
            {
                if (json.Length + read > MaxJsonBytes)
                    return false;
                json.Write(buffer, 0, read);
            }

            contacts = (JsonSerializer.Deserialize<List<SharedContact?>>(json.ToArray()) ?? [])
                .OfType<SharedContact>().Where(c => IsPlayer(c.Player)).ToList();
            return true;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or JsonException or IOException)
        {
            return false;
        }
    }

    private static bool IsPlayer(string? key) =>
        key is { Length: > 4 and < 60 } && key.Count(c => c == '@') == 1 && !key.Any(char.IsControl);
}
