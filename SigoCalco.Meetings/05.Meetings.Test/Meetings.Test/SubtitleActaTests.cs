using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Meetings.Application.Dtos;
using Meetings.Application.Interfaces;
using Meetings.Application.Services;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Meetings.Test;

public sealed class SubtitleActaTests
{
    private const string OriginalTitle = "Información general de la reunión";
    private const string CustomTitle = "Seguimiento del equipo de Tecnología";
    private static JsonElement Text(string text) => JsonSerializer.SerializeToElement(text);
    private static string Url(int id) => $"/api/v1/actas/{id}";

    private static async Task<(CreatedTemplateWithVersionDto Template, CreateActaDto Input)> Prepare(MeetingsApiFactory factory, HttpClient client)
    {
        await MyActasTests.Prepare(factory, client);
        using var response = await client.PostAsJsonAsync("/api/v1/templates/with-version",
            new CreateTemplateWithVersionDto(1, "Subtítulos editables", "GLOBAL", null,
                [new(OriginalTitle, "SUBTITULO", 1, false, null)]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var template = (await response.Content.ReadResultAsync<CreatedTemplateWithVersionDto>())!;
        return (template, new(template.TemplateVersionId, "Acta de seguimiento", new(2026, 11, 27), "R01", [], [], null));
    }

    private static void AssertSubtitle(ActaDetailDto detail, string expected)
    {
        var section = Assert.Single(detail.Sections);
        Assert.Equal(OriginalTitle, section.Title);
        Assert.Equal("SUBTITULO", section.ContentType);
        Assert.Equal(1, section.SortOrder);
        Assert.False(section.IsRequired);
        Assert.Null(section.ConfigurationJson);
        Assert.Equal(JsonValueKind.String, section.ContentJson!.Value.ValueKind);
        Assert.Equal(expected, section.ContentJson.Value.GetString());
    }

    [Theory]
    [InlineData("omitted")]
    [InlineData("null")]
    [InlineData("custom")]
    public async Task Create_persists_default_or_custom_subtitle_without_changing_template(string mode)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var (template, input) = await Prepare(factory, client);
        var id = template.Sections[0].TemplateSectionId;
        if (mode != "omitted") input = input with { Sections = [new(id, mode == "null" ? null : Text(CustomTitle))] };
        var created = await MyActasTests.Create(client, input);
        var expected = mode == "custom" ? CustomTitle : OriginalTitle;
        AssertSubtitle((await client.GetResultAsync<ActaDetailDto>(Url(created.ActaId)))!, expected);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        var content = await db.Set<ActaSection>().SingleAsync(s => s.ActaId == created.ActaId);
        Assert.Equal(expected, JsonSerializer.Deserialize<string>(content.ContentJson!));
        var definition = await db.Set<TemplateSection>().SingleAsync(s => s.TemplateSectionId == id);
        Assert.Equal(OriginalTitle, definition.Title); Assert.Null(definition.ConfigurationJson);
    }

    [Fact]
    public async Task Edit_changes_only_this_draft_and_keeps_its_original_version()
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var (template, input) = await Prepare(factory, client);
        var id = template.Sections[0].TemplateSectionId;
        var acta = await MyActasTests.Create(client, input);
        var other = await MyActasTests.Create(client, input);
        var before = (await client.GetResultAsync<TemplateVersionDetailDto>($"/api/v1/template-versions/{template.TemplateVersionId}"))!;
        using var next = await client.PostAsJsonAsync($"/api/v1/templates/{template.TemplateId}/versions",
            new CreateTemplateVersionDto([new("Título de la versión posterior", "SUBTITULO", 1, false, null)]));
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        var newVersion = (await next.Content.ReadResultAsync<TemplateVersionDto>())!;
        var nextActa = await MyActasTests.Create(client, input with { TemplateVersionId = newVersion.TemplateVersionId });
        var nextDetail = (await client.GetResultAsync<ActaDetailDto>(Url(nextActa.ActaId)))!;
        Assert.Equal("Título de la versión posterior", Assert.Single(nextDetail.Sections).ContentJson!.Value.GetString());
        using var edit = await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate, [new(id, Text(CustomTitle))]));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        AssertSubtitle((await edit.Content.ReadResultAsync<ActaDetailDto>())!, CustomTitle);
        AssertSubtitle((await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!, CustomTitle);
        AssertSubtitle((await client.GetResultAsync<ActaDetailDto>(Url(other.ActaId)))!, OriginalTitle);
        var after = (await client.GetResultAsync<TemplateVersionDetailDto>($"/api/v1/template-versions/{template.TemplateVersionId}"))!;
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
        // PUT retains the existing full-replacement contract. Omission or null uses the original version's title.
        foreach (var sections in new ActaSectionInput[][] { [], [new(id, null)] })
        {
            using var reset = await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate, sections));
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
            var result = (await reset.Content.ReadResultAsync<ActaDetailDto>())!;
            AssertSubtitle(result, OriginalTitle); Assert.Equal(template.TemplateVersionId, result.TemplateVersionId);
        }
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"  \\t\\n\"")]
    [InlineData("{}")]
    [InlineData("{\"text\":\"Título\"}")]
    [InlineData("[]")]
    [InlineData("[\"Título\"]")]
    [InlineData("42")]
    [InlineData("true")]
    public async Task Invalid_content_rejects_create_and_update_atomically(string json)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var (template, input) = await Prepare(factory, client);
        var acta = await MyActasTests.Create(client, input);
        var sections = new ActaSectionInput[] { new(template.Sections[0].TemplateSectionId, JsonSerializer.Deserialize<JsonElement>(json)) };
        await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input with { Sections = sections }), HttpStatusCode.BadRequest);
        await ActaApiTests.AssertFailure(await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto("No guardar", input.DocumentDate, sections)), HttpStatusCode.BadRequest);
        var detail = (await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!;
        AssertSubtitle(detail, OriginalTitle); Assert.Equal(input.Title, detail.Acta.Title);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Equal(1, await db.Set<Acta>().CountAsync());
        Assert.Equal(OriginalTitle, JsonSerializer.Deserialize<string>((await db.Set<ActaSection>().SingleAsync()).ContentJson!));
    }

    [Theory]
    [InlineData("PUBLICADA")]
    [InlineData("ANULADA")]
    public async Task Non_draft_subtitle_cannot_be_edited(string status)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var (template, input) = await Prepare(factory, client);
        var acta = await MyActasTests.Create(client, input);
        using var change = await client.PatchAsJsonAsync(Url(acta.ActaId) + "/status", new { status });
        Assert.Equal(HttpStatusCode.OK, change.StatusCode);
        await ActaApiTests.AssertFailure(await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate,
            [new(template.Sections[0].TemplateSectionId, Text(CustomTitle))])), HttpStatusCode.Conflict);
        AssertSubtitle((await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!, OriginalTitle);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("sql-null")]
    [InlineData("json-null")]
    public async Task Historical_reads_use_original_title_without_backfilling_rows(string history)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var (template, input) = await Prepare(factory, client);
        var acta = await MyActasTests.Create(client, input);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
            if (history == "missing") await db.Set<ActaSection>().Where(s => s.ActaId == acta.ActaId).ExecuteDeleteAsync();
            else await db.Set<ActaSection>().Where(s => s.ActaId == acta.ActaId)
                .ExecuteUpdateAsync(s => s.SetProperty(s => s.ContentJson, history == "sql-null" ? (string?)null : "null"));
        }
        var before = (await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!;
        using var next = await client.PostAsJsonAsync($"/api/v1/templates/{template.TemplateId}/versions",
            new CreateTemplateVersionDto([new("Otro título", "SUBTITULO", 1, false, null)]));
        Assert.Equal(HttpStatusCode.Created, next.StatusCode);
        var after = (await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!;
        AssertSubtitle(after, OriginalTitle);
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
        using var check = factory.Services.CreateScope(); var persisted = check.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        var content = await persisted.Set<ActaSection>().SingleOrDefaultAsync(s => s.ActaId == acta.ActaId);
        if (history == "missing") Assert.Null(content);
        else { Assert.NotNull(content); Assert.Equal(history == "sql-null" ? null : "null", content.ContentJson); }
        Assert.Equal(before.Acta.UpdatedAt, (await persisted.Set<Acta>().SingleAsync()).UpdatedAt);
    }

    [Fact]
    public async Task Shared_reader_sees_custom_subtitle_but_cannot_edit_or_modify_another_owners_acta()
    {
        using var factory = new MeetingsApiFactory { Customize = services =>
        {
            services.RemoveAll<IAuthenticationDirectory>(); services.AddScoped<IAuthenticationDirectory, SharedActasTests.Directory>();
        } };
        using var client = factory.Client(); var (template, input) = await Prepare(factory, client);
        var sections = new ActaSectionInput[] { new(template.Sections[0].TemplateSectionId, Text(CustomTitle)) };
        var acta = await MyActasTests.Create(client, input with { Sections = sections, Participants = [SharedActasTests.Internal()] });
        SharedActasTests.Authenticate(client, 2);
        AssertSubtitle((await client.GetResultAsync<ActaDetailDto>(Url(acta.ActaId)))!, CustomTitle);
        await ActaApiTests.AssertFailure(await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate, sections)), HttpStatusCode.Forbidden);
        SharedActasTests.Authenticate(client, 3); // Administrator with ACTAS_GESTION, but not the owner.
        await ActaApiTests.AssertFailure(await client.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate, sections)), HttpStatusCode.NotFound);
        using var anonymous = factory.Client(false);
        await ActaApiTests.AssertFailure(await anonymous.PutAsJsonAsync(Url(acta.ActaId), new UpdateActaDto(input.Title, input.DocumentDate, sections)), HttpStatusCode.Unauthorized);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Equal(CustomTitle, JsonSerializer.Deserialize<string>((await db.Set<ActaSection>().SingleAsync()).ContentJson!));
    }
}
