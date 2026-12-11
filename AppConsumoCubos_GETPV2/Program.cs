using AppConsumoCubos_GETPV2.Config;
using AppConsumoCubos_GETPV2.Models;
using AppConsumoCubos_GETPV2.Services;

class Program
{
    static async Task Main(string[] args)
    {

        string logPath = Path.Combine(AppContext.BaseDirectory, "error.log");

        try
        {
            const string ConfigPath = @"\\t_serv-dbi01\T\App_Consumir_cubos\GETPV2\config\appsettings.json";
            var config = AppConfig.Load(ConfigPath);

            var appArgs = AppArgs.Parse(args, config.Olap.DiasAtrasDefault);

            Console.WriteLine($"Inicio: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            Console.WriteLine($"Rango:  {appArgs.FechaInicio:yyyyMMdd} → {appArgs.FechaFin:yyyyMMdd}  ({(appArgs.FechaFin - appArgs.FechaInicio).Days + 1} días)");

            var mdxBuilder = new MdxBuilder(config.Olap.Cube);

            using var olapRepo = new OlapRepository(config.BuildOlapConnectionString());
            Console.WriteLine($"Conectado al cubo: {config.Olap.Cube} en {config.Olap.Server}");

            using var sqlRepo = new SqlRepository(config.BuildSqlConnectionString());
            Console.WriteLine("Conectado a SQL Server destino.");

            sqlRepo.EnsureTargetTable();
            sqlRepo.TruncateTargetTable();

            var orchestrator = new EtlOrchestrator(olapRepo, sqlRepo, mdxBuilder);
            int totalFilas = orchestrator.Run(appArgs.FechaInicio, appArgs.FechaFin);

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


        Environment.Exit(0);


        /*
        Formas de llamarlo

        # Rango explícito (desde ETL/SSIS)
        AppConsumoCubos_GETPV2.exe f_ini 20260501 f_fin 20260508

        # Solo fecha inicio → hasta hoy
        AppConsumoCubos_GETPV2.exe f_ini 20260501

        # Solo fecha fin → desde hoy-30días hasta esa fecha
        AppConsumoCubos_GETPV2.exe f_fin 20260508

        # Días hacia atrás desde hoy
        AppConsumoCubos_GETPV2.exe dias 7

        # Sin args → hoy - DiasAtrasDefault días hasta hoy
        AppConsumoCubos_GETPV2.exe
        */
    }
}