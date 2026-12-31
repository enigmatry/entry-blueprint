namespace Enigmatry.Entry.Blueprint.Infrastructure.Api.Logging.SecurityAudit;

public static class AuditEventTypes
{
    public const string Authentication = nameof(Authentication);
    public const string Authorization = nameof(Authorization);
    public const string DataChange = nameof(DataChange);
    public const string Security = nameof(Security);
}
