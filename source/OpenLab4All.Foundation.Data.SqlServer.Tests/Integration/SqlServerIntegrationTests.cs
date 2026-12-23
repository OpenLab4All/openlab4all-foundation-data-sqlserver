using System.Data;
using OpenLab4All.Foundation.Core;
using OpenLab4All.Foundation.Data.Abstractions;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

[Trait("Category", "SqlServerIntegration")]
public sealed partial class SqlServerIntegrationTests : IClassFixture<SqlServerDatabase>
{
  private readonly SqlServerDatabase _database;
  private SqlDataAccess Db => _database.Access;

  public SqlServerIntegrationTests(SqlServerDatabase database) => _database = database;

  private static void CheckSuccess(IResult result)
  {
    Assert.True(result.Success, SqlServerDatabase.Describe(result.Error));
    Assert.Equal(eResultSeverity.Info, result.Severity);
    Assert.Null(result.Error);
  }

  private static T Success<T>(Result<T> result)
  {
    CheckSuccess(result);
    return result.Data!;
  }

  private static T Failure<T>(IResult result) where T : Exception
  {
    Assert.False(result.Success);
    Assert.Equal(eResultSeverity.Error, result.Severity);
    Assert.False(string.IsNullOrWhiteSpace(result.Message));
    return Assert.IsType<T>(result.Error);
  }

  private static DataCommand Insert(IDataAccess access, int id, string note)
    => DataCommand.Text("INSERT ol4a_tests.Writes (Id, Note) VALUES (@id, @note)", new[]
    {
      access.CreateParameter("@id", DbType.Int32, id),
      access.CreateParameter("@note", DbType.String, note, size: 100)
    });

  private Task<object?> ReadNoteAsync(int id)
    => _database.ObserveAsync("SELECT Note FROM ol4a_tests.Writes WHERE Id = @id", id);

  [SqlServerFact]
  public async Task Connection_BothConstructorsReachOnlyTheIsolatedDatabase()
  {
    var raw = _database.CreateAccess();
    CheckSuccess(raw.TestConnection());
    CheckSuccess(await Db.TestConnectionAsync());
    var command = DataCommand.Text("SELECT DB_NAME()");
    Assert.Equal(_database.Name, Success(raw.ExecuteScalar<string>(command)));
    Assert.Equal(_database.Name, Success(await Db.ExecuteScalarAsync<string>(command)));

    using var connection = SqlDataAccessTests.CreateClosedConnection(raw);
    connection.Open();
    Assert.Equal(connection.Native.ServerVersion, connection.ServerVersion);
    connection.ChangeDatabase(_database.Name);
    using var prepared = connection.CreateCommand();
    prepared.CommandText = "SELECT DB_NAME() WHERE @id = 1";
    var parameter = prepared.CreateParameter();
    parameter.ParameterName = "@id";
    parameter.DbType = DbType.Int32;
    parameter.Value = 1;
    prepared.Parameters.Add(parameter);
    prepared.Prepare();
    Assert.Equal(_database.Name, prepared.ExecuteScalar());
    prepared.Cancel();
    Assert.Equal(_database.Name, prepared.ExecuteScalar());
    connection.Close();
    Assert.Equal(ConnectionState.Closed, connection.Native.State);
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Procedure_LoadsEveryResultInOrderWithOutputAndReturnValues(bool asyncCall)
  {
    var total = Db.CreateParameter("@Total", DbType.Int32, direction: ParameterDirection.Output);
    var status = Db.CreateParameter("@status", DbType.Int32, direction: ParameterDirection.ReturnValue);
    var command = DataCommand.Procedure("ol4a_tests.ReadStock", new[]
    {
      status, Db.CreateParameter("@MinimumId", DbType.Int32, 1), total
    });
    var result = asyncCall ? await Db.ExecuteDataSetAsync(command) : Db.ExecuteDataSet(command);
    using var data = Success(result);
    Assert.Equal(4, data.Tables.Count);
    Assert.Equal(new[] { "Table", "Table1", "Table2", "Table3" },
      data.Tables.Cast<DataTable>().Select(t => t.TableName));
    var stock = data.Tables[0];
    Assert.Equal(3, stock.Rows.Count);
    Assert.Equal("Café 雪", stock.Rows[0]["Label"]);
    Assert.Equal(60, stock.Columns["Label"]!.MaxLength);
    Assert.False(stock.Columns["Id"]!.AllowDBNull);
    Assert.True(stock.Columns["Quantity"]!.AllowDBNull);
    Assert.Equal(0, stock.Rows[0]["Quantity"]);
    Assert.Equal(DBNull.Value, stock.Rows[1]["Quantity"]);
    Assert.Equal(string.Empty, stock.Rows[1]["Label"]);
    Assert.Equal(7, stock.Rows[2]["Quantity"]);
    Assert.Equal(123456789.9876m, stock.Rows[0]["Amount"]);
    Assert.Equal(false, stock.Rows[0]["Active"]);
    Assert.Equal(new DateTime(2026, 12, 23, 1, 2, 3).AddTicks(1234567), stock.Rows[0]["RecordedAt"]);
    Assert.Equal(Guid.Parse("4ec3d54b-796e-4532-909c-d19143c401c1"), stock.Rows[0]["Batch"]);
    Assert.Equal(new byte[] { 0, 1, 254, 255 }, stock.Rows[0].Field<byte[]>("Payload"));
    Assert.Equal(DBNull.Value, stock.Rows[1]["Payload"]);
    Assert.Empty(stock.Rows[2].Field<byte[]>("Payload")!);
    Assert.Equal(DataRowState.Unchanged, stock.Rows[0].RowState);
    Assert.Empty(data.Tables[1].Rows);
    Assert.Equal(2, data.Tables[1].Columns.Count);
    Assert.Equal(123456793.3626m, data.Tables[2].Rows[0]["TotalAmount"]);
    Assert.Equal("last", data.Tables[3].Rows[0]["Marker"]);
    Assert.Equal(3, data.Tables[3].Rows[0]["Items"]);
    Assert.Equal(3, total.Value);
    Assert.Equal(27, status.Value);
  }
}
