using Microsoft.Data.SqlClient;
using System.Data;
using AppConsumoCubos_GETPV2.Helpers;

namespace AppConsumoCubos_GETPV2.Services;

internal sealed class SqlRepository : IDisposable
{
    private const string TargetTable = "TMP.FAC_CONSUMO_CUBO_GETPV2";

    private readonly SqlConnection _conn;

    public SqlRepository(string connectionString)
    {
        _conn = new SqlConnection(connectionString);
        _conn.Open();
    }

    public void EnsureTargetTable()
    {
        const string ddl = """
            IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = 'TMP')
                EXEC('CREATE SCHEMA TMP');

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
                    CPLDestino                      NVARCHAR(200) NULL,
                    CiudadDestino                   NVARCHAR(200) NULL,
                    CPLOrigen                       NVARCHAR(200) NULL,
                    CiudadOrigen                    NVARCHAR(200) NULL,
                    Responsable                     NVARCHAR(200) NULL,
                    NombreEstadoEnvio               NVARCHAR(200) NULL,
                    NombreUen                       NVARCHAR(200) NULL,
                    NombreCliente                   NVARCHAR(300) NULL,
                    RedOpeRespServientrega          DECIMAL(18,2) NULL,
                    RedOpeRespCliente               DECIMAL(18,2) NULL,
                    RedOpeGuiasCumpliendoDepurada   DECIMAL(18,2) NULL,
                    RedOpeGuiasCumpliendoAcida      DECIMAL(18,2) NULL,
                    TiempoEjecutadoHrs              DECIMAL(18,4) NULL,
                    CantGuiasTPromRed               DECIMAL(18,2) NULL,
                    FechaCarga                      DATETIME      NOT NULL DEFAULT GETDATE()
                );
            END
            """;

        using var cmd = new SqlCommand(ddl, _conn);
        cmd.ExecuteNonQuery();
    }

    public void TruncateTargetTable()
    {
        using var cmd = new SqlCommand($"TRUNCATE TABLE {TargetTable}", _conn);
        cmd.ExecuteNonQuery();
        Console.WriteLine($"Tabla {TargetTable} truncada.");
    }

    public int InsertRows(DataTable source, int anio, int mes, int dia)
    {
        if (source.Rows.Count == 0) return 0;

        var dt = BuildStagingTable(source, anio, mes, dia);

        using var bulk = new SqlBulkCopy(_conn)
        {
            DestinationTableName = TargetTable,
            BatchSize            = 5000,
            BulkCopyTimeout      = 300
        };

        foreach (DataColumn col in dt.Columns)
            bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);

