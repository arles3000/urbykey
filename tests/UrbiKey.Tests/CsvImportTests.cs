using System.Text;
using UrbiKey.Vault;

namespace UrbiKey.Tests;

public class CsvImportTests
{
    private static byte[] Utf8(string text, bool bom = false) =>
        bom ? [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)] : Encoding.UTF8.GetBytes(text);

    [Fact]
    public void Template_with_semicolons_and_bom()
    {
        var result = CsvImport.Parse(Utf8(
            "nombre;grupo;usuario;correo;clave;web;notas\r\n" +
            "banco;Bancos;maria;maria@correo.com;B4nco#Clave;banco.test;cuenta de ahorros\r\n" +
            "vpn;Trabajo;mlopez;;V#pn-2026;;\r\n", bom: true));

        Assert.Equal(CsvFormat.Template, result.Format);
        Assert.Empty(result.Problems);
        Assert.Equal(2, result.Rows.Count);
        var (row, banco) = result.Rows[0];
        Assert.Equal(2, row);
        Assert.Equal("banco", banco.Name);
        Assert.Equal("Bancos", banco.Category);
        Assert.Equal("maria", banco.User);
        Assert.Equal("maria@correo.com", banco.Email);
        Assert.Equal("B4nco#Clave", banco.Secret);
        Assert.Equal("https://banco.test/", banco.Url);
        Assert.Equal("cuenta de ahorros", banco.Notes);
        Assert.Null(result.Rows[1].Entry.Email);
        Assert.Null(result.Rows[1].Entry.Url);
    }

    [Fact]
    public void Template_with_commas_quotes_and_accents_in_titles()
    {
        var result = CsvImport.Parse(Utf8(
            "Nombre,Contraseña,Página web,Notas\n" +
            "\"Banco, S.A.\",\"con \"\"comillas\"\"\",banco.test,\"línea1\nlínea2\"\n"));

        Assert.Empty(result.Problems);
        var e = Assert.Single(result.Rows).Entry;
        Assert.Equal("Banco, S.A.", e.Name);
        Assert.Equal("con \"comillas\"", e.Secret);
        Assert.Equal("https://banco.test/", e.Url);
        Assert.Equal("línea1\nlínea2", e.Notes);
    }

    [Fact]
    public void Excel_ansi_csv_keeps_accents()
    {
        // "CSV (delimitado por comas)" de Excel en español: Windows-1252, no UTF-8. 0x80 es el euro.
        byte[] bytes = [.. Encoding.Latin1.GetBytes("nombre;clave;notas\r\nJosé;Clave"), 0x80, .. Encoding.Latin1.GetBytes(";año ñandú\r\n")];

        var e = Assert.Single(CsvImport.Parse(bytes).Rows).Entry;

        Assert.Equal("José", e.Name);
        Assert.Equal("Clave€", e.Secret);
        Assert.Equal("año ñandú", e.Notes);
    }

    [Fact]
    public void Windows_1252_table_covers_0x80_to_0x9F()
    {
        Assert.Equal(32, CsvImport.Cp1252High.Length);
        Assert.Equal('€', CsvImport.Cp1252High[0]);
        Assert.Equal('Ÿ', CsvImport.Cp1252High[31]);
    }

    [Fact]
    public void Sep_line_sets_the_separator()
    {
        var e = Assert.Single(CsvImport.Parse(Utf8("sep=;\r\nnombre;clave;notas\r\nx;y;uno, dos\r\n")).Rows).Entry;

        Assert.Equal("x", e.Name);
        Assert.Equal("uno, dos", e.Notes);
    }

    [Fact]
    public void Secret_keeps_its_spaces_and_blank_rows_are_skipped()
    {
        var result = CsvImport.Parse(Utf8("nombre;clave\r\n;;\r\nwifi; casa 2026 \r\n;\r\n"));

        Assert.Empty(result.Problems);
        var (row, e) = Assert.Single(result.Rows);
        Assert.Equal(3, row);
        Assert.Equal(" casa 2026 ", e.Secret);
    }

    [Fact]
    public void Problems_name_the_row_and_never_the_secret()
    {
        var result = CsvImport.Parse(Utf8(
            "nombre;correo;clave;web\r\n" +
            ";;Secreta#1;\r\n" +              // fila 2: sin nombre
            "correo;;;\r\n" +                 // fila 3: sin clave
            "banco;maria@@x;Secreta#3;\r\n" + // fila 4: correo malo
            "vpn;;Secreta#4;no es web\r\n" +  // fila 5: web mala
            "wifi;;Secreta#5;\r\n" +
            "WIFI;;Secreta#6;\r\n"));         // fila 7: nombre repetido

        Assert.Equal(["wifi"], result.Rows.Select(r => r.Entry.Name));
        Assert.Equal(5, result.Problems.Count);
        Assert.Contains("Fila 2: falta el nombre.", result.Problems);
        Assert.Contains("Fila 3 (correo): falta la clave.", result.Problems);
        Assert.Contains(result.Problems, p => p.StartsWith("Fila 4 (banco): el correo", StringComparison.Ordinal));
        Assert.Contains(result.Problems, p => p.StartsWith("Fila 5 (vpn): la página web", StringComparison.Ordinal));
        Assert.Contains("Fila 7 (WIFI): el nombre se repite (ya está en la fila 6).", result.Problems);
        Assert.DoesNotContain(result.Problems, p => p.Contains("Secreta#", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_columns_and_empty_template_are_problems()
    {
        var noSecret = CsvImport.Parse(Utf8("nombre;usuario\r\nbanco;maria\r\n"));
        Assert.Equal(["Falta la columna 'clave' en la fila de títulos."], noSecret.Problems);

        var onlyHeader = CsvImport.Parse(Utf8(CsvImport.TemplateText(';')));
        Assert.Equal(["El archivo no tiene credenciales: solo la fila de títulos."], onlyHeader.Problems);
    }

    [Fact]
    public void Template_text_is_the_title_row()
    {
        Assert.Equal("nombre;grupo;usuario;correo;clave;web;notas\r\n", CsvImport.TemplateText(';'));
        Assert.Equal("nombre,grupo,usuario,correo,clave,web,notas\r\n", CsvImport.TemplateText(','));
    }

    [Fact]
    public void Browser_csv_is_detected_even_with_semicolons()
    {
        var result = CsvImport.Parse(Utf8("name;url;username;password\r\ngithub.com;https://github.com;maria;Gh#1\r\n"));

        Assert.Equal(CsvFormat.Browser, result.Format);
        var e = Assert.Single(result.Rows).Entry;
        Assert.Equal("Gh#1", e.Secret);
        Assert.Equal("Navegador", e.Category);
    }

    [Fact]
    public void Unknown_csv_is_rejected()
    {
        Assert.Throws<UrbiException>(() => CsvImport.Parse(Utf8("producto;precio\r\npan;2000\r\n")));
        Assert.Throws<UrbiException>(() => CsvImport.Parse([]));
    }
}
