using System.Data;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  [SqlServerTheory]
  [InlineData(false, 101)]
  [InlineData(true, 102)]
  public async Task NonQuery_ReportsActualAffectedRowsAndReusesParameters(bool asyncCall, int id)
  {
    async Task<int> Execute(DataCommand command)
      => Success(asyncCall ? await Db.ExecuteNonQueryAsync(command) : Db.ExecuteNonQuery(command));

    const string note = "O'Brien – 雪; @value";
    var insert = Insert(Db, id, note);
    Assert.Equal(1, await Execute(insert));
    Assert.Equal(note, await ReadNoteAsync(id));
    var update = DataCommand.Text("UPDATE ol4a_tests.Writes SET Note = @note WHERE Id = @id", insert.Parameters);
    update.Parameters[1].Value = "Updated";
    Assert.Equal(1, await Execute(update));
    Assert.Equal("Updated", await ReadNoteAsync(id));
    update.Parameters[1].Value = string.Empty;
    Assert.Equal(1, await Execute(update));
    Assert.Equal(string.Empty, await ReadNoteAsync(id));
    var delete = DataCommand.Text("DELETE FROM ol4a_tests.Writes WHERE Id = @id", new[] { insert.Parameters[0] });
    Assert.Equal(1, await Execute(delete));
    Assert.Null(await ReadNoteAsync(id));
    Assert.Equal(0, await Execute(update));
    Assert.Equal(0, await Execute(delete));
  }

  [SqlServerTheory]
  [InlineData(false, 111)]
  [InlineData(true, 112)]
  public async Task NonQuery_NoCountPreservesOutputsAndDecimalPrecision(bool asyncCall, int id)
  {
    const string note = "Unicode: Café – 東京";
    var status = Db.CreateParameter("@status", DbType.Int32, direction: ParameterDirection.ReturnValue);
    var amount = Db.CreateParameter("@Amount", DbType.Decimal, 12345678901234.5678m,
      ParameterDirection.InputOutput, precision: 19, scale: 4);
    var echo = Db.CreateParameter("@Echo", DbType.String, direction: ParameterDirection.Output, size: 100);
    var command = DataCommand.Procedure("ol4a_tests.RecordWrite", new[]
    {
      status, Db.CreateParameter("@Id", DbType.Int32, id),
      Db.CreateParameter("@Note", DbType.String, note, size: 100), amount, echo
    });
    var rows = Success(asyncCall ? await Db.ExecuteNonQueryAsync(command) : Db.ExecuteNonQuery(command));
    Assert.Equal(-1, rows);
    Assert.Equal(31, status.Value);
    Assert.Equal(note, echo.Value);
    Assert.Equal(12345678901234.5779m, amount.Value);
    Assert.Equal(note, await ReadNoteAsync(id));
    Assert.Equal(amount.Value, await _database.ObserveAsync("SELECT Amount FROM ol4a_tests.Writes WHERE Id = @id", id));
  }

  [SqlServerFact]
  public async Task Parameters_RoundTripNullBinaryTimeOffsetGuidAndLongText()
  {
    var guid = Guid.NewGuid();
    var date = new DateTimeOffset(2026, 12, 23, 15, 42, 10, TimeSpan.FromHours(-5)).AddTicks(1234567);
    var text = new string('雪', 4100);
    var bytes = Enumerable.Range(0, 8200).Select(i => (byte)i).ToArray();
    var integer = Assert.IsType<SqlParameter>(Db.CreateParameter());
    integer.ParameterName = "@integer";
    integer.SqlDbType = SqlDbType.BigInt;
    integer.Value = long.MaxValue;
    var command = DataCommand.Text("""
      SELECT @integer AS Number, @nullable AS Missing, @id AS Id, @stamp AS Stamp,
             @duration AS Duration, @text AS Label, @bytes AS Payload;
      """, new[]
    {
      integer, Db.CreateParameter("@nullable", DbType.Int32, null),
      Db.CreateParameter("@id", DbType.Guid, guid),
      Db.CreateParameter("@stamp", DbType.DateTimeOffset, date, scale: 7),
      Db.CreateParameter("@duration", DbType.Time, date.TimeOfDay, scale: 7),
      Db.CreateParameter("@text", DbType.String, text, size: -1),
      Db.CreateParameter("@bytes", DbType.Binary, bytes, size: -1)
    });

    using var data = Success(await Db.ExecuteDataSetAsync(command));
    var row = data.Tables[0].Rows[0];
    Assert.Equal(long.MaxValue, row["Number"]);
    Assert.Equal(DBNull.Value, row["Missing"]);
    Assert.Equal(guid, row["Id"]);
    Assert.True(date.EqualsExact(row.Field<DateTimeOffset>("Stamp")));
    Assert.Equal(date.TimeOfDay, row["Duration"]);
    Assert.Equal(text, row["Label"]);
    Assert.Equal(bytes, row.Field<byte[]>("Payload"));
  }

  [SqlServerFact]
  public async Task ConcurrentCommands_KeepEachCallIsolatedAcrossPooledConnections()
  {
    var calls = Enumerable.Range(1, 12).Select(async index =>
    {
      var command = DataCommand.Text("SELECT @value", new[] { Db.CreateParameter("@value", DbType.Int32, index) });
      return Success(await Db.ExecuteScalarAsync<int>(command));
    });
    Assert.Equal(Enumerable.Range(1, 12), await Task.WhenAll(calls));
    CheckSuccess(await Db.TestConnectionAsync());
  }
}
