using System.Collections.Concurrent;
using System.Net;
using Meetings.Api.Security;
using Meetings.Application.Dtos;
using Meetings.Application.Interfaces;
using Meetings.Domain.Exceptions;
using Meetings.Domain.Models.Actas;
using Meetings.Infrastructure.Persistence.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Meetings.Test;

public sealed class ExceptionDiagnosticsTests
{
    private const string PrivateSentinel = "private-password-jwt-connection-acta-content";

    [Theory]
    [InlineData(ActaCreationPhase.Reservations, false)]
    [InlineData(ActaCreationPhase.Notifications, false)]
    [InlineData(ActaCreationPhase.Reservations, true)]
    public async Task Post_commit_failure_keeps_idempotency_and_logs_only_safe_context(ActaCreationPhase phase, bool businessConflict)
    {
        var logs = new CapturedLogs(); var failure = new FailingExternalWork(businessConflict);
        using var factory = new MeetingsApiFactory { Customize = services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            if (phase == ActaCreationPhase.Reservations)
            { services.RemoveAll<IMeetingIntegrationService>(); services.AddSingleton<IMeetingIntegrationService>(failure); }
            else
            { services.RemoveAll<IMeetingNotificationService>(); services.AddSingleton<IMeetingNotificationService>(failure); }
        } };
        using var client = factory.Client();
        var input = await ActaApiTests.PrepareAsync(factory, client);
        if (phase == ActaCreationPhase.Reservations) input = input with { Meeting = ActaApiTests.Meeting("PRESENCIAL") };
        // Count diagnostics for the failing request, not unrelated host-startup/key-ring diagnostics.
        logs.Entries.Clear();
        var key = Guid.NewGuid().ToString();
        using var failed = await ActaApiTests.SendAsync(client, input, key);
        await ActaApiTests.AssertFailure(failed, businessConflict ? HttpStatusCode.Conflict : HttpStatusCode.InternalServerError);
        Assert.DoesNotContain(PrivateSentinel, await failed.Content.ReadAsStringAsync());
        if (!businessConflict) Assert.Contains("No se pudo completar la operación.", await failed.Content.ReadAsStringAsync());
        using var scope = factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<MeetingsDbContext>();
        var persisted = Assert.Single(await db.Set<Acta>().ToListAsync());
        Assert.Single(await db.Set<ActaSection>().ToListAsync());
        Assert.All(await db.Set<MeetingNotification>().ToListAsync(), n => Assert.Equal("PENDIENTE", n.Status));
        var log = Assert.Single(logs.Entries, e => e.Category == typeof(MeetingsExceptionHandler).FullName);
        Assert.Equal(businessConflict ? LogLevel.Warning : LogLevel.Error, log.Level);
        Assert.Equal(persisted.ActaId, log.Properties["ActaId"]);
        Assert.Equal(phase, log.Properties["Phase"]);
        Assert.False(string.IsNullOrWhiteSpace(log.Properties["TraceId"]?.ToString()));
        Assert.Null(log.Exception);
        if (!businessConflict)
        {
            Assert.Single(logs.Entries, e => e.Level >= LogLevel.Error);
            Assert.Equal(true, log.Properties["CommitConfirmed"]);
            Assert.Contains(nameof(InvalidOperationException), log.Properties["ExceptionTypes"]!.ToString());
            Assert.Contains(nameof(FailingExternalWork), log.Properties["SafeStackTrace"]!.ToString());
        }
        Assert.DoesNotContain(PrivateSentinel, string.Join("\n", logs.Entries.Select(e => e.Text)));
        Assert.DoesNotContain(PrivateSentinel, string.Join("\n", logs.Entries.Select(e => e.Exception?.ToString())));
        await ActaApiTests.AssertFailure(await ActaApiTests.SendAsync(client, input, key), HttpStatusCode.Conflict);
        Assert.Equal(1, failure.Calls); // A retry does not send or reserve again.
        Assert.Single(await db.Set<Acta>().ToListAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/acta-types")).StatusCode);
        Assert.Single(logs.Entries, e => e.Category == typeof(MeetingsExceptionHandler).FullName);
    }

