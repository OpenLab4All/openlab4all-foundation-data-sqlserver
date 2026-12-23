using System.Data.Common;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;

namespace OpenLab4All.Foundation.Data.SqlServer.Tests;

public class SqlServerConnectionStringTests
{
  [Fact]
  public void Defaults_UseDriverPoolAndTimeoutsWithCertificateValidation()
  {
    var settings = new SqlServerConnectionString();
    var native = new SqlConnectionStringBuilder();
    Assert.IsAssignableFrom<ConnectionStringBase>(settings);
    Assert.Equal("Microsoft.Data.SqlClient", settings.ProviderName);
    Assert.Equal("(local)", settings.Server);
    Assert.Equal("master", settings.Database);
    Assert.Equal("OpenLab4All", settings.ApplicationName);
    Assert.Equal(SqlConnectionEncryptOption.Mandatory, settings.Encrypt);
    Assert.False(settings.TrustServerCertificate);
    Assert.Equal(native.Pooling, settings.Pooling);
    Assert.Equal(native.MinPoolSize, settings.MinPoolSize);
    Assert.Equal(native.MaxPoolSize, settings.MaxPoolSize);
    Assert.Equal(native.ConnectTimeout, settings.ConnectTimeoutSeconds);
    Assert.Equal(native.CommandTimeout, settings.CommandTimeoutSeconds);
    Assert.Equal(SqlAuthenticationMethod.NotSpecified, settings.Authentication);
  }

  [Fact]
  public void TypedOptions_RoundTripWithNativeValues()
  {
    var original = new SqlServerConnectionString
    {
      Server = "example.invalid",
      Database = "Inventory",
      ApplicationName = "Inventory;Test",
      ApplicationIntent = ApplicationIntent.ReadOnly,
      Encrypt = SqlConnectionEncryptOption.Strict,
      TrustServerCertificate = false,
      HostNameInCertificate = "example.invalid",
      Pooling = true,
      MinPoolSize = 2,
      MaxPoolSize = 25,
      ConnectTimeoutSeconds = 9,
      CommandTimeoutSeconds = 85
    };
    var parsed = SqlServerConnectionString.Parse(original.Build());
    Assert.Equal("example.invalid", parsed.Server);
    Assert.Equal("Inventory", parsed.Database);
    Assert.Equal("Inventory;Test", parsed.ApplicationName);
    Assert.Equal(ApplicationIntent.ReadOnly, parsed.ApplicationIntent);
    Assert.Equal(SqlConnectionEncryptOption.Strict, parsed.Encrypt);
    Assert.False(parsed.TrustServerCertificate);
    Assert.Equal("example.invalid", parsed.HostNameInCertificate);
    Assert.True(parsed.Pooling);
    Assert.Equal(2, parsed.MinPoolSize);
    Assert.Equal(25, parsed.MaxPoolSize);
    Assert.Equal(9, parsed.ConnectTimeoutSeconds);
    Assert.Equal(85, parsed.CommandTimeoutSeconds);
  }

  [Fact]
  public void Parse_PreservesNativeOptionsOutsideTheWrapper()
  {
    var native = new SqlConnectionStringBuilder
    {
      DataSource = "example.invalid",
      MultipleActiveResultSets = true,
      Pooling = false,
      ConnectTimeout = 0,
      CommandTimeout = 0,
      Encrypt = SqlConnectionEncryptOption.Optional
    };
    var settings = SqlServerConnectionString.Parse(native.ConnectionString);
    var rebuilt = new SqlConnectionStringBuilder(settings.Build());
    Assert.Equal(native.ConnectionString, rebuilt.ConnectionString);
    Assert.True(rebuilt.MultipleActiveResultSets);
    Assert.False(settings.Pooling);
    Assert.Equal(SqlConnectionEncryptOption.Optional, settings.Encrypt);
    Assert.Equal(0, settings.ConnectTimeoutSeconds);
    Assert.Equal(0, settings.CommandTimeoutSeconds);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData(" ")]
  [InlineData(";;")]
  [InlineData("UnknownOption=true")]
  public void Parse_RejectsInvalidInput(string? raw)
    => Assert.ThrowsAny<ArgumentException>(() => SqlServerConnectionString.Parse(raw!));

  [Fact]
  public void InvalidDriverOptions_AreNotSilentlyClamped()
  {
    var settings = new SqlServerConnectionString();
    Assert.ThrowsAny<ArgumentException>(() => settings.MinPoolSize = -1);
    Assert.ThrowsAny<ArgumentException>(() => settings.MaxPoolSize = 0);
    Assert.ThrowsAny<ArgumentException>(() => settings.ConnectTimeoutSeconds = -1);
    Assert.ThrowsAny<ArgumentException>(() => settings.CommandTimeoutSeconds = -1);
    Assert.ThrowsAny<ArgumentException>(() => settings.ApplicationIntent = (ApplicationIntent)33);
    Assert.ThrowsAny<ArgumentException>(() => settings.Authentication = (SqlAuthenticationMethod)999);
  }

  [Fact]
  public void SwitchingToIntegratedSecurity_ClearsSqlAuthenticationAndCredentials()
  {
    var settings = new SqlServerConnectionString();
    Assert.Same(settings, settings.WithServer("example.invalid").WithDatabase("Inventory")
      .WithCredentials("sample-user", "sample;value=123"));
    Assert.Equal(SqlAuthenticationMethod.SqlPassword, settings.Authentication);
    Assert.False(settings.IntegratedSecurity);
    var parsed = SqlServerConnectionString.Parse(settings.Build());
    Assert.Equal("sample-user", parsed.UserId);
    Assert.Equal("sample;value=123", parsed.Password);

    Assert.Same(parsed, parsed.WithIntegratedSecurity());
    Assert.True(parsed.IntegratedSecurity);
    Assert.Empty(parsed.UserId);
    Assert.Empty(parsed.Password);
    Assert.Equal(SqlAuthenticationMethod.NotSpecified, parsed.Authentication);
    var native = new SqlConnectionStringBuilder(parsed.Build());
    Assert.False(native.ShouldSerialize("User ID"));
    Assert.False(native.ShouldSerialize("Password"));
    Assert.False(native.ShouldSerialize("Authentication"));
    using var connection = SqlDataAccessTests.CreateClosedConnection(new SqlDataAccess(parsed));
    Assert.Equal("Inventory", connection.Database);
  }

