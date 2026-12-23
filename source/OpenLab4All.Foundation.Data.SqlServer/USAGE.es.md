# Integración de OpenLab4All.Foundation.Data.SqlServer 2.x

[English](USAGE.md) · **Español** · [Instalación e inicio rápido](README.es.md)

Utiliza `SqlDataAccess` para conectar tu aplicación con SQL Server. Implementa las interfaces de Foundation.Data 2 y utiliza Microsoft.Data.SqlClient 8. El adaptador tiene como destino .NET Standard 2.1. Los ejemplos utilizan un proyecto .NET 10 con el análisis de nulabilidad habilitado.

## Preparar los ejemplos

Coloca estas directivas al inicio de un archivo C# y los métodos que siguen dentro de una clase de servicio. La aplicación proporciona la configuración de conexión y el token de cancelación. El [inicio rápido](README.es.md) funciona sin objetos de ejemplo.

```csharp
using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Core;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Conversion;
using OpenLab4All.Foundation.Data.Extensions;
using OpenLab4All.Foundation.Data.Mapping;
using OpenLab4All.Foundation.Data.SqlServer;
```

Los ejemplos de base de datos utilizan los contratos de [Setup.sql](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/source/OpenLab4All.Foundation.Data.SqlServer.Tests/Integration/Scripts/Setup.sql). Las pruebas del repositorio crean `ol4a_tests.Stock`, `ol4a_tests.Writes` y tres procedimientos en una base vacía y exclusiva para pruebas. Al finalizar, eliminan esos objetos. Consulta [cómo ejecutar las pruebas de integración](https://github.com/OpenLab4All/openlab4all-foundation-data-sqlserver/blob/main/README.es.md). Para adaptar los métodos a una aplicación, utiliza su esquema, las firmas de sus procedimientos y sus tipos de resultado. Ejecuta los ejemplos de escritura solo con datos desechables e identificadores nuevos.

## Crear el proveedor

```csharp
public static SqlDataAccess CreateAccess(string raw)
{
  var settings = SqlServerConnectionString.Parse(raw);
  settings.ApplicationName = "Inventory";
  settings.ConnectTimeoutSeconds = 15;
  settings.CommandTimeoutSeconds = 30;
  return new SqlDataAccess(settings);
}

public static SqlDataAccess CreateIntegrated(string server, string database)
{
  var settings = new SqlServerConnectionString()
    .WithServer(server)
    .WithDatabase(database)
    .WithIntegratedSecurity();
  return new SqlDataAccess(settings);
}
```

- `new SqlDataAccess(raw)` acepta una cadena de conexión nativa de SqlClient. Utiliza `Parse` si necesitas cambiar algunas opciones y conservar las demás claves del controlador. Las opciones omitidas toman los valores predeterminados de SqlClient.
- `new SqlServerConnectionString()` comienza con `(local)`, `master`, el nombre de aplicación `OpenLab4All`, cifrado obligatorio y validación del certificado. Elige siempre la base de destino. Las pruebas de integración rechazan las bases del sistema.
- Los métodos encadenados modifican el mismo objeto de configuración. `SqlDataAccess` valida y captura la configuración una sola vez. Construye otra instancia si cambias las credenciales o la base de datos. El constructor que recibe `IConnectionString` espera el nombre de proveedor `Microsoft.Data.SqlClient`.
- El constructor no abre la conexión. Utiliza `await db.TestConnectionAsync(token)` para comprobar la conectividad. Esta comprobación no garantiza el acceso a una tabla o procedimiento concreto.

### Autenticación y diagnóstico

Llama a `WithIntegratedSecurity()` para borrar las credenciales SQL guardadas y utilizar autenticación integrada. Para la autenticación de SQL Server, llama a `WithCredentials(user, password)` con valores del almacén de secretos de la aplicación. Este método selecciona `SqlPassword` y desactiva la seguridad integrada. Cambiar a un modo de autenticación incompatible elimina las credenciales guardadas.

`Build()` puede incluir la contraseña. Utiliza `BuildRedacted()` o `GetKeyValues()` para obtener información limitada de diagnóstico. Solo exponen opciones seleccionadas y configuradas explícitamente, como la agrupación de conexiones, los tiempos de espera, el cifrado y la seguridad integrada. Evita mostrar al usuario las excepciones completas, los valores de los parámetros, los datos del servidor y las cadenas de conexión.

Mantén habilitada la validación del certificado. `HostNameInCertificate` especifica el nombre esperado en el certificado cuando difiere de la dirección de conexión. Con cifrado obligatorio, `TrustServerCertificate=true` omite la verificación de identidad. Reserva esa opción para pruebas aisladas cuando corresponda. Consulta [cifrado y validación de certificados en SqlClient](https://learn.microsoft.com/es-es/sql/connect/ado-net/encryption-and-certificate-validation).

### Duración de la conexión y tiempos de espera

| Opción o ámbito | Comportamiento |
|---|---|
| `Pooling`, `MinPoolSize`, `MaxPoolSize` | SqlClient proporciona los valores predeterminados. Cada operación independiente obtiene y libera su propia conexión. |
| `ConnectTimeoutSeconds` | Tiempo disponible para obtener una conexión. |
| `CommandTimeoutSeconds` | Tiempo predeterminado del controlador para los comandos creados desde la conexión. |
| `commandTimeoutSeconds` en `DataCommand` | `null` conserva el valor de la conexión. Cero permite esperar sin límite. Un valor negativo es inválido. |
| Transacción local | Todas las operaciones de la transacción comparten una sesión hasta liberar los recursos. Ejecútalas en secuencia. |

## Elegir el contrato y comprobar el resultado

| Necesidad del servicio | Interfaz que debes inyectar | Operaciones habituales |
|---|---|---|
| Consultas y escrituras | `IDataAccess` | `CreateParameter`, `TestConnectionAsync`, `ExecuteDataSetAsync`, `ExecuteNonQueryAsync`, `ExecuteScalarAsync`, `ExecuteScalarOptionalAsync` |
| Lector de datos abierto | `IDataReaderAccess` | `ExecuteReaderAsync` |
| Transacción local | `ITransactionalDataAccess` | `BeginTransactionAsync` con o sin nivel de aislamiento |
| Trabajo dentro de una transacción abierta | `IDataTransaction` | Operaciones de `IDataAccess`, `CommitAsync`, `RollbackAsync` y liberación de recursos |

El proveedor también ofrece métodos síncronos. Comprueba `Success` antes de leer `Data`. `Info` (1) y `Warning` (2) indican éxito. Muestra el mensaje de advertencia. `Error` (3) y `Critical` (4) indican un fallo. Al convertir un resultado, conserva su severidad, mensaje y excepción original.

## Vincular parámetros y leer un valor

Usa `DataCommand.Procedure` con el nombre del procedimiento y su esquema, o `DataCommand.Text` con SQL fijo. Vincula los valores mediante el proveedor que ejecutará el comando. Mantén los nombres de tablas, columnas y las direcciones de ordenamiento bajo el control de la aplicación.

```csharp
public static async Task ShowQuantityAsync(IDataAccess db, int id, CancellationToken token)
{
  var command = DataCommand.Procedure("ol4a_tests.ReadQuantity",
    new[] { db.CreateParameter("@Id", DbType.Int32, id) });
  var result = await db.ExecuteScalarOptionalAsync<int>(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);

  var quantity = result.Data;
  Console.WriteLine(quantity.State switch
  {
    ScalarState.NoRow => "Item not found.",
    ScalarState.DbNull => "Quantity unknown.",
    _ => $"Quantity = {quantity.Value}"
  });
}
```

| ID de ejemplo | `ScalarState` | Significado |
|---|---|---|
| `1` | `Value` | La cantidad es cero. |
| `2` | `DbNull` | Existe la fila y la primera celda contiene NULL de SQL. |
| `3` | `Value` | La cantidad es siete. |
| `999` | `NoRow` | Ningún elemento coincidió. |

Accede a `Value` solo cuando `HasValue` sea verdadero. Si necesitas un valor obligatorio, usa `ExecuteScalarAsync<T>`. Ambos estados de ausencia producen un resultado fallido en esa operación, incluso si el tipo de destino admite nulos. Un error de conversión también produce un resultado fallido.

### Tipos de SQL Server y gestión de parámetros

La extensión `CreateParameter` convierte una entrada nula en `DBNull.Value`. Respeta los tipos SQL, las longitudes, la precisión y la escala. Para configurar una propiedad específica de SQL Server, solicita un `SqlParameter` nativo a `SqlDataAccess`.

```csharp
public static SqlParameter CreateTimestamp(SqlDataAccess db, DateTime value)
{
  var parameter = (SqlParameter)db.CreateParameter();
  parameter.ParameterName = "@RecordedAt";
  parameter.SqlDbType = SqlDbType.DateTime2;
  parameter.Scale = 7;
  parameter.Value = value;
  return parameter;
}
```

`DataCommand` copia la secuencia de parámetros y conserva los objetos originales. Crea objetos nuevos para llamadas simultáneas. El ejecutor desvincula los parámetros cuando termina el comando. Lee los parámetros de salida después de esperar a que finalice la operación.

## Leer varios conjuntos de resultados

```csharp
public static async Task ShowStockAsync(IDataAccess db, int minimumId, CancellationToken token)
{
  var status = db.CreateParameter("@status", DbType.Int32,
    direction: ParameterDirection.ReturnValue);
  var total = db.CreateParameter("@Total", DbType.Int32,
    direction: ParameterDirection.Output);
  var command = DataCommand.Procedure("ol4a_tests.ReadStock", new[]
  {
    status, db.CreateParameter("@MinimumId", DbType.Int32, minimumId), total
  });

  var result = await db.ExecuteDataSetAsync(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);

  using var data = result.Data ?? throw new DataException("Expected a data set.");
  var ids = DataSetMapper.MapList(data, row => row.Field<int>("Id"));
  var amount = DataSetMapper.MapSingle(data, "Table2", row => row.Field<decimal?>("TotalAmount"));
  Console.WriteLine($"IDs = {string.Join(", ", ids)}");
  Console.WriteLine($"Rows = {total.Value}, amount = {amount}, status = {status.Value}");
}
```

Con `minimumId = 1`, el procedimiento devuelve estas tablas en orden.

| Tabla | Contenido |
|---|---|
| `Table` | Tres filas de existencias con los identificadores 1, 2 y 3. |
| `Table1` | Cero filas. Se conservan las columnas `Id` y `Label`. |
| `Table2` | Una fila. `TotalAmount` vale 123456793.3626 y toma el valor NULL de SQL si ningún elemento coincide. |
| `Table3` | Una fila con `Items = 3` y `Marker = "last"`. |

El parámetro de salida `@Total` vale 3 y el código de retorno del procedimiento es 27. Ambos son independientes del recuento de filas afectadas. Un resultado sin columnas no agrega una tabla. Libera el `DataSet` devuelto después de utilizarlo.

Utiliza la extensión de mapeo para devolver directamente datos de la aplicación. Solo invoca el mapeo tras una carga satisfactoria y convierte sus excepciones en resultados fallidos. Una llamada directa a `DataSetMapper` puede lanzar una excepción si falta una tabla, el número de filas es inesperado o el tipo de una columna es incompatible.

```csharp
public static Task<Result<List<int>>> ReadIdsAsync(IDataAccess db, CancellationToken token)
{
  var query = DataCommand.Text("SELECT Id FROM ol4a_tests.Stock ORDER BY Id");
  return db.ExecuteDataSetAsync(query,
    data => DataSetMapper.MapList(data, row => row.Field<int>("Id")), token);
}
```

## Procesar un lector de datos abierto

```csharp
public static Task<Result<decimal>> SumAsync(IDataReaderAccess db, CancellationToken token)
{
  var query = DataCommand.Text("SELECT Amount FROM ol4a_tests.Stock");
  return db.ExecuteReaderAsync(query, async (reader, ct) =>
  {
    int column = reader.GetOrdinal("Amount");
    decimal sum = 0m;
    while (await reader.ReadAsync(ct))
      sum += reader.GetDecimal(column);
    return sum;
  }, token);
}
```

Utiliza el token que recibe la función de lectura para llamar a `ReadAsync` y `NextResultAsync`. Procesa los resultados adicionales antes de salir de la función. El ejecutor cierra el lector incluso si la función termina anticipadamente o lanza una excepción. Devuelve valores ya leídos y evita devolver el lector o una secuencia diferida que dependa de él.

## Escribir con parámetros de entrada y salida

```csharp
public static async Task RecordAsync(IDataAccess db, int id, string note, CancellationToken token)
{
  if (note.Length > 100)
    throw new ArgumentOutOfRangeException(nameof(note));

  var amount = db.CreateParameter("@Amount", DbType.Decimal, 12.3456m,
    ParameterDirection.InputOutput, precision: 19, scale: 4);
  var echo = db.CreateParameter("@Echo", DbType.String,
    direction: ParameterDirection.Output, size: 100);
  var status = db.CreateParameter("@status", DbType.Int32,
    direction: ParameterDirection.ReturnValue);
  var command = DataCommand.Procedure("ol4a_tests.RecordWrite", new[]
  {
    status, db.CreateParameter("@Id", DbType.Int32, id),
    db.CreateParameter("@Note", DbType.String, note, size: 100), amount, echo
  });
  var result = await db.ExecuteNonQueryAsync(command, token);
  if (!result.Success)
  {
    Console.Error.WriteLine(result.Message);
    return;
  }
  if (result.Severity == eResultSeverity.Warning)
    Console.WriteLine(result.Message);
  Console.WriteLine($"Count = {result.Data}, amount = {amount.Value}, status = {status.Value}");
}
```

El procedimiento incrementa `@Amount` en 0.0101 y almacena 12.3557. Copia la nota a `@Echo` y devuelve 31. Con `SET NOCOUNT ON`, el recuento informado es −1. Una actualización satisfactoria también puede afectar a cero filas. Usa un valor de salida o un contrato de recuento documentado para determinar el éxito de la operación de negocio.

## Agrupar escrituras en una transacción local

```csharp
public static async Task<Result> SavePairAsync(ITransactionalDataAccess db,
  int firstId, int secondId, CancellationToken token)
{
  var started = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
  if (!started.Success)
    return Result.Fail(started.Message, started.Severity, started.Error);

  await using var tx = started.Data ?? throw new InvalidOperationException("Missing transaction.");
  if (started.Severity == eResultSeverity.Warning)
    Console.WriteLine(started.Message);

  foreach (var id in new[] { firstId, secondId })
  {
    var insert = DataCommand.Text(
      "INSERT ol4a_tests.Writes (Id, Note) VALUES (@id, @note)",
      new[]
      {
        tx.CreateParameter("@id", DbType.Int32, id),
        tx.CreateParameter("@note", DbType.String, "Pair", size: 100)
      });
    var write = await tx.ExecuteNonQueryAsync(insert, token);
    if (!write.Success)
      return Result.Fail(write.Message, write.Severity, write.Error);
    if (write.Severity == eResultSeverity.Warning)
      Console.WriteLine(write.Message);
    if (write.Data != 1)
      return Result.Fail("Expected exactly one inserted row.");
  }

  return await tx.CommitAsync(token);
}
```

Este ejemplo exige una fila afectada por cada inserción directa. Si falla la segunda inserción, al salir del método se libera la transacción pendiente y se revierte la primera inserción. Llama explícitamente a `RollbackAsync` si necesitas comprobar su resultado. La propia liberación de recursos puede lanzar una excepción.

Ejecuta cada comando relacionado mediante `tx`. Una llamada al proveedor original abre una conexión independiente. La sobrecarga sin nivel de aislamiento utiliza `IsolationLevel.Unspecified`. SQL Server debe permitir el aislamiento de instantánea antes de acceder a tablas de usuario con ese nivel de aislamiento.

Comprueba el resultado de `CommitAsync`. Una vez que la transacción recibe una solicitud de finalización, rechaza comandos e intentos de finalización posteriores. Si un tiempo de espera agotado o una cancelación deja dudas sobre el resultado, comprueba el estado persistido antes de reintentar.

## Distinguir errores, tiempos de espera y cancelación

- Una configuración o argumentos de comando inválidos pueden lanzar excepciones antes de la ejecución. Los errores de SQL suelen producir un resultado fallido. Revisa `result.Error is SqlException sql` y `sql.Number` en un entorno de diagnóstico de confianza. Un tiempo de espera de comando agotado suele tener el número `-2`.
- Pasa el token del llamador a cada operación asíncrona. Deja que se propague `OperationCanceledException` cuando se solicite la cancelación. SqlClient 8 puede informar la interrupción de un lote mediante errores de cliente. El adaptador reconoce ese patrón solo si el token está cancelado. Los errores del servidor y los tiempos de espera agotados conservan las excepciones originales.
- Al cancelar un lote, las instrucciones anteriores pueden quedar confirmadas. Utiliza una transacción cuando las escrituras deban completarse o fallar juntas. Evita repetir automáticamente una escritura después de una respuesta incierta.

## Encontrar esta guía desde otro proyecto

Ejecuta `dotnet nuget locals global-packages --list`. Dentro de ese directorio, abre `openlab4all.foundation.data.sqlserver/<version>/USAGE.es.md`. La raíz del paquete incluye README y USAGE en ambos idiomas. El archivo XML en `lib/netstandard2.1/` proporciona IntelliSense por separado de la DLL. El proyecto consumidor controla si ese archivo se copia a su directorio de salida.

Para un agente de programación, agrega esta instrucción al archivo `AGENTS.md` del proyecto consumidor.

> Antes de utilizar OpenLab4All.Foundation.Data.SqlServer, lee USAGE.es.md del paquete instalado. Sigue sus indicaciones de configuración de conexiones, gestión de parámetros, manejo de resultados, cancelación y finalización de transacciones.
