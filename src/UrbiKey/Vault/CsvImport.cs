using System.Text;

namespace UrbiKey.Vault;

public enum CsvFormat
{
    /// <summary>La plantilla de UrbiKey: nombre, grupo, usuario, correo, clave, web, notas.</summary>
    Template,

    /// <summary>El archivo que exportan Chrome, Edge o Firefox.</summary>
    Browser,
}

/// <summary>Una credencial leída del CSV. <c>Row</c> es la fila como la muestra Excel (la de títulos es la 1); 0 en el del navegador.</summary>
public sealed record CsvRow(int Row, Entry Entry);

/// <summary>Lo que salió del archivo: las filas buenas y los problemas. Un problema nunca muestra una clave.</summary>
public sealed record CsvImportResult(CsvFormat Format, List<CsvRow> Rows, List<string> Problems);

/// <summary>
/// Lee un CSV para importar: la plantilla de UrbiKey o el que exportan los navegadores.
/// Acepta ',' o ';' (Excel en español usa ';'), una primera línea "sep=;", y texto en UTF-8 o en
/// Windows-1252 (el "CSV" normal de Excel, que no es UTF-8).
/// </summary>
public static class CsvImport
{
    public const string TemplateFileName = "plantilla_urbikey.csv";
    public static readonly string[] TemplateColumns = ["nombre", "grupo", "usuario", "correo", "clave", "web", "notas"];

    // Nombres de columna ya sin tildes ni mayúsculas (ver VaultData.Normalize).
    private static readonly string[] NameCols = ["nombre", "name", "titulo", "title"];
    private static readonly string[] GroupCols = ["grupo", "categoria", "category"];
    private static readonly string[] UserCols = ["usuario", "user", "username"];
    private static readonly string[] EmailCols = ["correo", "correo electronico", "email", "e-mail"];
    private static readonly string[] SecretCols = ["clave", "contrasena", "password"];
    private static readonly string[] UrlCols = ["web", "pagina web", "pagina", "url", "sitio"];
    private static readonly string[] NoteCols = ["notas", "nota", "notes", "note"];
    private static readonly string[] BrowserSecretCols = ["password", "login_password"];

    /// <summary>Caracteres 0x80-0x9F de Windows-1252; el resto de bytes coincide con Latin-1.</summary>
    internal const string Cp1252High =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F" +
        "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Contenido de la plantilla vacía: solo la fila de títulos.</summary>
    public static string TemplateText(char separator) => string.Join(separator, TemplateColumns) + "\r\n";

    public static CsvImportResult Parse(byte[] bytes)
    {
        var (text, separator) = Prepare(Decode(bytes));
        var rows = BrowserCsv.ReadRows(text, separator);
        if (rows.Count == 0)
        {
            throw new UrbiException("El archivo está vacío.");
        }

        var header = rows[0].Select(VaultData.Normalize).ToList();
        if (Col(header, ["nombre", "clave", "contrasena"]) is not null)
        {
            return ParseTemplate(rows, header);
        }
        if (Col(header, BrowserSecretCols) is not null)
        {
            var entries = BrowserCsv.Parse(text, separator);
            return new CsvImportResult(CsvFormat.Browser, [.. entries.Select(e => new CsvRow(0, e))], []);
        }
        throw new UrbiException(
            "No reconozco el archivo. La primera fila debe tener los títulos de la plantilla " +
            $"({string.Join(", ", TemplateColumns)}) o ser un archivo exportado de Chrome, Edge o Firefox.");
    }

    /// <summary>UTF-8 (con o sin BOM). Si no es UTF-8 válido, es el CSV de Excel en Windows-1252.</summary>
    public static string Decode(byte[] bytes)
    {
        try
        {
            return StrictUtf8.GetString(bytes).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            var chars = new char[bytes.Length];
            for (var i = 0; i < bytes.Length; i++)
            {
                var b = bytes[i];
                chars[i] = b is >= 0x80 and <= 0x9F ? Cp1252High[b - 0x80] : (char)b;
            }
            return new string(chars);
        }
    }

