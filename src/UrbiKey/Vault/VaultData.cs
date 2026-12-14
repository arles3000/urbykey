using System.Text.Json.Serialization;

namespace UrbiKey.Vault;

/// <summary>Todo lo que va dentro del archivo, siempre cifrado.</summary>
public sealed class VaultData
{
    public int Version { get; set; } = 1;

    /// <summary>Secreto TOTP en Base32. Null = sin código del celular.</summary>
    public string? TotpSecret { get; set; }

    /// <summary>Paso de 30 s del último código del celular aceptado. Ese código y los anteriores ya no sirven.</summary>
    public long? TotpLastStep { get; set; }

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
            || Normalize(e.Notes).Contains(needle)
            || Normalize(e.Category).Contains(needle))];
    }

    /// <summary>Categorías usadas, sin repetir, en orden alfabético.</summary>
    public List<string> Categories() =>
        [.. Entries.Select(e => e.Category)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

    public List<Entry> InCategory(string? category) =>
        [.. Ordered().Where(e => string.Equals(e.Category, category, StringComparison.OrdinalIgnoreCase))];

    /// <summary>Si el nombre ya existe, le agrega (2), (3)...</summary>
    public string UniqueName(string name)
    {
        if (Find(name) is null)
        {
            return name;
        }
        for (var i = 2; ; i++)
        {
            var candidate = $"{name} ({i})";
            if (Find(candidate) is null)
            {
                return candidate;
            }
        }
    }

    internal static string Normalize(string? s)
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

    /// <summary>Grupo opcional: Trabajo, Bancos, VPN...</summary>
    public string? Category { get; set; }

    /// <summary>Cuándo se puso la clave actual. Sirve para avisar de claves viejas.</summary>
    public DateTimeOffset? SecretChanged { get; set; }

    /// <summary>Claves anteriores, la más reciente primero. Máximo 3.</summary>
    public List<OldSecret> History { get; set; } = [];

    public const int MaxHistory = 3;

    public DateTimeOffset SecretDate => SecretChanged ?? (Created == default ? Updated : Created);

    /// <summary>Pone una clave nueva y guarda la anterior en el historial. Si es la misma, no hace nada.</summary>
    public void ChangeSecret(string newSecret)
    {
        if (string.Equals(newSecret, Secret, StringComparison.Ordinal))
        {
            return;
        }
        if (Secret.Length > 0)
        {
            History.Insert(0, new OldSecret { Secret = Secret, Until = DateTimeOffset.Now });
            if (History.Count > MaxHistory)
            {
                History.RemoveRange(MaxHistory, History.Count - MaxHistory);
            }
        }
        Secret = newSecret;
        SecretChanged = DateTimeOffset.Now;
    }
}

public sealed class OldSecret
{
    public string Secret { get; set; } = "";

    /// <summary>Hasta cuándo fue la clave en uso.</summary>
    public DateTimeOffset Until { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VaultData))]
internal sealed partial class VaultJsonContext : JsonSerializerContext;
