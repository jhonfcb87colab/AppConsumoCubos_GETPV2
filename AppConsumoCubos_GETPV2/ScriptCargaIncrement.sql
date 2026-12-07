-- =============================================
-- CARGA INCREMENTAL: FAC_CONSUMO_CUBO_GETPV2
-- SOURCE : [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2]
-- TARGET : [SIG_COL_LOGISTICA_DW].[FAC].[FAC_CONSUMO_CUBO_GETPV2]
-- ESTRATEGIA: Bucle por TIME_ID — DELETE en batches + INSERT con CTE por dia
--   * Evita DELETE masivo en una sola transaccion (lock escalation, log saturado)
--   * Cada TIME_ID es una unidad atomica: DELETE batch + INSERT directo sin paginar global
-- PREREQUISITO INDICES (una sola vez si no existen):
--   CREATE INDEX IX_TMP_TIMEID ON [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2]
--       (Anio, Mes, Dia)
--   CREATE INDEX IX_FAC_TIMEID ON [SIG_COL_LOGISTICA_DW].[FAC].[FAC_CONSUMO_CUBO_GETPV2]
--       (TIME_ID)
-- =============================================

SET NOCOUNT ON;

-- -----------------------------------------------
-- Variables de control
-- -----------------------------------------------
DECLARE @DeleteBatch        INT      = 5000;
DECLARE @CurrentTimeId      INT;
DECLARE @RowsDeleted        INT;
DECLARE @RowsInserted       INT;
DECLARE @TotalDeleted       INT      = 0;
DECLARE @TotalInserted      INT      = 0;
DECLARE @BatchNumber        INT      = 1;
DECLARE @DeleteSubBatch     INT      = 0;
DECLARE @InicioTotal        DATETIME = GETDATE();
DECLARE @InicioBatch        DATETIME;
DECLARE @SegsBatch          INT;
DECLARE @SegsTotales        INT;
DECLARE @PctAvance          DECIMAL(5,1);

-- -----------------------------------------------
-- Rango incremental: se toma directamente de TMP
-- -----------------------------------------------
DECLARE @FechaDesde DATE = (
    SELECT MIN(CONVERT(DATE, DATEFROMPARTS(Anio, Mes, Dia)))
    FROM [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2] WITH (NOLOCK)
);
DECLARE @FechaHasta DATE = (
    SELECT MAX(CONVERT(DATE, DATEFROMPARTS(Anio, Mes, Dia)))
    FROM [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2] WITH (NOLOCK)
);

DECLARE @TimeIdDesde INT = CONVERT(INT, CONVERT(DATETIME, @FechaDesde));
DECLARE @TimeIdHasta INT = CONVERT(INT, CONVERT(DATETIME, @FechaHasta));

-- -----------------------------------------------
-- Tabla de control: un registro por TIME_ID
-- La columna Procesado permite reanudar si se interrumpe
-- -----------------------------------------------
IF OBJECT_ID('tempdb..#TimeIds') IS NOT NULL DROP TABLE #TimeIds;

SELECT DISTINCT
    CONVERT(INT, CONVERT(DATETIME, DATEFROMPARTS(Anio, Mes, Dia))) AS TIME_ID,
    CAST(0 AS BIT)                                                 AS Procesado
INTO #TimeIds
FROM [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2] WITH (NOLOCK)
WHERE CONVERT(INT, CONVERT(DATETIME, DATEFROMPARTS(Anio, Mes, Dia)))
      BETWEEN @TimeIdDesde AND @TimeIdHasta;

CREATE CLUSTERED INDEX CX_TimeIds ON #TimeIds (TIME_ID);