    /// <summary>Quita la línea "sep=;" si está, y si no, elige ';' o ',' según la fila de títulos.</summary>
    private static (string Text, char Separator) Prepare(string text)
    {
        var end = text.IndexOf('\n');
        var first = (end < 0 ? text : text[..end]).TrimEnd('\r');
        if (first.Length == 5 && first.StartsWith("sep=", StringComparison.OrdinalIgnoreCase))
        {
            return (end < 0 ? "" : text[(end + 1)..], first[4]);
        }
        var separator = first.Count(c => c == ';') > first.Count(c => c == ',') ? ';' : ',';
        return (text, separator);
    }

    private static CsvImportResult ParseTemplate(List<List<string>> rows, List<string> header)
    {
        var problems = new List<string>();
        var name = Col(header, NameCols);
        var secret = Col(header, SecretCols);
        if (name is null)
        {
            problems.Add("Falta la columna 'nombre' en la fila de títulos.");
        }
        if (secret is null)
        {
            problems.Add("Falta la columna 'clave' en la fila de títulos.");
        }
        if (name is null || secret is null)
        {
            return new CsvImportResult(CsvFormat.Template, [], problems);
        }

        var columns = new TemplateColumnsFound(name.Value, secret.Value, Col(header, GroupCols), Col(header, UserCols),
            Col(header, EmailCols), Col(header, UrlCols), Col(header, NoteCols));
        var result = new List<CsvRow>();
        var firstRowOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var now = DateTimeOffset.Now;
        for (var i = 1; i < rows.Count; i++)
        {
            if (rows[i].All(string.IsNullOrWhiteSpace))
            {
                continue; // fila vacía (Excel deja ";;;;;;")
            }
            if (ReadTemplateRow(rows[i], i + 1, columns, firstRowOf, problems, now) is { } entry)
            {
                result.Add(new CsvRow(i + 1, entry));
            }
        }
        if (result.Count == 0 && problems.Count == 0)
        {
            problems.Add("El archivo no tiene credenciales: solo la fila de títulos.");
        }
        return new CsvImportResult(CsvFormat.Template, result, problems);
    }

    private sealed record TemplateColumnsFound(int Name, int Secret, int? Group, int? User, int? Email, int? Url, int? Notes);

    /// <summary>Una fila de la plantilla. Si tiene problemas los agrega a la lista y devuelve null.</summary>
    private static Entry? ReadTemplateRow(List<string> row, int number, TemplateColumnsFound col,
        Dictionary<string, int> firstRowOf, List<string> problems, DateTimeOffset now)
    {
        var name = Text(row, col.Name);
        var label = name is null ? $"Fila {number}" : $"Fila {number} ({name})";
        var before = problems.Count;

        // La clave va tal cual: un espacio al inicio o al final puede ser parte de ella.
        var secret = col.Secret < row.Count ? row[col.Secret] : "";
        if (name is null)
        {
            problems.Add($"{label}: falta el nombre.");
        }
        else if (!firstRowOf.TryAdd(name, number))
        {
            problems.Add($"{label}: el nombre se repite (ya está en la fila {firstRowOf[name]}).");
        }
        if (string.IsNullOrWhiteSpace(secret))
        {
            problems.Add($"{label}: falta la clave.");
        }

        var email = Text(row, col.Email);
        var cleanEmail = email is null ? null : Validation.NormalizeEmail(email);
        if (email is not null && cleanEmail is null)
        {
            problems.Add($"{label}: el correo \"{email}\" no es válido.");
        }
        var url = Text(row, col.Url);
        var cleanUrl = url is null ? null : Validation.NormalizeUrl(url);
        if (url is not null && cleanUrl is null)
        {
            problems.Add($"{label}: la página web \"{url}\" no es válida.");
        }

        if (problems.Count > before)
        {
            return null;
        }
        return new Entry
        {
            Name = name!,
            Category = Text(row, col.Group),
            User = Text(row, col.User),
            Email = cleanEmail,
            Secret = secret,
            Url = cleanUrl,
            Notes = Text(row, col.Notes),
            Created = now,
            Updated = now,
            SecretChanged = now,
        };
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

    private static string? Text(List<string> row, int? col) =>
        col is { } i && i < row.Count && row[i].Trim() is { Length: > 0 } v ? v : null;
}