    [Fact]
    public async Task Unexpected_invalid_operation_is_still_500_and_does_not_log_exception_text_or_data()
    {
        var logs = new CapturedLogs();
        using var factory = LoggerFactory.Create(b => b.AddProvider(logs));
        var handler = new MeetingsExceptionHandler(factory.CreateLogger<MeetingsExceptionHandler>());
        var context = new DefaultHttpContext { TraceIdentifier = "server-correlation" };
        context.Response.Body = new MemoryStream();
        Exception exception;
        try { throw new UnsafeException(PrivateSentinel, new ArgumentException(PrivateSentinel)); }
        catch (Exception ex) { exception = ex; }
        exception.Data["private"] = PrivateSentinel;
        Assert.True(await handler.TryHandleAsync(context, exception, default));
        Assert.Equal(500, context.Response.StatusCode);
        var entry = Assert.Single(logs.Entries);
        Assert.Null(entry.Exception); Assert.Equal("server-correlation", entry.Properties["TraceId"]);
        Assert.Contains(nameof(Unexpected_invalid_operation_is_still_500_and_does_not_log_exception_text_or_data), entry.Text);
        Assert.Contains(nameof(ArgumentException), entry.Text);
        Assert.DoesNotContain(PrivateSentinel, entry.Text);
        Assert.DoesNotContain("C:\\", entry.Text);
    }

    [Fact]
    public async Task Expected_business_errors_preserve_status_and_do_not_log_server_failures()
    {
        var logs = new CapturedLogs(); using var factory = LoggerFactory.Create(b => b.AddProvider(logs));
        var handler = new MeetingsExceptionHandler(factory.CreateLogger<MeetingsExceptionHandler>());
        foreach (var code in new[] { 400, 403, 404, 409 })
        {
            var context = new DefaultHttpContext(); context.Response.Body = new MemoryStream();
            await handler.TryHandleAsync(context, new MeetingsRequestException(code, "Mensaje de negocio."), default);
            Assert.Equal(code, context.Response.StatusCode);
            context.Response.Body.Position = 0;
            Assert.Contains("Mensaje de negocio.", await new StreamReader(context.Response.Body).ReadToEndAsync());
        }
        Assert.Empty(logs.Entries);
    }

    private sealed class UnsafeException(string message, Exception inner) : InvalidOperationException(message, inner)
    { public override string? StackTrace => PrivateSentinel; }

    private sealed class FailingExternalWork(bool business) : IMeetingIntegrationService, IMeetingNotificationService
    {
        public int Calls { get; private set; }
        private T Fail<T>()
        {
            Calls++;
            if (business) throw new MeetingsRequestException(409, "Integración en proceso.");
            throw new InvalidOperationException(PrivateSentinel, new Exception(PrivateSentinel));
        }
        public Task<IntegrationDto> SynchronizeAsync(int meetingId, CancellationToken ct) => Fail<Task<IntegrationDto>>();
        public Task<NotificationSummaryDto> SendForActaAsync(int actaId, CancellationToken ct) => Fail<Task<NotificationSummaryDto>>();
        public Task<NotificationSummaryDto> SendForMeetingAsync(int meetingId, CancellationToken ct) => throw new NotSupportedException();
        public Task<NotificationItemDto> RetryAsync(long notificationId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed record Entry(string Category, LogLevel Level, string Text, Exception? Exception, IReadOnlyDictionary<string, object?> Properties);
    private sealed class CapturedLogs : ILoggerProvider
    {
        public ConcurrentQueue<Entry> Entries { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Sink(categoryName, Entries);
        public void Dispose() { }
        private sealed class Sink(string category, ConcurrentQueue<Entry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue(new(category, logLevel, formatter(state, exception), exception,
                    (state as IEnumerable<KeyValuePair<string, object?>> ?? []).ToDictionary(p => p.Key, p => p.Value)));
        }
    }
}
