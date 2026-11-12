#:package Microsoft.Data.SqlClient
#:package System.Security.Cryptography.Pkcs
// One lock file per script (several scripts may share this folder). In the pipeline (TF_BUILD=True) the restore
// must match it exactly, like the solution's restore with --locked-mode.
#:property NuGetLockFilePath=grant-sql-access.packages.lock.json
#:property RestoreLockedMode=$(TF_BUILD)
// File-based apps are prepared for Native AOT by default, which adds the ILCompiler package and the CURRENT machine's
// runtime to the restore - a lock file made on Windows then never matches the Linux agent (run #281). This script
// is only run with dotnet run, so no AOT: the lock file is the same on every machine.
#:property PublishAot=false

// Package versions: Directory.Packages.props (central package management applies to this script too).

// Creates a contained database user for a managed identity and gives it minimal roles.
// Idempotent: safe to run on every deployment.
//
//   dotnet run scripts/grant-sql-access.cs -- <server-fqdn> <database> <identity-name> <identity-client-id>
//
// Signs in with "Active Directory Default" (your `az login` locally, the service connection in the
// pipeline); that identity must be a SQL Entra admin. The user is created WITH SID (derived from the
// client ID) instead of FROM EXTERNAL PROVIDER, so SQL does not need Microsoft Graph permissions.

using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

if (args.Length != 4 || !Guid.TryParse(args[3], out var clientId))
{
    Console.Error.WriteLine("Usage: grant-sql-access.cs <server-fqdn> <database> <identity-name> <identity-client-id>");
    return 1;
}

var (server, database, identityName) = (args[0], args[1], args[2]);
if (!Regex.IsMatch(identityName, "^[A-Za-z0-9_-]{1,128}$"))
{
    Console.Error.WriteLine($"Invalid identity name '{identityName}'.");
    return 1;
}

var connectionString = new SqlConnectionStringBuilder
{
    DataSource = $"tcp:{server},1433",
    InitialCatalog = database,
    Authentication = SqlAuthenticationMethod.ActiveDirectoryDefault,
    Encrypt = SqlConnectionEncryptOption.Mandatory,
    ConnectTimeout = 60,
}.ConnectionString;

// Runtime needs only read/write on data. Schema changes are done by the migration bundle (as admin).
// db_datawriter also covers NEXT VALUE FOR on the order number sequence (measured in Phase 13 on SQL Server 2022:
// a user with only db_datareader + db_datawriter gets the next number), so no GRANT on the sequence is needed.
const string sql = """
    DECLARE @sid varbinary(16) = CONVERT(varbinary(16), CONVERT(uniqueidentifier, @clientId));
    DECLARE @sidHex nvarchar(40) = CONVERT(nvarchar(40), @sid, 1);
    DECLARE @quotedName nvarchar(260) = QUOTENAME(@name);
    DECLARE @stmt nvarchar(max);

    -- DDL can't take parameters, so build each statement in a variable (EXEC(...) can't contain function calls).
    IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @name)
    BEGIN
        SET @stmt = N'CREATE USER ' + @quotedName + N' WITH SID = ' + @sidHex + N', TYPE = E;';
        EXEC sp_executesql @stmt;
    END

    IF IS_ROLEMEMBER('db_datareader', @name) = 0
    BEGIN
        SET @stmt = N'ALTER ROLE db_datareader ADD MEMBER ' + @quotedName + N';';
        EXEC sp_executesql @stmt;
    END

    IF IS_ROLEMEMBER('db_datawriter', @name) = 0
    BEGIN
        SET @stmt = N'ALTER ROLE db_datawriter ADD MEMBER ' + @quotedName + N';';
        EXEC sp_executesql @stmt;
    END
    """;

// Connection-level errors worth retrying: database resuming/unavailable, timeouts, network.
int[] transientErrors = [40613, 40197, 40501, 49918, 49919, 49920, 4060, 233, 64, 10053, 10054, 10060, -2];

// A paused serverless database wakes up on the first connection attempt, which can take ~1 minute.
for (var attempt = 1; ; attempt++)
{
    try
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@name", identityName);
        command.Parameters.AddWithValue("@clientId", clientId.ToString());
        await command.ExecuteNonQueryAsync();

        Console.WriteLine($"'{identityName}' has db_datareader + db_datawriter on {database}.");
        return 0;
    }
    catch (SqlException ex) when (attempt < 5 && transientErrors.Contains(ex.Number))
    {
        Console.WriteLine($"Attempt {attempt} failed ({ex.Number}: {ex.Message.Split('\n')[0]}). Retrying in 20s...");
        await Task.Delay(TimeSpan.FromSeconds(20));
    }
}
