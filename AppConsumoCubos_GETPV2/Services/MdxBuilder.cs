namespace AppConsumoCubos_GETPV2.Services;

internal sealed class MdxBuilder
{
    private readonly string _cube;

    public MdxBuilder(string cube) => _cube = cube;

    public string Build(int anio, int mes, int dia) => $$"""
        SELECT
            NON EMPTY {
                [Measures].[RED OPE Responsabilidad Servientrega],
                [Measures].[RED OPE Responsabilidad Cliente],
                [Measures].[RED OPE Guias Cumpliendo Depurada],
                [Measures].[RED OPE Guias Cumpliendo Acida],
                [Measures].[Tiempo Ejecutado Hrs_V2],
                [Measures].[Cant Guias TProm RED_V2]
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
                [RESPONSABLE].[RESPONSABLE].[RESPONSABLE].ALLMEMBERS,
                [ESTADO_ENVIO].[Nombre Estado Envio].[Nombre Estado Envio], 
                [UEN_PRODUCTO_SUBPRODUCTO].[UEN_PRODUCTO_SUBPRODUCTO].[Nombre Uen],
                [CLIENTE_CON_MOVIMIENTO].[Nombre Cliente].[Nombre Cliente]
            )}
        ON ROWS
        FROM (
            SELECT ({ [TIEMPO].[MONTH OF YEAR].&[{{mes}}] })
            ON COLUMNS FROM (
                SELECT ({ [TIEMPO].[Dia].&[{{dia}}] })
                ON COLUMNS FROM (
                    SELECT ({ [TIEMPO].[Año].&[{{anio}}] })
                    ON COLUMNS FROM [{{_cube}}]
                )
            )
        )
        CELL PROPERTIES VALUE
        """;
}
