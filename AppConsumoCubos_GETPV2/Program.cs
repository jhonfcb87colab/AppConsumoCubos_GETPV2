using Microsoft.AnalysisServices.AdomdClient;
using Microsoft.Data.SqlClient;

// Log junto al .exe para capturar errores en el servidor
string logPath = Path.Combine(AppContext.BaseDirectory, "error.log");

try
{
    // ─── Configuración desde appsettings.json ─────────────────────────────────
    const string ConfigPath = @"\\t_serv-dbi01\T\App_Consumir_cubos\GETPV2\config\appsettings.json";
    var cfg = AppConfig.Load(ConfigPath);

    string OlapServer       = cfg.Olap.Server;
    string OlapDatabase     = cfg.Olap.Database;
    string OlapCube         = cfg.Olap.Cube;
    int    DiasAtrasDefault = cfg.Olap.DiasAtrasDefault;

    // ─── Cadenas de conexión construidas desde la configuración ───────────────
    string olapConnStr = $"Provider=MSOLAP;Data Source={OlapServer};Initial Catalog={OlapDatabase};Integrated Security=SSPI;";
    string sqlConnStr  = new SqlConnectionStringBuilder
    {
        DataSource             = cfg.Sql.Server,
        InitialCatalog         = cfg.Sql.Database,
        IntegratedSecurity     = cfg.Sql.IntegratedSecurity,
        TrustServerCertificate = cfg.Sql.TrustServerCertificate
    }.ConnectionString;

    // ─── Resolución del rango de fechas por argumentos ────────────────────────
    // Uso:
    //   Sin args                      → hoy - DiasAtrasDefault días hasta hoy
    //   f_ini 20260501 f_fin 20260508 → rango explícito
    //   f_ini 20260501                → desde f_ini hasta hoy
    //   f_fin 20260508                → desde hoy-DiasAtrasDefault hasta f_fin
    //   dias 7                        → hoy - 7 días hasta hoy
    var appArgs = AppArgs.Parse(args, DiasAtrasDefault);
    DateTime fechaInicio = appArgs.FechaInicio;
    DateTime fechaFin    = appArgs.FechaFin;

    Console.WriteLine($"Inicio: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    Console.WriteLine($"Rango:  {fechaInicio:yyyyMMdd} → {fechaFin:yyyyMMdd}  ({(fechaFin - fechaInicio).Days + 1} días)");

    // ─── Conexiones ───────────────────────────────────────────────────────────
    using var olapConn = new AdomdConnection(olapConnStr);
    olapConn.Open();
    Console.WriteLine($"Conectado al cubo: {OlapCube} en {OlapServer}");

    using var sqlConn = new SqlConnection(sqlConnStr);
    sqlConn.Open();
    Console.WriteLine("Conectado a SQL Server destino.");

    EnsureTargetTable(sqlConn);
    TruncateTargetTable(sqlConn);

    // ─── Bucle día a día dentro del rango ─────────────────────────────────────
    int totalFilas = 0;
    for (DateTime fecha = fechaInicio; fecha <= fechaFin; fecha = fecha.AddDays(1))
    {
        int anio = fecha.Year;
        int mes  = fecha.Month;
        int dia  = fecha.Day;

        Console.Write($"Procesando {fecha:yyyy-MM-dd}... ");

        string mdx = BuildMdx(anio, mes, dia, OlapCube);

        using var cmd    = new AdomdCommand(mdx, olapConn);
        using var reader = cmd.ExecuteReader();
        int filas = InsertRows(sqlConn, reader, anio, mes, dia);

        if (filas < 0)
            Console.WriteLine("Sin datos para esta fecha (cubo vacío).");
        else
        {
            totalFilas += filas;
            Console.WriteLine($"{filas} filas insertadas.");
        }
    }

    Console.WriteLine($"Proceso completado. Total filas: {totalFilas}  |  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
    Environment.Exit(0);
}
catch (Exception ex)
{
    string mensaje = $"""
        ════════════════════════════════════════
        ERROR  {DateTime.Now:yyyy-MM-dd HH:mm:ss}
        Máquina : {Environment.MachineName}
        Usuario : {Environment.UserDomainName}\{Environment.UserName}
        .NET    : {Environment.Version}
        ────────────────────────────────────────
        {ex.GetType().FullName}
        {ex.Message}

        StackTrace:
        {ex.StackTrace}
        ════════════════════════════════════════
        """;

    Console.Error.WriteLine(mensaje);

    try { File.AppendAllText(logPath, mensaje + Environment.NewLine); }
    catch { /* si tampoco puede escribir el log, al menos se mostró en consola */ }

    Environment.Exit(1);
}

// ─── Construcción dinámica del MDX ───────────────────────────────────────────
// Con $$""" las llaves simples { } son literales (MDX), y {{expr}} es interpolación C#
static string BuildMdx(int anio, int mes, int dia, string cubo = "- GUIAS_ENTREGADAS_TIEMPO_PROMESA_RED_V2") => $$"""
SELECT
    NON EMPTY {
        [Measures].[RED OPE Responsabilidad Servientrega],
        [Measures].[RED OPE Responsabilidad Cliente],
        [Measures].[RED OPE Guias Cumpliendo Depurada],
        [Measures].[RED OPE Guias Cumpliendo Acida],
        [Measures].[RED OPE Responsabilidad Externa]
    } ON COLUMNS,
NON EMPTY
    {(
        [TIEMPO].[Año].[Año].ALLMEMBERS *
        [TIEMPO].[MesDelAño].[MesDelAño].ALLMEMBERS *
        [TIEMPO].[MONTH OF YEAR].[MONTH OF YEAR].ALLMEMBERS *
        [TIEMPO].[Dia].[Dia].ALLMEMBERS *
        [MOXP MODO PAGO].[MODO PADO].[MODO PADO].ALLMEMBERS *
        [DIM_GEOGRAFIA_CONCEPTO].[Nombre Concepto].[Nombre Concepto].ALLMEMBERS *
        [DIM_GEOGRAFIA_DESTINO].[Dim_Geografia_Destino].[Nombre Ciudad].ALLMEMBERS *
        [DIM_GEOGRAFIA_ORIGEN].[Dim_Geografia_Origen].[Nombre Ciudad].ALLMEMBERS *
        [RESPONSABLE].[RESPONSABLE].[RESPONSABLE].ALLMEMBERS
    )}
ON ROWS
FROM (
    SELECT ({ [TIEMPO].[MONTH OF YEAR].&[{{mes}}] })
    ON COLUMNS FROM (
        SELECT ({ [TIEMPO].[Dia].&[{{dia}}] })
        ON COLUMNS FROM (
            SELECT ({ [TIEMPO].[Año].&[{{anio}}] })
            ON COLUMNS FROM [{{cubo}}]
        )
    )
)
CELL PROPERTIES VALUE
""";

// ─── Inserción en SQL Server via SqlBulkCopy ─────────────────────────────────
static int InsertRows(SqlConnection conn, AdomdDataReader reader, int anio, int mes, int dia)
{
    // Sin datos para este día: el cubo no retorna esquema cuando NON EMPTY elimina todo
    if (reader.FieldCount == 0) return -1;

    // Índices de las medidas en el reader (se resuelven una sola vez)
    int ordRespServientrega      = reader.GetOrdinal("[Measures].[RED OPE Responsabilidad Servientrega]");
    int ordRespCliente           = reader.GetOrdinal("[Measures].[RED OPE Responsabilidad Cliente]");
    int ordGuiasCumpliendoDep    = reader.GetOrdinal("[Measures].[RED OPE Guias Cumpliendo Depurada]");
    int ordGuiasCumpliendoAcida  = reader.GetOrdinal("[Measures].[RED OPE Guias Cumpliendo Acida]");
    int ordRespExterna           = reader.GetOrdinal("[Measures].[RED OPE Responsabilidad Externa]");

    var fechaCarga = DateTime.Now;

    // Cargar todas las filas del cubo en un DataTable en memoria
    // Dimensiones ROWS (índices en el reader):
    //   0: [TIEMPO].[Año]            → inyectado como anio
    //   1: [TIEMPO].[MesDelAño]      → ignorado
    //   2: [TIEMPO].[MONTH OF YEAR]  → ignorado
    //   3: [TIEMPO].[Dia]            → inyectado como dia
    //   4: [MOXP MODO PAGO].[MODO PADO]
    //   5: [DIM_GEOGRAFIA_CONCEPTO].[Nombre Concepto]
    //   6: [DIM_GEOGRAFIA_DESTINO].[Nombre Ciudad]
    //   7: [DIM_GEOGRAFIA_ORIGEN].[Nombre Ciudad]
    //   8: [RESPONSABLE].[RESPONSABLE]
    var dt = new System.Data.DataTable();
    dt.Columns.Add("Anio",                          typeof(int));
    dt.Columns.Add("Mes",                           typeof(int));
    dt.Columns.Add("Dia",                           typeof(int));
    dt.Columns.Add("ModoPago",                      typeof(string));
    dt.Columns.Add("NombreConcepto",                typeof(string));
    dt.Columns.Add("CiudadDestino",                 typeof(string));
    dt.Columns.Add("CiudadOrigen",                  typeof(string));
    dt.Columns.Add("Responsable",                   typeof(string));
    dt.Columns.Add("RedOpeRespServientrega",         typeof(decimal));
    dt.Columns.Add("RedOpeRespCliente",              typeof(decimal));
    dt.Columns.Add("RedOpeGuiasCumpliendoDepurada",  typeof(decimal));
    dt.Columns.Add("RedOpeGuiasCumpliendoAcida",     typeof(decimal));
    dt.Columns.Add("RedOpeRespExterna",              typeof(decimal));
    dt.Columns.Add("FechaCarga",                    typeof(DateTime));

    while (reader.Read())
    {
        var rawRespServ  = reader.GetValue(ordRespServientrega);
        var rawRespCli   = reader.GetValue(ordRespCliente);
        var rawGuiasDep  = reader.GetValue(ordGuiasCumpliendoDep);
        var rawGuiasAcid = reader.GetValue(ordGuiasCumpliendoAcida);
        var rawRespExt   = reader.GetValue(ordRespExterna);

        dt.Rows.Add(
            anio, mes, dia,
            NullSafe(reader[4]),  // ModoPago
            NullSafe(reader[5]),  // NombreConcepto
            NullSafe(reader[6]),  // CiudadDestino
            NullSafe(reader[7]),  // CiudadOrigen
            NullSafe(reader[8]),  // Responsable
            rawRespServ  is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawRespServ),
            rawRespCli   is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawRespCli),
            rawGuiasDep  is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawGuiasDep),
            rawGuiasAcid is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawGuiasAcid),
            rawRespExt   is DBNull ? DBNull.Value : (object)Convert.ToDecimal(rawRespExt),
            fechaCarga
        );
    }

    if (dt.Rows.Count == 0) return 0;

    // Enviar todas las filas de una sola vez con SqlBulkCopy
    using var bulk = new SqlBulkCopy(conn)
    {
        DestinationTableName = "TMP.FAC_CONSUMO_CUBO_GETPV2",
        BatchSize            = 5000,
        BulkCopyTimeout      = 300
    };

    // Mapeo explícito columna DataTable → columna SQL Server
    foreach (System.Data.DataColumn col in dt.Columns)
        bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);

    bulk.WriteToServer(dt);
    return dt.Rows.Count;
}

