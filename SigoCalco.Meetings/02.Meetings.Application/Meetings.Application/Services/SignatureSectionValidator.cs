using System.Text.RegularExpressions;
using Meetings.Domain.Exceptions;
using System.Text.Json;

namespace Meetings.Application.Services;

public sealed class SignatureSectionValidator : ISectionContentValidator
{
    public string ContentType => "FIRMA";

    public void ValidateConfiguration(JsonElement? configuration)
    {
        if (!SectionJsonValidator.HasValue(configuration))
        {
            throw MeetingsRequestException.Invalid("FIRMA requiere una configuración.");
        }

        var config = configuration!.Value;

        if (config.ValueKind != JsonValueKind.Object)
        {
            throw MeetingsRequestException.Invalid("La configuración de FIRMA debe ser un objeto JSON.");
        }

        if (config.EnumerateObject().Any(p => p.Name is not ("columns" or "signers")))
        {
            throw MeetingsRequestException.Invalid("FIRMA solo admite columns y signers.");
        }

        if (!config.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Number || !columns.TryGetInt32(out var columnCount) || columnCount is < 1 or > 3)
        {
            throw MeetingsRequestException.Invalid("FIRMA requiere entre 1 y 3 columnas.");
        }

        if (!config.TryGetProperty("signers", out var signers) || signers.ValueKind != JsonValueKind.Array || signers.GetArrayLength() is < 1 or > 20)
        {
            throw MeetingsRequestException.Invalid("FIRMA requiere entre 1 y 20 firmantes.");
        }

        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var signer in signers.EnumerateArray())
        {
            if (signer.ValueKind != JsonValueKind.Object)
            {
                throw MeetingsRequestException.Invalid("Cada firmante debe ser un objeto JSON.");
            }

            if (signer.EnumerateObject().Any(p => p.Name is not ("key" or "label" or "required" or "requireName" or "requireIdentification")))
            {
                throw MeetingsRequestException.Invalid("El firmante contiene propiedades no permitidas.");
            }

            if (!signer.TryGetProperty("key", out var keyValue) || keyValue.ValueKind != JsonValueKind.String)
            {
                throw MeetingsRequestException.Invalid("Cada firmante requiere una clave.");
            }

            var key = keyValue.GetString()!;

            if (!Regex.IsMatch(key, @"\A[A-Za-z][A-Za-z0-9_]{0,63}\z"))
            {
                throw MeetingsRequestException.Invalid("La clave del firmante no es válida.");
            }

            if (!keys.Add(key))
            {
                throw MeetingsRequestException.Invalid($"La clave del firmante '{key}' está duplicada.");
            }

            if (!signer.TryGetProperty("label", out var label) || label.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(label.GetString()) || label.GetString()!.Length > 200)
            {
                throw MeetingsRequestException.Invalid("El nombre visible del firmante es obligatorio y debe tener máximo 200 caracteres.");
            }

            ValidateBoolean(signer, "required");
            ValidateBoolean(signer, "requireName");
            ValidateBoolean(signer, "requireIdentification");
        }
    }

    public void ValidateContent(JsonElement? configuration, JsonElement? content, bool required)
    {
        ValidateConfiguration(configuration);

        if (SectionJsonValidator.HasValue(content))
        {
            throw MeetingsRequestException.Invalid("La captura de firmas todavía no está habilitada.");
        }

        if (required)
        {
            throw MeetingsRequestException.Invalid("La validación de firmas obligatorias todavía no está habilitada.");
        }
    }

    private static void ValidateBoolean(JsonElement signer, string property)
    {
        if (!signer.TryGetProperty(property, out var value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw MeetingsRequestException.Invalid($"El firmante requiere '{property}' como valor booleano.");
        }
    }
}