        bulk.WriteToServer(dt);
        return dt.Rows.Count;
    }

    private static DataTable BuildStagingTable(DataTable source, int anio, int mes, int dia)
    {
        // Nombres de columnas devueltos por AdomdDataAdapter.Fill()
        const string ColModoPago       = "[MOXP MODO PAGO].[MODO PADO].[MODO PADO].[MEMBER_CAPTION]";
        const string ColNombreConcepto = "[DIM_GEOGRAFIA_CONCEPTO].[Nombre Concepto].[Nombre Concepto].[MEMBER_CAPTION]";
        const string ColCPLDestino     = "[DIM_GEOGRAFIA_DESTINO].[Dim_Geografia_Destino].[NOMBRE CPL].[MEMBER_CAPTION]";
        const string ColCiudadDestino  = "[DIM_GEOGRAFIA_DESTINO].[Dim_Geografia_Destino].[Nombre Ciudad].[MEMBER_CAPTION]";
        const string ColCPLOrigen      = "[DIM_GEOGRAFIA_ORIGEN].[Dim_Geografia_Origen].[NOMBRE CPL].[MEMBER_CAPTION]";
        const string ColCiudadOrigen   = "[DIM_GEOGRAFIA_ORIGEN].[Dim_Geografia_Origen].[Nombre Ciudad].[MEMBER_CAPTION]";
        const string ColResponsable      = "[RESPONSABLE].[RESPONSABLE].[RESPONSABLE].[MEMBER_CAPTION]";
        const string ColEstadoEnvio      = "[ESTADO_ENVIO].[Nombre Estado Envio].[Nombre Estado Envio].[MEMBER_CAPTION]";
        const string ColNombreUen        = "[UEN_PRODUCTO_SUBPRODUCTO].[UEN_PRODUCTO_SUBPRODUCTO].[Nombre Uen].[MEMBER_CAPTION]";
        const string ColNombreCliente    = "[CLIENTE_CON_MOVIMIENTO].[Nombre Cliente].[Nombre Cliente].[MEMBER_CAPTION]";
        const string ColRespServ         = "[Measures].[RED OPE Responsabilidad Servientrega]";
        const string ColRespCli        = "[Measures].[RED OPE Responsabilidad Cliente]";
        const string ColGuiasDep       = "[Measures].[RED OPE Guias Cumpliendo Depurada]";
        const string ColGuiasAcida     = "[Measures].[RED OPE Guias Cumpliendo Acida]";
        const string ColTiempoEjec     = "[Measures].[Tiempo Ejecutado Hrs_V2]";
        const string ColCantGuias      = "[Measures].[Cant Guias TProm RED_V2]";

        object Dim(DataRow row, string col) =>
            source.Columns.Contains(col) ? DataConverter.NullSafe(row[col]) : DBNull.Value;
        object Med(DataRow row, string col) =>
            source.Columns.Contains(col) ? DataConverter.SafeDecimal(row[col]) : DBNull.Value;

        var dt = new DataTable();
        dt.Columns.Add("Anio",                          typeof(int));
        dt.Columns.Add("Mes",                           typeof(int));
        dt.Columns.Add("Dia",                           typeof(int));
        dt.Columns.Add("ModoPago",                      typeof(string));
        dt.Columns.Add("NombreConcepto",                typeof(string));
        dt.Columns.Add("CPLDestino",                    typeof(string));
        dt.Columns.Add("CiudadDestino",                 typeof(string));
        dt.Columns.Add("CPLOrigen",                     typeof(string));
        dt.Columns.Add("CiudadOrigen",                  typeof(string));
        dt.Columns.Add("Responsable",                   typeof(string));
        dt.Columns.Add("NombreEstadoEnvio",             typeof(string));
        dt.Columns.Add("NombreUen",                     typeof(string));
        dt.Columns.Add("NombreCliente",                 typeof(string));
        dt.Columns.Add("RedOpeRespServientrega",         typeof(decimal));
        dt.Columns.Add("RedOpeRespCliente",              typeof(decimal));
        dt.Columns.Add("RedOpeGuiasCumpliendoDepurada",  typeof(decimal));
        dt.Columns.Add("RedOpeGuiasCumpliendoAcida",     typeof(decimal));
        dt.Columns.Add("TiempoEjecutadoHrs",             typeof(decimal));
        dt.Columns.Add("CantGuiasTPromRed",              typeof(decimal));
        dt.Columns.Add("FechaCarga",                    typeof(DateTime));

        var fechaCarga = DateTime.Now;
        foreach (DataRow row in source.Rows)
        {
            dt.Rows.Add(
                anio, mes, dia,
                Dim(row, ColModoPago),
                Dim(row, ColNombreConcepto),
                Dim(row, ColCPLDestino),
                Dim(row, ColCiudadDestino),
                Dim(row, ColCPLOrigen),
                Dim(row, ColCiudadOrigen),
                Dim(row, ColResponsable),
                Dim(row, ColEstadoEnvio),
                Dim(row, ColNombreUen),
                Dim(row, ColNombreCliente),
                Med(row, ColRespServ),
                Med(row, ColRespCli),
                Med(row, ColGuiasDep),
                Med(row, ColGuiasAcida),
                Med(row, ColTiempoEjec),
                Med(row, ColCantGuias),
                fechaCarga
            );
        }

        return dt;
    }

    public void Dispose() => _conn.Dispose();
}
