 SELECT NON EMPTY 
        { 
        [Measures].[RED OPE Responsabilidad Servientrega], 
        [Measures].[RED OPE Responsabilidad Cliente], 
        [Measures].[RED OPE Guias Cumpliendo Depurada], 
        [Measures].[RED OPE Guias Cumpliendo Acida], 
        [Measures].[Tiempo Oferta RED OPE Hrs_V2], 
        [Measures].[Tiempo Ejecutado Hrs_V2], 
        [Measures].[Cant Guias TProm RED_V2], 
        [Measures].[RED OPE Responsabilidad Externa] 
        } ON COLUMNS, NON EMPTY { (
            [TIEMPO].[Año].[Año].ALLMEMBERS * 
            [TIEMPO].[Dia].[Dia].ALLMEMBERS * 
            [TIEMPO].[MesDelAño].[MesDelAño].ALLMEMBERS * 
            [TIEMPO].[MONTH OF YEAR].[MONTH OF YEAR].ALLMEMBERS * 
            [DIM_GEOGRAFIA_CONCEPTO].[Nombre Concepto].[Nombre Concepto].ALLMEMBERS * 
            [DIM_GEOGRAFIA_DESTINO].[Dim_Geografia_Destino].[Nombre Ciudad].ALLMEMBERS * 
            [RESPONSABLE].[RESPONSABLE].[RESPONSABLE].ALLMEMBERS 
            )} 
        DIMENSION PROPERTIES MEMBER_CAPTION, MEMBER_UNIQUE_NAME 
        ON ROWS FROM ( 
            SELECT ( { [TIEMPO].[Dia].&[4] } ) 
            ON COLUMNS FROM ( 
            SELECT ( { [TIEMPO].[MONTH OF YEAR].&[12] } ) 
            ON COLUMNS FROM ( 
            SELECT ( { [TIEMPO].[Año].&[2026] } ) 
            ON COLUMNS FROM [- GUIAS_ENTREGADAS_TIEMPO_PROMESA_RED_V2]))) 
            CELL PROPERTIES 
            VALUE, 
            BACK_COLOR, 
            FORE_COLOR, 
            FORMATTED_VALUE, 
            FORMAT_STRING, 
            FONT_NAME, 
            FONT_SIZE, 
            FONT_FLAGS






