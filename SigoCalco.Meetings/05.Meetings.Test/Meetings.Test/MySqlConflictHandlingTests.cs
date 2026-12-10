using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Meetings.Application.Dtos;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Meetings.Test;

// Real connector exception types, injected at EF boundaries over isolated SQLite transactions.
// No production connection, schema or permission assignment is used by these tests.
public sealed class MySqlConflictHandlingTests
{
    public static IEnumerable<object[]> Conflicts()
    {
        foreach (var operation in new[] { "template", "rename", "version", "acta", "participants", "content" })
        foreach (var wrapped in new[] { false, true })
        {
            foreach (var number in new[] { 1062, 1205, 1213 })
                if (operation != "content" || number != 1062) yield return [operation, number, wrapped, true];
            yield return [operation, 1062, wrapped, false];
        }
        yield return ["template", 1042, false, false];
        yield return ["acta", 1452, true, false];
        yield return ["idempotency", 1062, false, true];
        yield return ["idempotency", 1062, true, true];
    }

    [Theory]
    [MemberData(nameof(Conflicts))]
    public async Task Only_recognized_conflicts_are_409_and_all_rejected_writes_roll_back(
        string operation, int number, bool wrapped, bool recognized)
    {
        var fault = new WriteFault();
        using var factory = new MeetingsApiFactory { Interceptors = [fault, new CommandFault(fault)] };
        using var client = factory.Client();
        var input = await MyActasTests.Prepare(factory, client);
        var templateId = await TemplateId(factory, input.TemplateVersionId);
        CreatedActaDto? acta = null;
        if (operation is "participants" or "content") acta = await MyActasTests.Create(client, input);
        var before = await Snapshot(factory);
        var key = Guid.NewGuid().ToString();
        var index = operation switch
        {
            "template" or "rename" => "UX_meetings_template_name_normalized",
            "version" => "IX_sigocalco_meetings_template_version_template_id_version_numb~",
            "idempotency" => "IX_sigocalco_meetings_acta_acta_code",
            _ => "IX_sigocalco_meetings_participant_email"
        };
        // Including a known index in the VALUE must not disguise an unknown constraint.
        var message = recognized ? $"Duplicate entry 'private' for key 'table.{index}'"
            : $"Duplicate entry '{index}' for key 'table.PRIMARY'";
        fault.Error = () => ProviderException(number, message, wrapped);
        fault.EntityType = operation switch
        {
            "template" => typeof(Template), "version" => typeof(TemplateVersion),
            "idempotency" => typeof(Acta),
            "acta" or "participants" => typeof(Participant), "content" => typeof(ActaSection), _ => null
        };
        fault.FailUpdate = operation == "rename";
        Task<HttpResponseMessage> Write() => operation switch
        {
            "template" => client.PostAsJsonAsync("/api/v1/templates/with-version", new CreateTemplateWithVersionDto(1, "Nuevo nombre", "GLOBAL", null,
                [new("Texto", "TEXTO", 1, false, null)])),
            "rename" => client.PutAsJsonAsync($"/api/v1/templates/{templateId}", new UpdateTemplateDto("Nuevo nombre")),
            "version" => client.PostAsJsonAsync($"/api/v1/templates/{templateId}/versions", new CreateTemplateVersionDto([new("Texto", "TEXTO", 1, false, null)])),
            "acta" or "idempotency" => ActaApiTests.SendAsync(client, input, key),
            "participants" => client.PutAsJsonAsync($"/api/v1/actas/{acta!.ActaId}/participants", new UpdateActaParticipantsDto([new("Nuevo", "new@example.invalid")])),
            _ => client.PutAsJsonAsync($"/api/v1/actas/{acta!.ActaId}", new UpdateActaDto("Nuevo título", ActaApiTests.EditDate, input.Sections))
        };
        using var rejected = await Write();
        await ActaApiTests.AssertFailure(rejected, recognized ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        Assert.Equal(number == 1062 && recognized && operation is ("acta" or "idempotency" or "participants") ? 3 : 1, fault.Attempts);
        fault.Error = null;
        Assert.Equal(before, await Snapshot(factory));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/templates")).StatusCode);
        using var recovered = await Write();
        Assert.Equal(operation is "rename" or "participants" or "content" ? HttpStatusCode.OK : HttpStatusCode.Created, recovered.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transient_participant_race_keeps_the_existing_retry_limit_and_succeeds(bool wrapped)
    {
        var fault = new WriteFault { EntityType = typeof(Participant), FailuresRemaining = 1 };
        using var factory = new MeetingsApiFactory { Interceptors = [fault] }; using var client = factory.Client();
        var input = await ActaApiTests.PrepareAsync(factory, client);
        fault.Error = () => ProviderException(1062, "Duplicate entry 'private' for key 'IX_sigocalco_meetings_participant_email'", wrapped);
        using var response = await ActaApiTests.SendAsync(client, input);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode); Assert.Equal(1, fault.Attempts);
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        Assert.Single(await db.Set<Acta>().ToListAsync()); Assert.Single(await db.Set<Participant>().ToListAsync());
        Assert.Single(await db.Set<ActaSection>().ToListAsync()); Assert.Single(await db.Set<ActaParticipant>().ToListAsync());
    }

    private static Exception ProviderException(int number, string message, bool wrapped)
    {
        // MySqlConnector creates numbered server exceptions internally; use its constructor only in fixtures.
        var constructor = typeof(MySqlException).GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, [typeof(MySqlErrorCode), typeof(string), typeof(string), typeof(Exception)], null)!;
        var mysql = (MySqlException)constructor.Invoke([(MySqlErrorCode)number, "HY000", message, null]);
        Assert.Equal(number, mysql.Number);
        return wrapped ? new DbUpdateException("Provider update failed", mysql) : mysql;
    }

    private static async Task<int> TemplateId(MeetingsApiFactory factory, int versionId)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<MeetingsDbContext>().Set<TemplateVersion>()
            .Where(v => v.TemplateVersionId == versionId).Select(v => v.TemplateId).SingleAsync();
    }