DECLARE @TotalTimeIds INT = (SELECT COUNT(*) FROM #TimeIds);

PRINT '============================================================';
PRINT CONCAT(' INICIO CARGA INCREMENTAL  >>  ', CONVERT(VARCHAR, @InicioTotal, 120));
PRINT CONCAT(' Rango        : ', @FechaDesde, ' al ', @FechaHasta);
PRINT CONCAT(' TIME_IDs     : ', @TotalTimeIds, ' dias a procesar');
PRINT CONCAT(' Delete batch : ', @DeleteBatch, ' filas/sub-batch');
PRINT '============================================================';

-- =============================================
-- BUCLE PRINCIPAL: un TIME_ID por iteracion
-- =============================================
WHILE EXISTS (SELECT 1 FROM #TimeIds WHERE Procesado = 0)
BEGIN

    SET @InicioBatch = GETDATE();

    -- Tomar el siguiente TIME_ID pendiente
    SELECT TOP 1 @CurrentTimeId = TIME_ID
    FROM   #TimeIds
    WHERE  Procesado = 0
    ORDER BY TIME_ID;

    SET @PctAvance = CAST((@BatchNumber - 1) AS DECIMAL(9,1)) / NULLIF(@TotalTimeIds, 0) * 100;

    PRINT '';
    PRINT '------------------------------------------------------------';
    PRINT CONCAT(' DIA ', @BatchNumber, '/', @TotalTimeIds,
                 '  (', FORMAT(@PctAvance,'N1'), '% completado)',
                 '  >>  TIME_ID: ', @CurrentTimeId,
                 '  >>  ', CONVERT(VARCHAR, GETDATE(), 120));
    PRINT '------------------------------------------------------------';

    -- -------------------------------------------
    -- PASO 1: DELETE en batches para este TIME_ID
    -- -------------------------------------------
    SET @RowsDeleted    = 0;
    SET @DeleteSubBatch = 0;

    PRINT CONCAT('  [DELETE] Iniciando eliminacion TIME_ID=', @CurrentTimeId, '...');

    WHILE 1 = 1
    BEGIN
        DELETE TOP (@DeleteBatch)
        FROM [SIG_COL_LOGISTICA_DW].[FAC].[FAC_CONSUMO_CUBO_GETPV2]
        WHERE [TIME_ID] = @CurrentTimeId;

        IF @@ROWCOUNT = 0 BREAK;

        SET @RowsDeleted    = @RowsDeleted    + @@ROWCOUNT;
        SET @TotalDeleted   = @TotalDeleted   + @@ROWCOUNT;
        SET @DeleteSubBatch = @DeleteSubBatch + 1;

        PRINT CONCAT('    sub-batch #', @DeleteSubBatch,
                     '  acumulado eliminado: ', @RowsDeleted,
                     '  >>  ', CONVERT(VARCHAR, GETDATE(), 120));
    END;

    PRINT CONCAT('  [DELETE] OK  >>  Total eliminado este dia: ', @RowsDeleted, ' filas');

    -- -------------------------------------------
    -- PASO 2: INSERT via CTE para este TIME_ID
    -- -------------------------------------------
    PRINT CONCAT('  [INSERT] Iniciando carga TIME_ID=', @CurrentTimeId, '...');

    ;WITH CTE AS (
        SELECT
             Anio
            ,Mes
            ,Dia
            ,ModoPago
            ,NombreConcepto
            ,CPLDestino
            ,CiudadDestino
            ,CPLOrigen
            ,CiudadOrigen
            ,Responsable
            ,ISNULL(RedOpeRespServientrega,       0) AS RedOpeRespServientrega
            ,ISNULL(RedOpeRespCliente,            0) AS RedOpeRespCliente
            ,ISNULL(RedOpeGuiasCumpliendoDepurada,0) AS RedOpeGuiasCumpliendoDepurada
            ,ISNULL(RedOpeGuiasCumpliendoAcida,   0) AS RedOpeGuiasCumpliendoAcida
            ,SUM(ISNULL(TiempoEjecutadoHrs,       0)) AS TiempoEjecutadoHrs
            ,SUM(ISNULL(CantGuiasTPromRed,         0)) AS CantGuiasTPromRed
            ,MAX(FechaCarga)                           AS FechaCarga
        FROM [SIG_COL_LOGISTICA_DW].[TMP].[FAC_CONSUMO_CUBO_GETPV2] WITH (NOLOCK)
        WHERE CONVERT(INT, CONVERT(DATETIME, DATEFROMPARTS(Anio, Mes, Dia))) = @CurrentTimeId
        GROUP BY
             Anio, Mes, Dia
            ,ModoPago
            ,NombreConcepto
            ,CPLDestino
            ,CiudadDestino
            ,CPLOrigen
            ,CiudadOrigen
            ,Responsable
            ,ISNULL(RedOpeRespServientrega,       0)
            ,ISNULL(RedOpeRespCliente,            0)
            ,ISNULL(RedOpeGuiasCumpliendoDepurada,0)
            ,ISNULL(RedOpeGuiasCumpliendoAcida,   0)
    )
    INSERT INTO [SIG_COL_LOGISTICA_DW].[FAC].[FAC_CONSUMO_CUBO_GETPV2]
    (
         [Id]
        ,[TIME_ID]
        ,[Anio]
        ,[Mes]
        ,[Dia]
        ,[Fecha]
        ,[ModoPago]
        ,[NombreConcepto]
        ,[CPLDestino]
        ,[CiudadDestino]
        ,[CPLOrigen]
        ,[CiudadOrigen]
        ,[Responsable]
        ,[RedOpeRespServientrega]
        ,[RedOpeRespCliente]
        ,[RedOpeGuiasCumpliendoDepurada]
        ,[RedOpeGuiasCumpliendoAcida]
        ,[TiempoEjecutadoHrs]
        ,[CantGuiasTPromRed]
        ,[FechaExtraccion]
    )
    SELECT
         ROW_NUMBER() OVER (ORDER BY FechaCarga DESC)                   AS [Id]
        ,CONVERT(INT, CONVERT(DATETIME, DATEFROMPARTS(Anio, Mes, Dia))) AS [TIME_ID]
        ,Anio
        ,Mes
        ,Dia
        ,CONVERT(DATETIME, DATEFROMPARTS(Anio, Mes, Dia))               AS [Fecha]
        ,ModoPago
        ,NombreConcepto
        ,CPLDestino
        ,CiudadDestino
        ,CPLOrigen
        ,CiudadOrigen
        ,Responsable
        ,RedOpeRespServientrega
        ,RedOpeRespCliente
        ,RedOpeGuiasCumpliendoDepurada
        ,RedOpeGuiasCumpliendoAcida
        ,TiempoEjecutadoHrs
        ,CantGuiasTPromRed
        ,FechaCarga                                                      AS [FechaExtraccion]
    FROM CTE;

    SET @RowsInserted  = @@ROWCOUNT;
    SET @TotalInserted = @TotalInserted + @RowsInserted;

    SET @SegsBatch   = DATEDIFF(SECOND, @InicioBatch, GETDATE());
    SET @SegsTotales = DATEDIFF(SECOND, @InicioTotal,  GETDATE());

    PRINT CONCAT('  [INSERT] OK  >>  Insertados: ', @RowsInserted, ' filas');
    PRINT CONCAT('  [TIEMPO] Este dia: ', @SegsBatch, 's',
                 '  |  Transcurrido total: ', @SegsTotales, 's',
                 '  (', (@SegsTotales / 60), ' min)');
    PRINT CONCAT('  [ACUM]   Total eliminado: ', @TotalDeleted,
                 '  |  Total insertado: ', @TotalInserted);

    -- Marcar TIME_ID como completado
    UPDATE #TimeIds SET Procesado = 1 WHERE TIME_ID = @CurrentTimeId;
    SET @BatchNumber = @BatchNumber + 1;

END;

SET @SegsTotales = DATEDIFF(SECOND, @InicioTotal, GETDATE());
PRINT '';
PRINT '============================================================';
PRINT CONCAT(' CARGA INCREMENTAL COMPLETADA  >>  ', CONVERT(VARCHAR, GETDATE(), 120));
PRINT CONCAT(' Total dias procesados : ', @TotalTimeIds);
PRINT CONCAT(' Total eliminados      : ', @TotalDeleted);
PRINT CONCAT(' Total insertados      : ', @TotalInserted);
PRINT CONCAT(' Tiempo total          : ', (@SegsTotales / 60), ' min  ', (@SegsTotales % 60), ' seg');
PRINT '============================================================';

-- Limpieza tabla temporal
IF OBJECT_ID('tempdb..#TimeIds') IS NOT NULL DROP TABLE #TimeIds;


-- =============================================
-- ELIMINAR DATOS HISTORICOS
-- =============================================
-- Regla de retención:
--   Meses 1-2 (enero/febrero): conservar desde inicio del año TRASANTERIOR
--   Resto del año             : conservar desde inicio del año ANTERIOR
-- =============================================

DECLARE @HOY                     DATETIME = GETDATE();
DECLARE @PRIMER_DIA_ANIO_HACE_1  DATETIME = DATEADD(yy,-1, DATEADD(yy, DATEDIFF(yy,0,@HOY), 0));
DECLARE @PRIMER_DIA_ANIO_HACE_2  DATETIME = DATEADD(yy,-2, DATEADD(yy, DATEDIFF(yy,0,@HOY), 0));

DECLARE @LimiteTimeId   INT;
DECLARE @HistBatch      INT      = 10000;
DECLARE @HistDeleted    INT      = 0;
DECLARE @HistSubBatch   INT      = 0;
DECLARE @InicioHist     DATETIME = GETDATE();

IF MONTH(@HOY) IN (1, 2)
    BEGIN
        SET @LimiteTimeId = CONVERT(INT, CONVERT(DATETIME, @PRIMER_DIA_ANIO_HACE_2));
        PRINT '';
        PRINT '============================================================';
        PRINT CONCAT(' HISTORICOS: Eliminando antes de ', CONVERT(DATE, @PRIMER_DIA_ANIO_HACE_2),
                     '  (TIME_ID < ', @LimiteTimeId, ')');
        PRINT CONCAT(' Inicio: ', CONVERT(VARCHAR, @InicioHist, 120));
        PRINT '============================================================';
    END
ELSE
    BEGIN
        SET @LimiteTimeId = CONVERT(INT, CONVERT(DATETIME, @PRIMER_DIA_ANIO_HACE_1));
        PRINT '';
        PRINT '============================================================';
        PRINT CONCAT(' HISTORICOS: Eliminando antes de ', CONVERT(DATE, @PRIMER_DIA_ANIO_HACE_1),
                     '  (TIME_ID < ', @LimiteTimeId, ')');
        PRINT CONCAT(' Inicio: ', CONVERT(VARCHAR, @InicioHist, 120));
        PRINT '============================================================';
    END

-- DELETE historico en batches: evita saturar el log de transacciones
WHILE 1 = 1
BEGIN
    DELETE TOP (@HistBatch)
    FROM [SIG_COL_LOGISTICA_DW].[FAC].[FAC_CONSUMO_CUBO_GETPV2]
    WHERE [TIME_ID] < @LimiteTimeId;

    IF @@ROWCOUNT = 0 BREAK;

    SET @HistDeleted  = @HistDeleted  + @@ROWCOUNT;
    SET @HistSubBatch = @HistSubBatch + 1;

    PRINT CONCAT('  sub-batch #', @HistSubBatch,
                 '  eliminados este batch: ', @@ROWCOUNT,
                 '  acumulado: ', @HistDeleted,
                 '  >>  ', CONVERT(VARCHAR, GETDATE(), 120));
END;

PRINT '';
PRINT CONCAT(' HISTORICOS OK  >>  Total eliminado: ', @HistDeleted, ' filas',
             '  en ', DATEDIFF(SECOND, @InicioHist, GETDATE()), ' seg',
             '  >>  ', CONVERT(VARCHAR, GETDATE(), 120));