// ─── Helpers ──────────────────────────────────────────────────────────────────
static object NullSafe(object value) =>
    value is null || value is DBNull ? DBNull.Value : value;

static void TruncateTargetTable(SqlConnection conn)
{
    using var cmd = new SqlCommand("TRUNCATE TABLE TMP.FAC_CONSUMO_CUBO_GETPV2", conn);
    cmd.ExecuteNonQuery();
    Console.WriteLine("Tabla TMP.FAC_CONSUMO_CUBO_GETPV2 truncada.");
}

static void EnsureTargetTable(SqlConnection conn)
{
    const string ddl = """
        -- Crear esquema TMP si no existe
        IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'TMP')
            EXEC('CREATE SCHEMA TMP');

        -- Crear tabla de staging para la ETL de SSIS
        IF NOT EXISTS (
            SELECT 1 FROM sys.tables WHERE name = 'FAC_CONSUMO_CUBO_GETPV2' AND schema_id = SCHEMA_ID('TMP')
        )
        BEGIN
            CREATE TABLE TMP.FAC_CONSUMO_CUBO_GETPV2
            (
                Id                              INT IDENTITY(1,1) PRIMARY KEY,
                Anio                            INT           NOT NULL,
                Mes                             INT           NOT NULL,
                Dia                             INT           NOT NULL,
                ModoPago                        NVARCHAR(100) NULL,
                NombreConcepto                  NVARCHAR(200) NULL,
                CiudadDestino                   NVARCHAR(200) NULL,
                CiudadOrigen                    NVARCHAR(200) NULL,
                Responsable                     NVARCHAR(200) NULL,
                RedOpeRespServientrega          DECIMAL(18,2) NULL,
                RedOpeRespCliente               DECIMAL(18,2) NULL,
                RedOpeGuiasCumpliendoDepurada   DECIMAL(18,2) NULL,
                RedOpeGuiasCumpliendoAcida      DECIMAL(18,2) NULL,
                RedOpeRespExterna               DECIMAL(18,2) NULL,
                FechaCarga                      DATETIME      NOT NULL DEFAULT GETDATE()
            );
        END
        """;

    using var cmd = new SqlCommand(ddl, conn);
    cmd.ExecuteNonQuery();
}

