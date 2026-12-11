namespace AppConsumoCubos_GETPV2.Services;

internal sealed class EtlOrchestrator
{
    private readonly OlapRepository _olapRepo;
    private readonly SqlRepository  _sqlRepo;
    private readonly MdxBuilder     _mdxBuilder;

    public EtlOrchestrator(OlapRepository olapRepo, SqlRepository sqlRepo, MdxBuilder mdxBuilder)
    {
        _olapRepo   = olapRepo;
        _sqlRepo    = sqlRepo;
        _mdxBuilder = mdxBuilder;
    }

    public int Run(DateTime fechaInicio, DateTime fechaFin)
    {
        int totalFilas = 0;

        for (DateTime fecha = fechaInicio; fecha <= fechaFin; fecha = fecha.AddDays(1))
        {
            int anio = fecha.Year;
            int mes  = fecha.Month;
            int dia  = fecha.Day;

            Console.Write($"Procesando {fecha:yyyy-MM-dd}... ");

            string    mdx    = _mdxBuilder.Build(anio, mes, dia);
            var       source = _olapRepo.ExecuteMdx(mdx);
            int       filas  = _sqlRepo.InsertRows(source, anio, mes, dia);

            if (filas == 0)
                Console.WriteLine("Sin datos para esta fecha (cubo vacío).");
            else
            {
                totalFilas += filas;
                Console.WriteLine($"{filas} filas insertadas.");
            }
        }

        return totalFilas;
    }
}
