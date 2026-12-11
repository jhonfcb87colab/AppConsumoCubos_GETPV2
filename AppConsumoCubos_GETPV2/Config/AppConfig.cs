using Microsoft.Data.SqlClient;
using System.Text.Json;

namespace AppConsumoCubos_GETPV2.Config;

internal sealed class AppConfig
{
    public OlapConfig Olap { get; init; } = new();
    public SqlConfig  Sql  { get; init; } = new();

    public string BuildOlapConnectionString() =>
        $"Provider=MSOLAP;Data Source={Olap.Server};Initial Catalog={Olap.Database};Integrated Security=SSPI;";

    public string BuildSqlConnectionString() => new SqlConnectionStringBuilder
    {
        DataSource             = Sql.Server,
        InitialCatalog         = Sql.Database,
        IntegratedSecurity     = Sql.IntegratedSecurity,
        TrustServerCertificate = Sql.TrustServerCertificate
    }.ConnectionString;

    public static AppConfig Load(string path = "appsettings.json")
    {
        string fullPath = Path.IsPathRooted(path)
            ? path
            : Path.Combine(AppContext.BaseDirectory, path);

        if (!File.Exists(fullPath))
        {
            Console.Error.WriteLine($"[ERROR] No se encontró el archivo de configuración: {fullPath}");
            Environment.Exit(1);
        }

        string json = File.ReadAllText(fullPath);
        var cfg = JsonSerializer.Deserialize<AppConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (cfg is null)
        {
            Console.Error.WriteLine("[ERROR] El archivo appsettings.json está vacío o mal formado.");
            Environment.Exit(1);
        }

        cfg.Validate();
        return cfg;
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Olap.Server))   Abort("Olap.Server");
        if (string.IsNullOrWhiteSpace(Olap.Database)) Abort("Olap.Database");
        if (string.IsNullOrWhiteSpace(Olap.Cube))     Abort("Olap.Cube");
        if (string.IsNullOrWhiteSpace(Sql.Server))    Abort("Sql.Server");
        if (string.IsNullOrWhiteSpace(Sql.Database))  Abort("Sql.Database");

        static void Abort(string campo)
        {
            Console.Error.WriteLine($"[ERROR] El campo '{campo}' es obligatorio en appsettings.json.");
            Environment.Exit(1);
        }
    }
}
