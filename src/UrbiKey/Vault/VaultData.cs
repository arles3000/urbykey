using System.Text.Json.Serialization;

namespace UrbiKey.Vault;

/// <summary>Todo lo que va dentro del archivo, siempre cifrado.</summary>
public sealed class VaultData
{
    public int Version { get; set; } = 1;

    /// <summary>Secreto TOTP en Base32. Null = sin código del celular.</summary>
    public string? TotpSecret { get; set; }

    public List<Entry> Entries { get; set; } = [];

    public Entry? Find(string name) =>
        Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
}

public sealed class Entry
{
    public string Name { get; set; } = "";
    public string? User { get; set; }
    public string Secret { get; set; } = "";
    public string? Url { get; set; }
    public string? Notes { get; set; }
    public DateTimeOffset Created { get; set; }
    public DateTimeOffset Updated { get; set; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VaultData))]
internal sealed partial class VaultJsonContext : JsonSerializerContext;
