# AppConsumoCubos_GETPV2

Aplicación de consola .NET que extrae datos del cubo OLAP **GUIAS_ENTREGADAS_TIEMPO_PROMESA_RED_V2** (Analysis Services) y los carga en SQL Server como staging para procesos ETL/SSIS.

---

## Arquitectura general

```
┌─────────────────────────────────────────────────────────────────┐
│                        FUENTE DE DATOS                          │
│                                                                 │
│   SQL Server Analysis Services (SSAS)                          │
│   Servidor : serv-dbi01                                         │
│   Base     : SIG_COL_LOGISTICA                                  │
│   Cubo     : [- GUIAS_ENTREGADAS_TIEMPO_PROMESA_RED_V2]         │
└───────────────────────────────┬─────────────────────────────────┘
                                │  MDX (ADOMD.NET)
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│                   AppConsumoCubos_GETPV2.exe                    │
│                   Consola .NET 8  ·  win-x64                    │
│                                                                 │
│   1. Lee appsettings.json desde ruta de red                     │
│   2. Resuelve rango de fechas (args o default)                  │
│   3. Bucle día a día → ejecuta MDX → SqlBulkCopy                │
└───────────────────────────────┬─────────────────────────────────┘
                                │  SqlBulkCopy (ADO.NET)
                                ▼
┌─────────────────────────────────────────────────────────────────┐
│                       DESTINO SQL SERVER                        │
│                                                                 │
│   Servidor : D_SERV-DBI01                                       │
│   Base     : SIG_COL_LOGISTICA_DW                               │
│   Tabla    : TMP.FAC_CONSUMO_CUBO_GETPV2                        │
└─────────────────────────────────────────────────────────────────┘
```

---

## Flujo de ejecución

```
                    AppConsumoCubos_GETPV2.exe
                             │
                             ▼
                  ┌─────────────────────┐
                  │  Leer appsettings   │
                  │  desde ruta de red  │
                  └──────────┬──────────┘
                             │
                             ▼
                  ┌─────────────────────┐
                  │  Resolver rango de  │
                  │  fechas (args/CLI)  │
                  └──────────┬──────────┘
                             │
               ┌─────────────┴──────────────┐
               ▼                            ▼
   ┌───────────────────┐        ┌───────────────────┐
   │  Conectar SSAS    │        │  Conectar SQL Srv  │
   │  (ADOMD.NET)      │        │  (ADO.NET)         │
   └─────────┬─────────┘        └─────────┬──────────┘
             │                            │
             │                            ▼
             │                 ┌───────────────────┐
             │                 │  EnsureTargetTable │
             │                 │  TruncateTable     │
             │                 └─────────┬──────────┘
             │                           │
             └──────────────┬────────────┘
                            │
                            ▼
              ┌─────────────────────────┐
              │  for fecha = ini → fin  │◄──────────┐
              └────────────┬────────────┘           │
                           │                        │
                           ▼                        │
              ┌─────────────────────────┐           │
              │  BuildMdx(año,mes,dia)  │           │
              └────────────┬────────────┘           │
                           │                        │
                           ▼                        │
              ┌─────────────────────────┐           │
              │  AdomdCommand.Execute   │           │
              │  Reader                 │           │
              └────────────┬────────────┘           │
                           │                        │
                           ▼                        │
              ┌─────────────────────────┐           │
              │  InsertRows             │           │
              │  → DataTable            │           │
              │  → SqlBulkCopy          │           │
              └────────────┬────────────┘           │
                           │                        │
                           ▼                        │
              ┌─────────────────────────┐           │
              │  fecha < fechaFin ?     │───Si──────┘
              └────────────┬────────────┘
                           │ No
                           ▼
              ┌─────────────────────────┐
              │  FIN  ·  Exit(0)        │
              └─────────────────────────┘
```

---

## Estructura del proyecto

```
AppConsumoCubos_GETPV2/                   ← Repositorio Git
│
├── AppConsumoCubos_GETPV2.slnx           ← Solución Visual Studio
├── README.md
├── .gitignore
│
└── AppConsumoCubos_GETPV2/               ← Proyecto C#
    ├── AppConsumoCubos_GETPV2.csproj     ← .NET 8, win-x64, self-contained
    ├── Program.cs                        ← Lógica principal (top-level statements)
    ├── ScriptMDX.sql                     ← Query MDX de referencia del cubo
    └── appsettings.example.json          ← Plantilla de configuración
```

---

## Configuración (`appsettings.json`)

El archivo **no se incluye en el repositorio**. Vive en la ruta de red:

```
\\t_serv-dbi01\T\App_Consumir_cubos\GETPV2\config\appsettings.json
```

