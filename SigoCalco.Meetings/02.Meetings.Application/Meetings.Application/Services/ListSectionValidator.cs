using System.Text.Json;
using Meetings.Domain.Exceptions;

namespace Meetings.Application.Services;

public sealed class ListSectionValidator : ISectionContentValidator
{
    public string ContentType => "LISTA";

    public void ValidateConfiguration(JsonElement? configuration)
    {
        // Preserve historical placeholders without inventing a default presentation mode.
        if (!SectionJsonValidator.HasValue(configuration)) return;
        var config = configuration!.Value;
        if (config.ValueKind != JsonValueKind.Object ||
            !config.TryGetProperty("mode", out var mode) || mode.ValueKind != JsonValueKind.String ||
            mode.GetString() is not ("BULLET" or "NUMBERED"))
            throw MeetingsRequestException.Invalid("LISTA requiere mode BULLET o NUMBERED.");
        if (config.EnumerateObject().Any(p => p.Name != "mode"))
            throw MeetingsRequestException.Invalid("Propiedad de configuración de LISTA no admitida.");
    }

    public void ValidateContent(JsonElement? configuration, JsonElement? content, bool required)
    {
        ValidateConfiguration(configuration);
        if (!SectionJsonValidator.HasValue(configuration))
        {
            if (required || SectionJsonValidator.HasValue(content))
                throw MeetingsRequestException.Invalid("LISTA sin configuración solo admite contenido nulo y opcional. Cree una nueva versión con mode para diligenciarla.");
            return;
        }
        if (!SectionJsonValidator.HasValue(content))
        {
            if (required) throw MeetingsRequestException.Invalid("LISTA requiere al menos un elemento válido.");
            return;
        }
        var items = content!.Value;
        if (items.ValueKind != JsonValueKind.Array)
            throw MeetingsRequestException.Invalid("contentJson de LISTA debe ser un arreglo de textos.");
        if (required && items.GetArrayLength() == 0)
            throw MeetingsRequestException.Invalid("LISTA requiere al menos un elemento válido.");
        var index = 0;
        foreach (var item in items.EnumerateArray())
        {
            index++;
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                throw MeetingsRequestException.Invalid($"El elemento {index} de LISTA debe ser un texto no vacío.");
        }
    }
}
