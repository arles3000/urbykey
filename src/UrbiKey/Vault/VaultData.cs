using System.Text.Json.Serialization;

namespace UrbiKey.Vault;

/// <summary>Todo lo que va dentro del archivo, siempre cifrado.</summary>
public sealed class VaultData
{
    public int Version { get; set; } = 1;

    /// <summary>Secreto TOTP en Base32. Null = sin código del celular.</summary>
    public string? TotpSecret { get; set; }

    /// <summary>SHA-256 de los códigos de rescate que quedan sin usar.</summary>
    public List<string> RecoveryCodeHashes { get; set; } = [];

    public List<Entry> Entries { get; set; } = [];

    public Entry? Find(string name) =>
        Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Las más usadas primero; luego la última usada; luego por nombre.</summary>
    public List<Entry> Ordered() =>
        [.. Entries
            .OrderByDescending(e => e.UseCount)
            .ThenByDescending(e => e.LastUsed ?? DateTimeOffset.MinValue)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Busca el texto en nombre, usuario, correo, web y notas (sin importar mayúsculas ni tildes). Nunca en la clave.</summary>
    public List<Entry> Search(string text)
    {
        var needle = Normalize(text);
        return [.. Ordered().Where(e =>
            Normalize(e.Name).Contains(needle)
            || Normalize(e.User).Contains(needle)
            || Normalize(e.Email).Contains(needle)
            || Normalize(e.Url).Contains(needle)
            || Normalize(e.Notes).Contains(needle))];
    }

    private static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return "";
        }
        // Mapa propio: el .exe usa InvariantGlobalization y no depende de tablas del sistema.
        return string.Concat(s.Trim().ToLowerInvariant().Select(c => c switch
        {
            'á' or 'à' or 'ä' or 'â' => 'a',
            'é' or 'è' or 'ë' or 'ê' => 'e',
            'í' or 'ì' or 'ï' or 'î' => 'i',
            'ó' or 'ò' or 'ö' or 'ô' => 'o',
            'ú' or 'ù' or 'ü' or 'û' => 'u',
            'ñ' => 'n',
            _ => c,
        }));
    }
}

public sealed class Entry
{
    public string Name { get; set; } = "";
    public string? User { get; set; }
    public string? Email { get; set; }
    public string Secret { get; set; } = "";
    public string? Url { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }

    /// <summary>Veces que se copió o se vio la clave. Ordena la lista.</summary>
    public int UseCount { get; set; }
    public DateTimeOffset? LastUsed { get; set; }

    public void MarkUsed()
    {
        UseCount++;
        LastUsed = DateTimeOffset.Now;
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VaultData))]
internal sealed partial class VaultJsonContext : JsonSerializerContext;
