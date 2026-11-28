using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Meetings.Application.Dtos;
using Meetings.Application.Services;
using Meetings.Domain.Exceptions;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Meetings.Test;

public sealed class UnicodeExceptionTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);
    private static StringContent Body(string value) => new(value, Encoding.UTF8, "application/json");

    [Theory]
    [InlineData("TEXTO", "{\"mode\":\"FIXED\",\"defaultText\":\"\\uD800\"}")]
    [InlineData("TEXTO", "{\"mode\":\"EDITABLE\",\"defaultText\":\"\\uDC00\"}")]
    [InlineData("FORMULARIO", "{\"fields\":[{\"key\":\"x\",\"label\":\"\\uD800\",\"type\":\"text\",\"required\":false}]}")]
    public async Task Invalid_configuration_is_400_without_partial_template_or_version(string type, string configuration)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var section = $$"""{"title":"Sección","contentType":"{{type}}","sortOrder":1,"isRequired":false,"configurationJson":{{configuration}}}""";
        using var failed = await client.PostAsync("/api/v1/templates/with-version", Body(
            $$"""{"actaTypeId":1,"name":"Unicode","scope":"GLOBAL","sections":[{{section}}]}"""));
        await ActaApiTests.AssertFailure(failed, HttpStatusCode.BadRequest);
        using (var scope = factory.Services.CreateScope())
            Assert.Empty(await scope.ServiceProvider.GetRequiredService<MeetingsDbContext>().Set<Template>().ToListAsync());

        using var created = await client.PostAsJsonAsync("/api/v1/templates", new CreateTemplateDto(1, "Unicode", "GLOBAL", null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var template = (await created.Content.ReadResultAsync<CreatedTemplateDto>())!;
        using var version = await client.PostAsync($"/api/v1/templates/{template.TemplateId}/versions", Body($$"""{"sections":[{{section}}]}"""));
        await ActaApiTests.AssertFailure(version, HttpStatusCode.BadRequest);
        using var check = factory.Services.CreateScope(); var db = check.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Empty(await db.Set<TemplateVersion>().ToListAsync()); Assert.Empty(await db.Set<TemplateSection>().ToListAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/templates")).StatusCode);
    }

    [Theory]
    [InlineData("SUBTITULO", "null")]
    [InlineData("TEXTO", "{\"mode\":\"EDITABLE\",\"defaultText\":\"Original\"}")]
    [InlineData("TEXTO", "{\"mode\":\"FIXED\",\"defaultText\":\"Original\"}")]
    [InlineData("FORMULARIO", "{\"fields\":[{\"key\":\"x\",\"label\":\"X\",\"type\":\"text\",\"required\":false}]}")]
    public async Task Invalid_content_is_400_on_create_and_update_without_changing_the_acta(string type, string configuration)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        await MyActasTests.Prepare(factory, client);
        using var templateResponse = await client.PostAsJsonAsync("/api/v1/templates/with-version",
            new CreateTemplateWithVersionDto(1, "Unicode content", "GLOBAL", null,
                [new("Original", type, 1, false, JsonSerializer.Deserialize<JsonElement>(configuration))]));
        Assert.Equal(HttpStatusCode.Created, templateResponse.StatusCode);
        var template = (await templateResponse.Content.ReadResultAsync<CreatedTemplateWithVersionDto>())!;
        var input = new CreateActaDto(template.TemplateVersionId, "Original", new(2026, 11, 28), "R01", [], [], null);
        var acta = await MyActasTests.Create(client, input);
        var url = $"/api/v1/actas/{acta.ActaId}";
        var before = await client.GetStringAsync(url);
        var invalid = type == "FORMULARIO" ? "{\"x\":\"INVALID_UNICODE\"}" : "\"INVALID_UNICODE\"";
        ActaSectionInput[] sections = [new(template.Sections[0].TemplateSectionId, JsonSerializer.Deserialize<JsonElement>(invalid))];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/actas")
        {
            Content = Body(JsonSerializer.Serialize(input with { Sections = sections }, WebJson).Replace("INVALID_UNICODE", "\\uD800"))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ActaApiTests.AssertFailure(await client.SendAsync(request), HttpStatusCode.BadRequest);
        await ActaApiTests.AssertFailure(await client.PutAsync(url, Body(JsonSerializer.Serialize(
            new UpdateActaDto("No guardar", input.DocumentDate, sections), WebJson).Replace("INVALID_UNICODE", "\\uD800"))), HttpStatusCode.BadRequest);
        Assert.Equal(before, await client.GetStringAsync(url));
        using var check = factory.Services.CreateScope(); var db = check.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Single(await db.Set<Acta>().ToListAsync());
        Assert.Equal("Original", (await db.Set<TemplateSection>().SingleAsync(s => s.TemplateSectionId == template.Sections[0].TemplateSectionId)).Title);
    }

    [Theory]
    [InlineData("{\"\\uD800\":1}")]
    [InlineData("{\"nested\":[\"\\uDC00\"]}")]
    [InlineData("\"\\uD800x\"")]
    public void Invalid_strings_and_property_names_are_validated_recursively(string raw)
    {
        var validator = new SectionJsonValidator([new TextSectionValidator()]);
        var exception = Assert.Throws<MeetingsRequestException>(() => validator.ValidateContent("TEXTO", null, JsonSerializer.Deserialize<JsonElement>(raw), false));
        Assert.Equal(400, exception.StatusCode); Assert.Contains("Unicode", exception.Message);
    }

    [Fact]
    public void Valid_surrogate_pairs_remain_unchanged_and_disposed_documents_are_not_input_errors()
    {
        var validator = new SectionJsonValidator([new TextSectionValidator(), new SubtitleSectionValidator()]);
        var content = JsonSerializer.Deserialize<JsonElement>("\"Reunión \\uD83D\\uDE00\"");
        foreach (var type in new[] { "TEXTO", "SUBTITULO" })
            Assert.Equal("Reunión 😀", validator.ResolveContent(type, null, content, false)!.Value.GetString());
        var document = JsonDocument.Parse("\"text\""); var disposed = document.RootElement; document.Dispose();
        Assert.Throws<ObjectDisposedException>(() => validator.ValidateContent("TEXTO", null, disposed, false));
    }
}