  [Fact]
  public void SwitchingToCredentials_DisablesIntegratedSecurity()
  {
    var settings = new SqlServerConnectionString().WithIntegratedSecurity();
    settings.WithCredentials("sample-user", "sample-value");
    Assert.False(settings.IntegratedSecurity);
    Assert.Equal(SqlAuthenticationMethod.SqlPassword, settings.Authentication);
    Assert.Equal("sample-user", settings.UserId);
    Assert.Equal("sample-value", settings.Password);
    using var connection = SqlDataAccessTests.CreateClosedConnection(new SqlDataAccess(settings));
    Assert.False(new SqlConnectionStringBuilder(connection.ConnectionString).IntegratedSecurity);
  }

  [Fact]
  public void InvalidCredentials_DoNotChangeTheCurrentMode()
  {
    var settings = new SqlServerConnectionString().WithIntegratedSecurity();
    Assert.Throws<ArgumentException>("user", () => settings.WithCredentials("  ", "value"));
    Assert.Throws<ArgumentNullException>("pwd", () => settings.WithCredentials("user", null!));
    Assert.True(settings.IntegratedSecurity);
  }

  [Fact]
  public void ReapplyingAuthentication_DoesNotDiscardCredentials()
  {
    var settings = new SqlServerConnectionString().WithCredentials("sample-user", "sample-value");
    settings.Authentication = SqlAuthenticationMethod.SqlPassword;
    Assert.Equal("sample-user", settings.UserId);
    Assert.Equal("sample-value", settings.Password);
  }

  [Fact]
  public void SqlPassword_CanBeSelectedAfterAssigningCompatibleCredentials()
  {
    var settings = new SqlServerConnectionString
    {
      UserId = "sample-user",
      Password = "sample-value",
      Authentication = SqlAuthenticationMethod.SqlPassword
    };
    Assert.Equal("sample-user", settings.UserId);
    Assert.Equal("sample-value", settings.Password);
  }

  [Fact]
  public void DiagnosticViews_ExcludeCredentialsAndServerDetailsWithoutMutatingSettings()
  {
    var settings = new SqlServerConnectionString()
      .WithServer("example.invalid")
      .WithDatabase("PrivateDatabase")
      .WithCredentials("sample-user", "sample-value");
    settings.Pooling = true;
    settings.ConnectTimeoutSeconds = 8;
    var before = settings.Build();
    var values = settings.GetKeyValues();
    var safe = settings.BuildRedacted();

    Assert.True(values.ContainsKey("Pooling"));
    Assert.True(values.ContainsKey("Connect Timeout"));
    Assert.False(values.ContainsKey("User ID"));
    Assert.False(values.ContainsKey("Password"));
    Assert.False(values.ContainsKey("Data Source"));
    Assert.False(values.ContainsKey("Initial Catalog"));
    Assert.DoesNotContain("sample-user", safe);
    Assert.DoesNotContain("sample-value", safe);
    Assert.DoesNotContain("example.invalid", safe);
    Assert.DoesNotContain("PrivateDatabase", safe);
    Assert.True(new DbConnectionStringBuilder { ConnectionString = safe }.ContainsKey("Pooling"));
    Assert.Equal(before, settings.Build());
  }

  [Fact]
  public void DirectCredentialAssignment_DisablesIntegratedSecurity()
  {
    var settings = new SqlServerConnectionString().WithIntegratedSecurity();
    settings.UserId = "sample-user";
    Assert.False(settings.IntegratedSecurity);
    settings.IntegratedSecurity = true;
    settings.Password = "sample-value";
    Assert.False(settings.IntegratedSecurity);
    settings.IntegratedSecurity = true;
    settings.UserId = string.Empty;
    settings.Password = string.Empty;
    Assert.True(settings.IntegratedSecurity);
  }

  [Fact]
  public void IncompatibleAuthentication_DoesNotInheritStoredCredentials()
  {
    var settings = new SqlServerConnectionString().WithCredentials("sample-user", "sample-value");
    settings.Authentication = SqlAuthenticationMethod.ActiveDirectoryIntegrated;
    Assert.Empty(settings.UserId);
    Assert.Empty(settings.Password);
    settings.Authentication = SqlAuthenticationMethod.NotSpecified;
    Assert.Equal(SqlAuthenticationMethod.NotSpecified, settings.Authentication);
    Assert.False(settings.IntegratedSecurity);
  }

  [Fact]
  public void RedactedSettings_AcceptAllDriverEncryptionModes()
  {
    IConnectionString defaults = new SqlServerConnectionString();
    Assert.True(defaults.GetKeyValues().ContainsKey("Encrypt"));
    foreach (var mode in new[] { SqlConnectionEncryptOption.Mandatory, SqlConnectionEncryptOption.Strict, SqlConnectionEncryptOption.Optional })
    {
      var settings = new SqlServerConnectionString { Encrypt = mode };
      var diagnostic = new SqlConnectionStringBuilder(settings.BuildRedacted());
      Assert.Equal(mode, diagnostic.Encrypt);
      Assert.Empty(diagnostic.UserID);
      Assert.Empty(diagnostic.Password);
    }
  }
}
