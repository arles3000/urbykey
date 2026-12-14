using System.Text;

namespace UrbiKey.Vault;

/// <summary>
/// Lee el archivo CSV que exportan Chrome, Edge, Brave y Firefox con las claves guardadas.
/// Chrome/Edge: name,url,username,password,note. Firefox: url,username,password,...
/// </summary>
public static class BrowserCsv
{
    private static readonly string[] NameCols = ["name", "title"];
    private static readonly string[] UrlCols = ["url", "login_uri", "origin"];
    private static readonly string[] UserCols = ["username", "login_username", "user"];
    private static readonly string[] PassCols = ["password", "login_password"];
    private static readonly string[] NoteCols = ["note", "notes", "comments"];

    public static List<Entry> Parse(string text, char separator = ',')
    {
        var rows = ReadRows(text.TrimStart('\uFEFF'), separator);
        if (rows.Count == 0)
        {
            throw new UrbiException("El archivo está vacío.");
        }

        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        var pass = Col(header, PassCols)
                   ?? throw new UrbiException("No es un archivo de claves de navegador: falta la columna 'password'.");
        var name = Col(header, NameCols);
        var url = Col(header, UrlCols);
        var user = Col(header, UserCols);
        var note = Col(header, NoteCols);

        var now = DateTimeOffset.Now;
        var entries = new List<Entry>();
        foreach (var row in rows.Skip(1))
        {
            var secret = Get(row, pass);
            if (string.IsNullOrEmpty(secret))
            {
                continue;
            }
            var rawUrl = Get(row, url);
            var cleanUrl = rawUrl is null ? null : Validation.NormalizeUrl(rawUrl);
            var login = Get(row, user);
            entries.Add(new Entry
            {
                Name = Get(row, name) ?? HostOf(cleanUrl) ?? login ?? "sin nombre",
                Url = cleanUrl,
                User = login,
                Email = login is null ? null : Validation.NormalizeEmail(login),
                Secret = secret,
                Notes = Get(row, note),
                Category = "Navegador",
                Created = now,
                Updated = now,
                SecretChanged = now,
            });
        }
        return entries;
    }

    private static int? Col(List<string> header, string[] names)
    {
        foreach (var n in names)
        {
            var i = header.IndexOf(n);
            if (i >= 0)
            {
                return i;
            }
        }
        return null;
    }

    private static string? Get(List<string> row, int? col) =>
        col is { } i && i < row.Count && row[i].Trim() is { Length: > 0 } v ? v : null;

    private static string? HostOf(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out var u)
            ? (u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host)
            : null;

    /// <summary>CSV con comillas, separador (',' o ';') y saltos de línea dentro de comillas.</summary>
    public static List<List<string>> ReadRows(string text, char separator = ',')
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    field.Append(c);
                }
                continue;
            }

            switch (c)
            {
                case '"':
                    quoted = true;
                    break;
                case var sep when sep == separator:
                    row.Add(field.ToString());
                    field.Clear();
                    break;
                case '\r':
                    break;
                case '\n':
                    row.Add(field.ToString());
                    field.Clear();
                    AddRow(rows, row);
                    row = [];
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }
        row.Add(field.ToString());
        AddRow(rows, row);
        return rows;
    }

    private static void AddRow(List<List<string>> rows, List<string> row)
    {
        if (row.Count > 1 || (row.Count == 1 && row[0].Length > 0))
        {
            rows.Add(row);
        }
    }
}
