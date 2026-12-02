using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Meetings.Application.Dtos;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Meetings.Test;

public sealed class TableListActaTests
{
    private static JsonElement Json(string text) => TableListValidationTests.Json(text);
    private static async Task<CreatedTemplateWithVersionDto> Template(HttpClient client, string type, JsonElement? config, bool required)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/templates/with-version",
            new CreateTemplateWithVersionDto(1, "Contenido " + type, "GLOBAL", null, [new("Detalle", type, 1, required, config)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadResultAsync<CreatedTemplateWithVersionDto>())!;
    }
    [Theory]
    [InlineData("TABLA", "BULLET")]
    [InlineData("LISTA", "BULLET")]
    [InlineData("LISTA", "NUMBERED")]
    public async Task Creates_edits_and_preserves_original_version_and_atomic_errors(string type, string mode)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        await MyActasTests.Prepare(factory, client);
        var config = type == "TABLA" ? TableListValidationTests.TableConfig : JsonSerializer.SerializeToElement(new { mode });
        var template = await Template(client, type, config, true);
        var section = template.Sections.Single().TemplateSectionId;
        var content = type == "TABLA" ? Json("""[{"actividad":"  Uno  ","responsable":"Tecnología"},{"actividad":"Dos","responsable":""}]""")
            : Json("""["  Uno  ","Dos"]""");
        var input = new CreateActaDto(template.TemplateVersionId, "Acta dinámica", [new(section, content)], [], null);
        var created = await MyActasTests.Create(client, input);
        var url = $"/api/v1/actas/{created.ActaId}";
        var detail = (await client.GetResultAsync<ActaDetailDto>(url))!;
        Assert.Equal(content.GetRawText(), detail.Sections.Single().ContentJson!.Value.GetRawText());
        Assert.Equal(config.GetRawText(), detail.Sections.Single().ConfigurationJson!.Value.GetRawText());
        var before = (await client.GetResultAsync<TemplateVersionDetailDto>($"/api/v1/template-versions/{template.TemplateVersionId}"))!;
        using var next = await client.PostAsJsonAsync($"/api/v1/templates/{template.TemplateId}/versions",
            new CreateTemplateVersionDto([new("Nueva versión", "TEXTO", 1, false, null)]));
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        var editedContent = type == "TABLA" ? Json("""[{"responsable":"Operaciones","actividad":"Modificada"}]""") : Json("""["Dos","Uno","Tres"]""");
        using var edit = await client.PutAsJsonAsync(url, new UpdateActaDto("Editada", ActaApiTests.EditDate, [new(section, editedContent)]));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var edited = (await edit.Content.ReadResultAsync<ActaDetailDto>())!;
        Assert.Equal(template.TemplateVersionId, edited.TemplateVersionId);
        Assert.Equal(editedContent.GetRawText(), edited.Sections.Single().ContentJson!.Value.GetRawText());
        var after = (await client.GetResultAsync<TemplateVersionDetailDto>($"/api/v1/template-versions/{template.TemplateVersionId}"))!;
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
        foreach (var invalid in new[] { Json("[]"), Json("[null]"), Json("{}") })
        {
            await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input with { Sections = [new(section, invalid)] }), HttpStatusCode.BadRequest);
            await ActaApiTests.AssertFailure(await client.PutAsJsonAsync(url, new UpdateActaDto("No guardar", ActaApiTests.EditDate, [new(section, invalid)])), HttpStatusCode.BadRequest);
        }
        Assert.Equal(JsonSerializer.Serialize(edited), JsonSerializer.Serialize(await client.GetResultAsync<ActaDetailDto>(url)));
        using var scope = factory.Services.CreateScope();
        Assert.Single(await scope.ServiceProvider.GetRequiredService<MeetingsDbContext>().Set<Acta>().ToArrayAsync());
    }

    [Theory]
    [InlineData("TABLA")] [InlineData("LISTA")]
    public async Task Historical_null_placeholders_remain_readable_editable_and_unchanged(string type)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        await MyActasTests.Prepare(factory, client);
        var template = await Template(client, type, null, false);
        var input = new CreateActaDto(template.TemplateVersionId, "Histórica", [], [], null);
        var created = await MyActasTests.Create(client, input);
        var url = $"/api/v1/actas/{created.ActaId}";
        var before = (await client.GetResultAsync<ActaDetailDto>(url))!;
        Assert.Null(before.Sections.Single().ConfigurationJson); Assert.Null(before.Sections.Single().ContentJson);
        using var next = await client.PostAsJsonAsync($"/api/v1/templates/{template.TemplateId}/versions", new CreateTemplateVersionDto(
            [new("Configurada", type, 1, false, type == "TABLA" ? TableListValidationTests.TableConfig : Json("""{"mode":"BULLET"}"""))]));
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        using var edit = await client.PutAsJsonAsync(url, new UpdateActaDto("Título histórico editado", ActaApiTests.EditDate, [new(template.Sections[0].TemplateSectionId, null)]));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var after = (await edit.Content.ReadResultAsync<ActaDetailDto>())!;
        Assert.Equal(template.TemplateVersionId, after.TemplateVersionId);
        Assert.Null(after.Sections.Single().ConfigurationJson); Assert.Null(after.Sections.Single().ContentJson);
        await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input with { Sections = [new(template.Sections[0].TemplateSectionId, Json("[]"))] }), HttpStatusCode.BadRequest);
        var original = (await client.GetResultAsync<TemplateVersionDetailDto>($"/api/v1/template-versions/{template.TemplateVersionId}"))!;
        Assert.Null(original.Sections.Single().ConfigurationJson);
    }
}
