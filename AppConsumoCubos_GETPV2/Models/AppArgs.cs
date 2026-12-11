namespace AppConsumoCubos_GETPV2.Models;

internal sealed class AppArgs
{
    private const string Fmt = "yyyyMMdd";

    public DateTime FechaInicio { get; private init; }
    public DateTime FechaFin    { get; private init; }

    // Patrón:  f_ini 20260501 f_fin 20260508
    //          f_ini 20260501
    //          f_fin 20260508
    //          dias  7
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

    private static Dictionary<string, string> BuildTable(string[] args)
    {
        var dic = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i + 1 < args.Length; i += 2)
            dic[args[i]] = args[i + 1];
        return dic;
    }

    private static DateTime? Fecha(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!DateTime.TryParseExact(raw, Fmt, null,
                System.Globalization.DateTimeStyles.None, out var d))
            Abort($"'{key}' tiene formato inválido: '{raw}'. Use {Fmt}. Ej: {key} 20260501");
        return d;
    }

    private static int? Entero(Dictionary<string, string> t, string key)
    {
        if (!t.TryGetValue(key, out var raw)) return null;
        if (!int.TryParse(raw, out int n))
            Abort($"'{key}' debe ser un número entero. Ej: {key} 7");
        return n;
    }

    private static void Abort(string msg)
    {
        Console.Error.WriteLine($"[ERROR] {msg}");
        Console.Error.WriteLine("Uso: AppConsumoCubos_GETPV2.exe [f_ini YYYYMMDD] [f_fin YYYYMMDD] [dias N]");
        Environment.Exit(1);
    }
}
