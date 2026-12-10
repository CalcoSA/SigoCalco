using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Meetings.Application.Dtos;
using Meetings.Application.Interfaces;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Meetings.Test;

public sealed class AutomaticActaHeaderTests
{
    private sealed class Clock(DateTimeOffset instant) : TimeProvider
    {
        public DateTimeOffset Instant { get; set; } = instant;
        public override DateTimeOffset GetUtcNow() => Instant;
    }
    private sealed class Directory(IReadOnlyCollection<string> centers) : IAuthenticationDirectory
    {
        private readonly StubDirectory original = new();
        public Task<IReadOnlyList<string>> GetActiveRoleNamesAsync(CancellationToken ct) => original.GetActiveRoleNamesAsync(ct);
        public async Task<MeetingsIdentity> ResolveAsync(int userId, int roleId, string roleName, CancellationToken ct) =>
            (await original.ResolveAsync(userId, roleId, roleName, ct)) with { CenterCodes = centers };
    }
    private static MeetingsApiFactory Factory(Clock clock, params string[] centers) => new() { Customize = services =>
    {
        services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(clock);
        services.RemoveAll<IAuthenticationDirectory>(); services.AddSingleton<IAuthenticationDirectory>(new Directory(centers));
    } };

    [Theory]
    [InlineData("2026-12-02T04:59:59Z", "2026-12-01")]
    [InlineData("2026-12-02T05:00:00Z", "2026-12-02")]
    [InlineData("2027-01-01T04:59:59Z", "2026-12-31")]
    public async Task Uses_Colombia_date_canonical_center_and_UTC_timestamps(string instant, string date)
    {
        var clock = new Clock(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture));
        using var factory = Factory(clock, "Tec-NO-042"); using var client = factory.Client();
        var input = await ActaApiTests.PrepareAsync(factory, client);
        var created = await MyActasTests.Create(client, input with { Meeting = ActaApiTests.Meeting("VIRTUAL") });
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        var acta = await db.Set<Acta>().AsNoTracking().SingleAsync();
        Assert.Equal(DateOnly.Parse(date, CultureInfo.InvariantCulture), acta.DocumentDate);
        Assert.Equal("Tec-NO-042", acta.SolutionCenterCode);
        Assert.Equal(clock.Instant.UtcDateTime, acta.CreatedAt); Assert.Equal(clock.Instant.UtcDateTime, acta.UpdatedAt);
        var meeting = await db.Set<ScheduledMeeting>().SingleAsync();
        Assert.Equal(clock.Instant.UtcDateTime, meeting.CreatedAt); Assert.Equal(clock.Instant.UtcDateTime, meeting.UpdatedAt);
        using var update = await client.PutAsJsonAsync($"/api/v1/actas/{created.ActaId}", new UpdateActaDto(input.Title, ActaApiTests.EditDate, input.Sections));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var edited = (await update.Content.ReadResultAsync<ActaDetailDto>())!;
        Assert.Equal(ActaApiTests.EditDate, edited.Acta.DocumentDate); Assert.Equal(acta.SolutionCenterCode, edited.Acta.SolutionCenterCode);
        Assert.Equal(acta.CreatedAt, edited.Acta.CreatedAt);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("multiple")]
    [InlineData("empty")]
    [InlineData("blank")]
    [InlineData("padding")]
    [InlineData("long")]
    public async Task Missing_ambiguous_or_invalid_center_writes_nothing(string mode)
    {
        string[] centers = mode switch
        {
            "missing" => [], "multiple" => ["R01", "R02"], "empty" => [""], "blank" => ["  "],
            "padding" => [" R01 "], _ => [new string('A', 65)]
        };
        using var factory = Factory(new Clock(DateTimeOffset.UtcNow), centers); using var client = factory.Client();
        var input = await ActaApiTests.PrepareAsync(factory, client);
        await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input), HttpStatusCode.Forbidden);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Empty(await db.Set<Acta>().ToArrayAsync()); Assert.Empty(await db.Set<Participant>().ToArrayAsync());
        Assert.Empty(await db.Set<MeetingNotification>().ToArrayAsync());
    }

    [Theory]
    [InlineData("documentDate", "1999-01-01")]
    [InlineData("solutionCenterCode", "OTHER-CENTER")]
    public async Task Removed_fields_are_rejected_even_with_a_valid_value(string field, string value)
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var input = await ActaApiTests.PrepareAsync(factory, client);
        var body = JsonSerializer.SerializeToNode(input, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        body[field] = value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/actas") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        await ActaApiTests.AssertFailure(await client.SendAsync(request), HttpStatusCode.BadRequest);
        using var scope = factory.Services.CreateScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<MeetingsDbContext>().Set<Acta>().ToArrayAsync());
    }

    [Fact]
    public async Task Retry_after_Colombia_midnight_keeps_original_date_center_and_side_effects()
    {
        var clock = new Clock(DateTimeOffset.Parse("2026-12-02T04:59:59Z", CultureInfo.InvariantCulture));
        using var factory = Factory(clock, "R01"); using var client = factory.Client();
        var input = (await ActaApiTests.PrepareAsync(factory, client)) with { Meeting = ActaApiTests.Meeting("PRESENCIAL") };
        var key = Guid.NewGuid().ToString("D");
        using var first = await ActaApiTests.SendAsync(client, input, key);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        var created = (await first.Content.ReadResultAsync<CreatedActaDto>())!;
        var before = (await client.GetResultAsync<ActaDetailDto>($"/api/v1/actas/{created.ActaId}"))!;
        clock.Instant = clock.Instant.AddDays(1);
        await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input, key), HttpStatusCode.Conflict);
        var after = (await client.GetResultAsync<ActaDetailDto>($"/api/v1/actas/{created.ActaId}"))!;
        Assert.Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after));
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Single(await db.Set<Acta>().ToArrayAsync()); Assert.Single(await db.Set<ScheduledMeeting>().ToArrayAsync());
        Assert.Single(await db.Set<MeetingReservation>().ToArrayAsync()); Assert.Single(await db.Set<MeetingNotification>().ToArrayAsync());
    }
}