```json
{
  "Olap": {
    "Server":           "serv-dbi01",
    "Database":         "SIG_COL_LOGISTICA",
    "Cube":             "- GUIAS_ENTREGADAS_TIEMPO_PROMESA_RED_V2",
    "DiasAtrasDefault": 3
  },
  "Sql": {
    "Server":                "D_SERV-DBI01",
    "Database":              "SIG_COL_LOGISTICA_DW",
    "IntegratedSecurity":    true,
    "TrustServerCertificate": true
  }
}
```

> **Importante:** el nombre del cubo en `Olap.Cube` debe ir **sin corchetes** `[ ]`.
> El template MDX los agrega automáticamente al construir la consulta.

---

## Tabla destino

**`SIG_COL_LOGISTICA_DW › TMP.FAC_CONSUMO_CUBO_GETPV2`**

| Columna | Tipo | Origen |
|---|---|---|
| `Id` | INT IDENTITY PK | Auto |
| `Anio` | INT | Argumento fecha |
| `Mes` | INT | Argumento fecha |
| `Dia` | INT | Argumento fecha |
| `ModoPago` | NVARCHAR(100) | `[MOXP MODO PAGO].[MODO PADO]` |
| `NombreConcepto` | NVARCHAR(200) | `[DIM_GEOGRAFIA_CONCEPTO].[Nombre Concepto]` |
| `CiudadDestino` | NVARCHAR(200) | `[DIM_GEOGRAFIA_DESTINO].[Nombre Ciudad]` |
| `CiudadOrigen` | NVARCHAR(200) | `[DIM_GEOGRAFIA_ORIGEN].[Nombre Ciudad]` |
| `Responsable` | NVARCHAR(200) | `[RESPONSABLE].[RESPONSABLE]` |
| `RedOpeRespServientrega` | DECIMAL(18,2) | `[Measures].[RED OPE Responsabilidad Servientrega]` |
| `RedOpeRespCliente` | DECIMAL(18,2) | `[Measures].[RED OPE Responsabilidad Cliente]` |
| `RedOpeGuiasCumpliendoDepurada` | DECIMAL(18,2) | `[Measures].[RED OPE Guias Cumpliendo Depurada]` |
| `RedOpeGuiasCumpliendoAcida` | DECIMAL(18,2) | `[Measures].[RED OPE Guias Cumpliendo Acida]` |
| `TiempoEjecutadoHrs` | DECIMAL(18,4) | `[Measures].[Tiempo Ejecutado Hrs_V2]` |
| `CantGuiasTPromRed` | DECIMAL(18,2) | `[Measures].[Cant Guias TProm RED_V2]` |
| `FechaCarga` | DATETIME | `GETDATE()` |

La tabla se **crea automáticamente** si no existe y se **trunca** al inicio de cada ejecución.

---

## Argumentos de línea de comandos

| Forma | Descripción |
|---|---|
| _(sin args)_ | Desde hoy − `DiasAtrasDefault` (3) días hasta hoy |
| `f_ini 20260501 f_fin 20260508` | Rango explícito |
| `f_ini 20260501` | Desde esa fecha hasta hoy |
| `f_fin 20260508` | Desde hoy − 3 días hasta esa fecha |
| `dias 7` | Desde hoy − 7 días hasta hoy |

---

## Publicación y ejecución

### Compilar ejecutable self-contained (win-x64)

```bash
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained true
```

### Compilar sin incluir runtime (requiere .NET instalado en destino)

```bash
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false
```

### Publicar en carpeta específica

```bash
dotnet publish -c Release -o .\publish
```

### Ejemplos de llamada

```powershell
# Rango explícito (desde ETL/SSIS)
.\AppConsumoCubos_GETPV2.exe f_ini 20260501 f_fin 20260508

# Solo fecha inicio → hasta hoy
.\AppConsumoCubos_GETPV2.exe f_ini 20260501

# Solo fecha fin → desde hoy-3días hasta esa fecha
.\AppConsumoCubos_GETPV2.exe f_fin 20260508

# Días hacia atrás desde hoy
.\AppConsumoCubos_GETPV2.exe dias 7

# Sin args → hoy - 3 días hasta hoy
.\AppConsumoCubos_GETPV2.exe
```

---

## Dependencias NuGet

| Paquete | Versión | Uso |
|---|---|---|
| `Microsoft.AnalysisServices.AdomdClient.NetCore.retail.amd64` | 19.84.1 | Conexión y consulta MDX al cubo SSAS |
| `Microsoft.Data.SqlClient` | 5.2.2 | Inserción en SQL Server (SqlBulkCopy) |

---

## Logs de error

Si ocurre una excepción, se escribe en `error.log` junto al `.exe`:

```
\\ruta\al\exe\error.log
```

El archivo acumula entradas con timestamp, nombre de máquina, usuario y stack trace completo.
