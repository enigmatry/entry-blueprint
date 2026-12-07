namespace Enigmatry.Entry.Blueprint.Core.Logging;

public static class AuditEventTypes
{
    public const string Authentication = nameof(Authentication);
    public const string Authorization = nameof(Authorization);
    public const string AccountChange = nameof(AccountChange);
    public const string DataChange = nameof(DataChange);
    public const string Security = nameof(Security);
    public const string Heartbeat = nameof(Heartbeat);
}