// ─── Configuración desde JSON ─────────────────────────────────────────────────
sealed class AppConfig
{
    public OlapConfig Olap { get; init; } = new();
    public SqlConfig  Sql  { get; init; } = new();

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
        var cfg = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (cfg is null)
        {
            Console.Error.WriteLine("[ERROR] El archivo appsettings.json está vacío o mal formado.");
            Environment.Exit(1);
        }

        cfg.Validate();
        return cfg;
    }

    void Validate()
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

sealed class OlapConfig
{
    public string Server           { get; init; } = "";
    public string Database         { get; init; } = "";
    public string Cube             { get; init; } = "";
    public int    DiasAtrasDefault { get; init; } = 30;
}

sealed class SqlConfig
{
    public string Server                  { get; init; } = "";
    public string Database                { get; init; } = "";
    public bool   IntegratedSecurity      { get; init; } = true;
    public bool   TrustServerCertificate  { get; init; } = true;
}

// ─── Parser de argumentos con nombre ─────────────────────────────────────────
// Patrón:  f_ini 20260501 f_fin 20260508
//          f_ini 20260501
//          f_fin 20260508
//          dias  7
// Claves (case-insensitive):
//   f_ini  YYYYMMDD  → fecha inicio del rango
//   f_fin  YYYYMMDD  → fecha fin del rango
//   dias   N         → hoy - N días hasta hoy (alternativa a f_ini/f_fin)
// Si no vienen args se usa el default configurado en DiasAtrasDefault.
sealed class AppArgs
{
    const string Fmt = "yyyyMMdd";

