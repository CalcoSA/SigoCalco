using System.Text.Json;
using System.Text.RegularExpressions;
using Meetings.Domain.Exceptions;

namespace Meetings.Application.Services;

public sealed class TableSectionValidator : ISectionContentValidator
{
    public string ContentType => "TABLA";

    public void ValidateConfiguration(JsonElement? configuration)
    {
        // Historical null configurations remain placeholders; no columns are inferred.
        if (!SectionJsonValidator.HasValue(configuration)) return;
        var config = configuration!.Value;
        if (config.ValueKind != JsonValueKind.Object ||
            !config.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array ||
            columns.GetArrayLength() is < 1 or > 100)
            throw MeetingsRequestException.Invalid("TABLA requiere columns con entre 1 y 100 columnas.");
        if (config.EnumerateObject().Any(p => p.Name != "columns"))
            throw MeetingsRequestException.Invalid("Propiedad de configuración de TABLA no admitida.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in columns.EnumerateArray())
        {
            if (column.ValueKind != JsonValueKind.Object ||
                !column.TryGetProperty("key", out var key) || key.ValueKind != JsonValueKind.String ||
                !Regex.IsMatch(key.GetString()!, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z") || !keys.Add(key.GetString()!) ||
                !column.TryGetProperty("label", out var label) || label.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(label.GetString()) || label.GetString()!.Length > 200)
                throw MeetingsRequestException.Invalid("Columna de TABLA inválida: revise key única de hasta 64 caracteres y label no vacío de hasta 200 caracteres.");
            if (column.EnumerateObject().Any(p => p.Name is not ("key" or "label")))
                throw MeetingsRequestException.Invalid("Propiedad de columna de TABLA no admitida.");
        }
    }

    public void ValidateContent(JsonElement? configuration, JsonElement? content, bool required)
    {
        ValidateConfiguration(configuration);
        if (!SectionJsonValidator.HasValue(configuration))
        {
            if (required || SectionJsonValidator.HasValue(content))
                throw MeetingsRequestException.Invalid("TABLA sin configuración solo admite contenido nulo y opcional. Cree una nueva versión con columns para diligenciarla.");
            return;
        }
        if (!SectionJsonValidator.HasValue(content))
        {
            if (required) throw MeetingsRequestException.Invalid("TABLA requiere al menos una fila válida.");
            return;
        }
        var rows = content!.Value;
        if (rows.ValueKind != JsonValueKind.Array)
            throw MeetingsRequestException.Invalid("contentJson de TABLA debe ser un arreglo de filas.");
        if (required && rows.GetArrayLength() == 0)
            throw MeetingsRequestException.Invalid("TABLA requiere al menos una fila válida.");
        var keys = configuration!.Value.GetProperty("columns").EnumerateArray()
            .Select(c => c.GetProperty("key").GetString()!).ToHashSet(StringComparer.Ordinal);
        var index = 0;
        foreach (var row in rows.EnumerateArray())
        {
            index++;
            if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Count() != keys.Count ||
                row.EnumerateObject().Any(p => !keys.Contains(p.Name)) ||
                keys.Any(key => !row.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String))
                throw MeetingsRequestException.Invalid($"La fila {index} de TABLA debe contener exactamente las columnas configuradas, con celdas de texto.");
            if (row.EnumerateObject().All(p => string.IsNullOrWhiteSpace(p.Value.GetString())))
                throw MeetingsRequestException.Invalid($"La fila {index} de TABLA no puede estar completamente vacía.");
        }
    }
}