    private static async Task<string> Snapshot(MeetingsApiFactory factory)
    {
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        return JsonSerializer.Serialize(new
        {
            Templates = await db.Set<Template>().AsNoTracking().OrderBy(t => t.TemplateId).Select(t => new { t.TemplateId, t.Name }).ToArrayAsync(),
            Versions = await db.Set<TemplateVersion>().CountAsync(), Sections = await db.Set<TemplateSection>().CountAsync(),
            Actas = await db.Set<Acta>().AsNoTracking().OrderBy(a => a.ActaId).Select(a => new { a.ActaId, a.Title, a.UpdatedAt }).ToArrayAsync(),
            Content = await db.Set<ActaSection>().AsNoTracking().OrderBy(s => s.ActaSectionId).Select(s => new { s.ActaSectionId, s.ContentJson }).ToArrayAsync(),
            Participants = await db.Set<Participant>().CountAsync(), Links = await db.Set<ActaParticipant>().CountAsync(),
            Meetings = await db.Set<ScheduledMeeting>().CountAsync(), Notifications = await db.Set<MeetingNotification>().CountAsync(),
            Logs = await db.Set<MeetingsLog>().CountAsync()
        });
    }

    private sealed class WriteFault : SaveChangesInterceptor
    {
        public Func<Exception>? Error { get; set; }
        public Type? EntityType { get; set; }
        public bool FailUpdate { get; set; }
        public int Attempts { get; private set; }
        public int FailuresRemaining { get; set; } = int.MaxValue;
        public void ThrowIfArmed()
        {
            if (Error is null || FailuresRemaining == 0) return;
            Attempts++; FailuresRemaining--; throw Error();
        }
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries().Any(e => e.Entity.GetType() == EntityType && e.State is EntityState.Added or EntityState.Modified)) ThrowIfArmed();
            return ValueTask.FromResult(result);
        }
    }

    private sealed class CommandFault(WriteFault fault) : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (fault.FailUpdate && command.CommandText.StartsWith("UPDATE", StringComparison.Ordinal)) fault.ThrowIfArmed();
            return ValueTask.FromResult(result);
        }
    }
}
