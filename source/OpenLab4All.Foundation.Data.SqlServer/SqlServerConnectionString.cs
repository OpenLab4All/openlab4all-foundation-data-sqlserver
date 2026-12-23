using System;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using OpenLab4All.Foundation.Data.Abstractions;

namespace OpenLab4All.Foundation.Data.SqlServer
{
  /// <summary>Builds mutable SQL Server connection settings for <see cref="SqlDataAccess"/>.</summary>
  /// <remarks>
  /// Use <see cref="ConnectionStringBase.Build"/> only to configure connections. It can contain credentials.
  /// Use <see cref="ConnectionStringBase.BuildRedacted"/> or <see cref="ConnectionStringBase.GetKeyValues"/> for limited diagnostics.
  /// </remarks>
  public sealed class SqlServerConnectionString : ConnectionStringBase
  {
    internal const string Provider = "Microsoft.Data.SqlClient";
    private readonly SqlConnectionStringBuilder _builder;

    /// <summary>Targets (local) and master with application name OpenLab4All, mandatory encryption and certificate validation.</summary>
    /// <remarks>Choose the intended server, database and authentication mode before connecting.</remarks>
    public SqlServerConnectionString()
    {
      _builder = new SqlConnectionStringBuilder
      {
        DataSource = "(local)",
        InitialCatalog = "master",
        ApplicationName = "OpenLab4All",
        Encrypt = SqlConnectionEncryptOption.Mandatory,
        TrustServerCertificate = false
      };
    }

    private SqlServerConnectionString(SqlConnectionStringBuilder builder)
    {
      _builder = builder;
    }

    /// <summary>Reads native SqlClient options, including keys without a dedicated property on this class.</summary>
    /// <param name="raw">A nonempty Microsoft.Data.SqlClient connection string.</param>
    /// <returns>Independent settings based on the string and SqlClient defaults for omitted options.</returns>
    /// <exception cref="ArgumentException">The string is null, blank, empty after parsing or contains an invalid option.</exception>
    public static SqlServerConnectionString Parse(string raw)
    {
      if (string.IsNullOrWhiteSpace(raw))
        throw new ArgumentException("The connection string cannot be null or empty.", nameof(raw));

      var builder = new SqlConnectionStringBuilder(raw);
      if (builder.ConnectionString.Length == 0)
        throw new ArgumentException("The connection string must contain at least one setting.", nameof(raw));

      return new SqlServerConnectionString(builder);
    }

    // The shared diagnostic builder needs the serialized form of SqlConnectionEncryptOption.
    /// <summary>Creates a snapshot of the serialized native settings for the shared connection string builder.</summary>
    protected override DbConnectionStringBuilder Builder
      => new DbConnectionStringBuilder { ConnectionString = _builder.ConnectionString };

    /// <summary>Gets the provider identifier <c>Microsoft.Data.SqlClient</c>.</summary>
    public override string ProviderName => Provider;

    /// <summary>Gets or sets the SQL Server host or instance. A new builder targets <c>(local)</c>.</summary>
    public string Server { get => _builder.DataSource; set => _builder.DataSource = value; }

    /// <summary>Gets or sets the initial catalog. A new builder defaults to <c>master</c>.</summary>
    public string Database { get => _builder.InitialCatalog; set => _builder.InitialCatalog = value; }

    /// <summary>Gets or sets the application name reported to SQL Server. A new builder uses <c>OpenLab4All</c>.</summary>
    public string ApplicationName { get => _builder.ApplicationName; set => _builder.ApplicationName = value; }

    /// <summary>Gets or sets the application's read/write or read-only connection intent.</summary>
    /// <exception cref="ArgumentException">The value is not a supported application intent.</exception>
    public ApplicationIntent ApplicationIntent { get => _builder.ApplicationIntent; set => _builder.ApplicationIntent = value; }

    /// <summary>Gets or sets whether SqlClient pools connections. The driver supplies the default.</summary>
    public bool Pooling { get => _builder.Pooling; set => _builder.Pooling = value; }

    /// <summary>Gets or sets the minimum number of connections in the pool.</summary>
    /// <exception cref="ArgumentException">The value is negative.</exception>
    public int MinPoolSize { get => _builder.MinPoolSize; set => _builder.MinPoolSize = value; }

    /// <summary>Gets or sets the maximum number of connections in the pool.</summary>
    /// <exception cref="ArgumentException">The value is less than one.</exception>
    public int MaxPoolSize { get => _builder.MaxPoolSize; set => _builder.MaxPoolSize = value; }

    /// <summary>Gets or sets the connection timeout in seconds. Zero requests an unlimited wait.</summary>
    /// <exception cref="ArgumentException">The value is negative.</exception>
    public int ConnectTimeoutSeconds { get => _builder.ConnectTimeout; set => _builder.ConnectTimeout = value; }

