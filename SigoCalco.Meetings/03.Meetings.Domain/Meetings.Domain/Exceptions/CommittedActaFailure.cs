namespace Meetings.Domain.Exceptions;

public enum ActaCreationPhase { Reservations, Notifications }

// Diagnostic metadata only: preserve the original exception, status and stack when external work fails.
public sealed record CommittedActaFailure(int ActaId, ActaCreationPhase Phase)
{
    public void AttachTo(Exception exception) => exception.Data[typeof(CommittedActaFailure)] = this;
    public static CommittedActaFailure? From(Exception exception) =>
        exception.Data[typeof(CommittedActaFailure)] as CommittedActaFailure;
}
