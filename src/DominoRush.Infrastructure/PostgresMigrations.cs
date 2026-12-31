using System.Globalization;
using System.Reflection;
using Npgsql;

namespace DominoRush.Infrastructure;

/// <summary>
/// Versioned PostgreSQL migrations (PX-27). The constructor no longer carries DDL: the first startup
/// applies every embedded <c>Migrations\NNNN_name.sql</c> exactly once inside one transaction and
/// records it in <c>schema_migrations</c>. A failed migration leaves no partial schema.
/// </summary>
internal static class PostgresMigrations
{
    public static void Apply(NpgsqlConnection connection)
    {
        using var transaction = connection.BeginTransaction();

        using (var create = connection.CreateCommand())
        {
            create.Transaction = transaction;
            create.CommandText = "CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY, applied_at TIMESTAMPTZ NOT NULL DEFAULT now());";
            create.ExecuteNonQuery();
        }

        var applied = new HashSet<int>();
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT version FROM schema_migrations;";
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                applied.Add(reader.GetInt32(0));
            }
        }

        Assembly assembly = typeof(PostgresMigrations).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(name => name.Contains(".Migrations.", StringComparison.Ordinal) && name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
        if (resources.Count == 0)
        {
            throw new InvalidOperationException("No embedded PostgreSQL migrations were found.");
        }

        foreach (string resource in resources)
        {
            int prefix = resource.LastIndexOf(".Migrations.", StringComparison.Ordinal) + ".Migrations.".Length;
            string file = resource[prefix..];
            string versionText = file[..file.IndexOf('_')];
            if (!int.TryParse(versionText, NumberStyles.None, CultureInfo.InvariantCulture, out int version) || version < 1)
            {
                throw new InvalidOperationException($"Migration '{resource}' does not start with a positive number.");
            }

            if (applied.Contains(version))
            {
                continue;
            }

            string sql;
            using (var stream = assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Migration '{resource}' is missing."))
            using (var reader = new StreamReader(stream))
            {
                sql = reader.ReadToEnd();
            }

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }

            using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText = "INSERT INTO schema_migrations (version) VALUES (@version);";
                record.Parameters.AddWithValue("version", version);
                record.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }
}
