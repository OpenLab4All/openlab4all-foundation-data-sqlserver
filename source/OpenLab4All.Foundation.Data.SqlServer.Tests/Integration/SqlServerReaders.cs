using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Commands;
using OpenLab4All.Foundation.Data.Extensions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests.Integration;

public sealed partial class SqlServerIntegrationTests
{
  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Reader_StreamsEveryResultAndReleasesOutputsAfterClosing(bool asyncCall)
  {
    var total = Db.CreateParameter("@Total", DbType.Int32, direction: ParameterDirection.Output);
    var status = Db.CreateParameter("@status", DbType.Int32, direction: ParameterDirection.ReturnValue);
    var command = DataCommand.Procedure("ol4a_tests.ReadStock", new[]
    {
      status, Db.CreateParameter("@MinimumId", DbType.Int32, 2), total
    });
    using var source = new CancellationTokenSource();
    DbDataReader? captured = null;
    var rows = new List<int?>();
    var fields = new List<int>();
    var counts = new List<int>();
    string? marker = null;

    void ReadRow(DbDataReader reader)
    {
      counts[^1]++;
      if (counts.Count == 1)
        rows.Add(reader.IsDBNull(2) ? null : reader.GetInt32(2));
      if (counts.Count == 4)
        marker = reader.GetString(1);
    }

    int Read(DbDataReader reader)
    {
      captured = reader;
      do
      {
        fields.Add(reader.FieldCount);
        counts.Add(0);
        while (reader.Read())
          ReadRow(reader);
      } while (reader.NextResult());
      return counts.Sum();
    }

    async Task<int> ReadAsync(DbDataReader reader, CancellationToken token)
    {
      captured = reader;
      Assert.Equal(source.Token, token);
      do
      {
        fields.Add(reader.FieldCount);
        counts.Add(0);
        while (await reader.ReadAsync(token))
          ReadRow(reader);
      } while (await reader.NextResultAsync(token));
      return counts.Sum();
    }

    var result = asyncCall
      ? await Db.ExecuteReaderAsync(command, ReadAsync, source.Token)
      : Db.ExecuteReader(command, Read);
    Assert.Equal(4, Success(result));
    Assert.True(Assert.IsType<SqlDataReader>(captured).IsClosed);
    Assert.Equal(new[] { 8, 2, 1, 2 }, fields);
    Assert.Equal(new[] { 2, 0, 1, 1 }, counts);
    Assert.Equal(new int?[] { null, 7 }, rows);
    Assert.Equal("last", marker);
    Assert.Equal(2, total.Value);
    Assert.Equal(27, status.Value);
  }

  [SqlServerTheory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task Reader_EarlyExitAndCallbackFailureCloseTheReaderAndReleaseParameters(bool asyncCall)
  {
    var command = DataCommand.Text("SELECT Id FROM ol4a_tests.Stock WHERE Id >= @id ORDER BY Id",
      new[] { Db.CreateParameter("@id", DbType.Int32, 1) });
    var error = new DataException("Synthetic reader failure.");
    DbDataReader? captured = null;
    int ReadFirst(DbDataReader reader, bool fail)
    {
      captured = reader;
      if (!reader.Read() || fail)
        throw error;
      return reader.GetInt32(0);
    }

    var failure = asyncCall
      ? await Db.ExecuteReaderAsync(command, (r, _) => Task.FromResult(ReadFirst(r, true)))
      : Db.ExecuteReader(command, r => ReadFirst(r, true));
    Assert.Same(error, Failure<DataException>(failure));
    Assert.True(captured!.IsClosed);
    var first = asyncCall
      ? await Db.ExecuteReaderAsync(command, (r, _) => Task.FromResult(ReadFirst(r, false)))
      : Db.ExecuteReader(command, r => ReadFirst(r, false));
    Assert.Equal(1, Success(first));
    Assert.True(captured!.IsClosed);
    Assert.Equal(1, Success(await Db.ExecuteScalarAsync<int>(command)));
  }
}
