using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Meetings.Infrastructure.Persistence.Repositories;

internal static class MySqlConflicts
{
    internal const string TemplateName = "UX_meetings_template_name_normalized";
    internal const string TemplateVersion = "IX_sigocalco_meetings_template_version_template_id_version_numb~";
    internal const string ActaCode = "IX_sigocalco_meetings_acta_acta_code";
    internal const string ParticipantEmail = "IX_sigocalco_meetings_participant_email";

    private static MySqlException? ProviderError(Exception exception) => exception switch
    {
        MySqlException mysql => mysql,
        DbUpdateException { InnerException: MySqlException mysql } => mysql,
        _ => null
    };

    internal static bool IsLockConflict(Exception exception) => ProviderError(exception)?.Number is 1205 or 1213;

    internal static bool IsDuplicate(Exception exception, params string[] indexes)
    {
        if (ProviderError(exception) is not { Number: 1062 } mysql) return false;
        // The connector exposes no constraint-name field. Read only the final server key token;
        // a matching index name inside a duplicate VALUE must not classify an unrelated constraint.
        const string marker = " for key '";
        var start = mysql.Message.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0 || !mysql.Message.EndsWith('\'')) return false;
        var key = mysql.Message[(start + marker.Length)..^1];
        key = key[(key.LastIndexOf('.') + 1)..];
        return indexes.Contains(key, StringComparer.OrdinalIgnoreCase);
    }
}
