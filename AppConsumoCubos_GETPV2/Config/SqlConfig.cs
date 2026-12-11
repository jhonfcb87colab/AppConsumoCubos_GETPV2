namespace AppConsumoCubos_GETPV2.Config;

internal sealed class SqlConfig
{
    public string Server                 { get; init; } = "";
    public string Database               { get; init; } = "";
    public bool   IntegratedSecurity     { get; init; } = true;
    public bool   TrustServerCertificate { get; init; } = true;
}
