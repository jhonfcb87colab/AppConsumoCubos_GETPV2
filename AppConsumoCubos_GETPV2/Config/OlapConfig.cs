namespace AppConsumoCubos_GETPV2.Config;

internal sealed class OlapConfig
{
    public string Server           { get; init; } = "";
    public string Database         { get; init; } = "";
    public string Cube             { get; init; } = "";
    public int    DiasAtrasDefault { get; init; } = 30;
}
