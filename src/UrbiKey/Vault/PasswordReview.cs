namespace UrbiKey.Vault;

public enum Problem
{
    Weak,
    Repeated,
    Old,
}

public sealed record ReviewItem(Entry Entry, Problem Problem, string Detail);

/// <summary>Revisa las claves: débiles, repetidas o viejas. Nunca muestra la clave.</summary>
public static class PasswordReview
{
    public const int MinLength = 12;
    public const int MinKinds = 3;
    public const int OldDays = 180;

    public static List<ReviewItem> Run(VaultData data, DateTimeOffset now)
    {
        var items = new List<ReviewItem>();

        foreach (var e in data.Entries)
        {
            if (WeakReason(e.Secret) is { } why)
            {
                items.Add(new ReviewItem(e, Problem.Weak, why));
            }
        }

        foreach (var group in data.Entries.Where(e => e.Secret.Length > 0).GroupBy(e => e.Secret, StringComparer.Ordinal))
        {
            var list = group.ToList();
            if (list.Count < 2)
            {
                continue;
            }
            foreach (var e in list)
            {
                var others = string.Join(", ", list.Where(o => !ReferenceEquals(o, e)).Select(o => o.Name));
                items.Add(new ReviewItem(e, Problem.Repeated, $"igual a: {others}"));
            }
        }

        foreach (var e in data.Entries)
        {
            var date = e.SecretDate;
            if (date == default)
            {
                continue;
            }
            var days = (int)(now - date).TotalDays;
            if (days >= OldDays)
            {
                items.Add(new ReviewItem(e, Problem.Old, $"{days} días sin cambiar"));
            }
        }

        return [.. items.OrderBy(i => i.Problem).ThenBy(i => i.Entry.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Null si la clave está bien.</summary>
    public static string? WeakReason(string secret)
    {
        if (secret.Length < MinLength)
        {
            return $"muy corta ({secret.Length} de {MinLength} caracteres)";
        }
        var kinds = 0;
        if (secret.Any(char.IsLower)) kinds++;
        if (secret.Any(char.IsUpper)) kinds++;
        if (secret.Any(char.IsDigit)) kinds++;
        if (secret.Any(c => !char.IsLetterOrDigit(c))) kinds++;
        return kinds < MinKinds
            ? "le faltan tipos de letra (minúscula, mayúscula, número, símbolo)"
            : null;
    }
}
