using System.Diagnostics;
using Meetings.Domain.Exceptions;
using Meetings.Api.Responses;
using Microsoft.AspNetCore.Diagnostics;

namespace Meetings.Api.Security;

public sealed class MeetingsExceptionHandler(ILogger<MeetingsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is MeetingsRequestException request)
        {
            if (CommittedActaFailure.From(exception) is { } committed)
                logger.LogWarning("Meetings request rejected after commit. TraceId={TraceId}; ActaId={ActaId}; Phase={Phase}; StatusCode={StatusCode}.",
                    TraceId(context), committed.ActaId, committed.Phase, request.StatusCode);
            context.Response.StatusCode = request.StatusCode;
            await context.Response.WriteAsJsonAsync(ApiResponse.Failure(request.Message), ct);
        }
        else
        {
            var committed = CommittedActaFailure.From(exception);
            // Raw exceptions can contain SQL, connection strings or document content in Message/InnerException/Data.
            // Log only runtime type/method metadata, never the exception object, request payload or file paths.
            logger.LogError("Meetings request failed. TraceId={TraceId}; ExceptionTypes={ExceptionTypes}; SafeStackTrace={SafeStackTrace}; ActaId={ActaId}; Phase={Phase}; CommitConfirmed={CommitConfirmed}.",
                TraceId(context), ExceptionTypes(exception), SafeStackTrace(exception), committed?.ActaId, committed?.Phase, committed is not null);
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(ApiResponse.Failure("No se pudo completar la operación."), ct);
        }
        return true;
    }

    private static string TraceId(HttpContext context) => Activity.Current?.TraceId.ToString() ?? context.TraceIdentifier;

    private static IEnumerable<Exception> Causes(Exception exception)
    {
        for (var depth = 0; exception is not null && depth < 8; depth++, exception = exception.InnerException!)
            yield return exception;
    }

    private static string ExceptionTypes(Exception exception) =>
        string.Join(" -> ", Causes(exception).Select(e => e.GetType().FullName));

    private static string SafeStackTrace(Exception exception) => string.Join("\n", Causes(exception).SelectMany(e =>
        new StackTrace(e, false).GetFrames().Take(32).Select(f => f.GetMethod()).OfType<System.Reflection.MethodBase>()
            .Select(m => $"{m.DeclaringType?.FullName}.{m.Name}")));
}