    /// <summary>Gets or sets the default command timeout in seconds. A command can override this value. Zero means no timeout.</summary>
    /// <exception cref="ArgumentException">The value is negative.</exception>
    public int CommandTimeoutSeconds { get => _builder.CommandTimeout; set => _builder.CommandTimeout = value; }

    /// <summary>Gets or sets the SqlClient encryption mode. A new builder uses <c>Mandatory</c>.</summary>
    public SqlConnectionEncryptOption Encrypt { get => _builder.Encrypt; set => _builder.Encrypt = value; }

    /// <summary>Gets or sets whether to bypass certificate validation when the encryption mode permits it. Defaults to false.</summary>
    /// <remarks>Keep validation enabled in production. Strict encryption always validates the certificate.</remarks>
    public bool TrustServerCertificate { get => _builder.TrustServerCertificate; set => _builder.TrustServerCertificate = value; }

    /// <summary>Gets or sets the expected certificate host name when it differs from the connection endpoint.</summary>
    public string HostNameInCertificate { get => _builder.HostNameInCertificate; set => _builder.HostNameInCertificate = value; }

    /// <summary>Gets or sets integrated authentication. Enabling it removes the explicit authentication mode, user ID and password.</summary>
    public bool IntegratedSecurity
    {
      get => _builder.IntegratedSecurity;
      set
      {
        if (value)
        {
          _builder.Remove("Authentication");
          ClearCredentials();
        }
        _builder.IntegratedSecurity = value;
      }
    }

    /// <summary>Gets or sets the native authentication mode. The initial value is <c>NotSpecified</c>.</summary>
    /// <remarks>Selecting an explicit mode disables integrated security. Changing between incompatible modes clears saved credentials.</remarks>
    /// <exception cref="ArgumentException">The authentication mode is invalid.</exception>
    public SqlAuthenticationMethod Authentication
    {
      get => _builder.Authentication;
      set
      {
        var previous = _builder.Authentication;
        if (value == previous)
          return;

        _builder.Authentication = value;
        if (value != SqlAuthenticationMethod.NotSpecified)
          _builder.IntegratedSecurity = false;
        if (!UsesSqlCredentials(previous) || !UsesSqlCredentials(value))
          ClearCredentials();
      }
    }

    /// <summary>Gets or sets the login name. A nonempty value disables integrated security.</summary>
    public string UserId
    {
      get => _builder.UserID;
      set
      {
        _builder.UserID = value;
        if (!string.IsNullOrEmpty(value))
          _builder.IntegratedSecurity = false;
      }
    }

    /// <summary>Gets or sets the login secret. A nonempty value disables integrated security. Never log this value.</summary>
    public string Password
    {
      get => _builder.Password;
      set
      {
        _builder.Password = value;
        if (!string.IsNullOrEmpty(value))
          _builder.IntegratedSecurity = false;
      }
    }

    /// <summary>Sets the SQL Server endpoint.</summary>
    /// <param name="server">The host, instance or network endpoint understood by SqlClient.</param>
    /// <returns>This settings instance for further configuration.</returns>
    public SqlServerConnectionString WithServer(string server)
    {
      Server = server;
      return this;
    }

    /// <summary>Sets the initial catalog.</summary>
    /// <param name="database">The name of the target database.</param>
    /// <returns>This settings instance for further configuration.</returns>
    public SqlServerConnectionString WithDatabase(string database)
    {
      Database = database;
      return this;
    }

    /// <summary>Selects SQL password authentication and disables integrated security.</summary>
    /// <param name="user">A nonblank SQL Server login name.</param>
    /// <param name="pwd">The login password supplied by the application.</param>
    /// <returns>This settings instance for further configuration.</returns>
    /// <exception cref="ArgumentException"><paramref name="user"/> is null or blank.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="pwd"/> is null.</exception>
    public SqlServerConnectionString WithCredentials(string user, string pwd)
    {
      if (string.IsNullOrWhiteSpace(user))
        throw new ArgumentException("A user name is required.", nameof(user));
      if (pwd == null)
        throw new ArgumentNullException(nameof(pwd), "A password is required.");

      Authentication = SqlAuthenticationMethod.SqlPassword;
      UserId = user;
      Password = pwd;
      return this;
    }

    /// <summary>Enables integrated authentication and clears any explicit credentials and authentication mode.</summary>
    /// <returns>This settings instance for further configuration.</returns>
    public SqlServerConnectionString WithIntegratedSecurity()
    {
      IntegratedSecurity = true;
      return this;
    }

    private static bool UsesSqlCredentials(SqlAuthenticationMethod method)
      => method == SqlAuthenticationMethod.NotSpecified || method == SqlAuthenticationMethod.SqlPassword;

    private void ClearCredentials()
    {
      _builder.Remove("User ID");
      _builder.Remove("Password");
    }
  }
}