    public DateTime FechaInicio { get; private init; }
    public DateTime FechaFin    { get; private init; }

    public static AppArgs Parse(string[] args, int diasDefault)
    {
        var hoy   = DateTime.Today;
        var tabla = BuildTable(args);

        DateTime? ini  = Fecha(tabla, "f_ini");
        DateTime? fin  = Fecha(tabla, "f_fin");
        int?      dias = Entero(tabla, "dias");

        if (dias.HasValue)
        {
            if (dias.Value < 1) Abort("'dias' debe ser un número positivo. Ej: dias 7");
            ini = hoy.AddDays(-dias.Value);
            fin ??= hoy;
        }

        ini ??= fin.HasValue ? fin.Value.AddDays(-diasDefault) : hoy.AddDays(-diasDefault);
        fin ??= hoy;

        if (ini > fin)
            Abort($"f_ini ({ini:yyyyMMdd}) no puede ser mayor que f_fin ({fin:yyyyMMdd}).");

        return new AppArgs { FechaInicio = ini.Value, FechaFin = fin.Value };
    }

    static Dictionary<string, string> BuildTable(string[] args)
    {
        var dic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < args.Length; i += 2)
            dic[args[i]] = args[i + 1];
        return dic;
    }

    static DateTime? Fecha(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!DateTime.TryParseExact(raw, Fmt, null,
                System.Globalization.DateTimeStyles.None, out var d))
            Abort($"'{key}' tiene formato inválido: '{raw}'. Use {Fmt}. Ej: {key} 20260501");
        return d;
    }

    static int? Entero(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!int.TryParse(raw, out int n))
            Abort($"'{key}' debe ser un número entero. Ej: {key} 7");
        return n;
    }

    static void Abort(string msg)
    {
        Console.Error.WriteLine($"[ERROR] {msg}");
        Console.Error.WriteLine("Uso: AppConsumoCubos_GETPV2.exe [f_ini YYYYMMDD] [f_fin YYYYMMDD] [dias N]");
        Environment.Exit(1);
    }
}


/*
Notas importantes:

Formas de llamarlo

# Rango explícito (desde ETL/SSIS)
AppConsumoCubos_GETPV2.exe f_ini 20260501 f_fin 20260508

# Solo fecha inicio → hasta hoy
AppConsumoCubos_GETPV2.exe f_ini 20260501

# Solo fecha fin → desde hoy-30días hasta esa fecha
AppConsumoCubos_GETPV2.exe f_fin 20260508

# Días hacia atrás desde hoy
AppConsumoCubos_GETPV2.exe dias 7

# Sin args → hoy - DiasAtrasDefault (10) días hasta hoy
AppConsumoCubos_GETPV2.exe


*/
