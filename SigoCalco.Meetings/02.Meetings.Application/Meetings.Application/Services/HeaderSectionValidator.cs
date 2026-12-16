using Meetings.Domain.Exceptions;
using System.Text.Json;

namespace Meetings.Application.Services;

public sealed class HeaderSectionValidator : ISectionContentValidator
{
    public string ContentType => "ENCABEZADO";

    public void ValidateConfiguration(JsonElement? configuration)
    {
        if (!SectionJsonValidator.HasValue(configuration))
        {
            throw MeetingsRequestException.Invalid("ENCABEZADO requiere una configuración.");
        }

        var config = configuration!.Value;

        if (config.ValueKind != JsonValueKind.Object)
        {
            throw MeetingsRequestException.Invalid("La configuración de ENCABEZADO debe ser un objeto JSON.");
        }

        if (config.EnumerateObject().Any(p => p.Name is not ("macroprocess" or "code")))
        {
            throw MeetingsRequestException.Invalid("ENCABEZADO solo admite macroprocess y code.");
        }

        ValidateRequiredString(config, "macroprocess", 200, "El macroproceso");
        ValidateRequiredString(config, "code", 50, "El código documental");
    }

    public void ValidateContent(JsonElement? configuration, JsonElement? content, bool required)
    {
        ValidateConfiguration(configuration);

        if (required)
        {
            throw MeetingsRequestException.Invalid("ENCABEZADO no admite isRequired=true.");
        }

        if (SectionJsonValidator.HasValue(content))
        {
            throw MeetingsRequestException.Invalid("El encabezado no puede modificarse al diligenciar el acta.");
        }
    }

    private static void ValidateRequiredString(JsonElement configuration, string property, int maxLength, string fieldName)
    {
        if (!configuration.TryGetProperty(property, out var value) || value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()) || value.GetString()!.Length > maxLength)
        {
            throw MeetingsRequestException.Invalid($"{fieldName} es obligatorio y debe tener máximo " + $"{maxLength} caracteres.");
        }
    }
}