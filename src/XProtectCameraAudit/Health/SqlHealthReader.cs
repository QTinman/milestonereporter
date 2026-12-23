using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using Microsoft.Win32;
using XProtectCameraAudit.Model;

namespace XProtectCameraAudit.Health
{
    /// <summary>
    /// The SQL Server behind XProtect: version, edition, database sizes and last full
    /// backup. The connection strings are the ones the Milestone services use, from
    /// this machine's registry, so this runs only on the management server itself, as
    /// the account running the tool. SELECT statements only; the strings themselves
    /// are never shown (they may hold a password).
    /// </summary>
    static class SqlHealthReader
    {
        const string RegistryPath = @"SOFTWARE\VideoOS\Server\ConnectionString";

        public static void Read(SqlHealth sql)
        {
            sql.Attempted = true;
            // database -> (connection string, the services using it), per SQL instance
            var targets = new Dictionary<string, Dictionary<string, KeyValuePair<string, List<string>>>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (var key = hklm.OpenSubKey(RegistryPath))
                {
                    if (key == null) { sql.Error = "no connection strings in the registry (HKLM\\" + RegistryPath + ")"; return; }
                    foreach (string name in key.GetValueNames())
                    {
                        string text = key.GetValue(name) as string;
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        SqlConnectionStringBuilder b;
                        try { b = new SqlConnectionStringBuilder(text); }
                        catch { continue; }
                        if (string.IsNullOrEmpty(b.DataSource) || string.IsNullOrEmpty(b.InitialCatalog)) continue;

                        b.ConnectTimeout = 8;
                        b.MaxPoolSize = 2;
                        b.ApplicationName = "XProtectCameraAudit";
                        Dictionary<string, KeyValuePair<string, List<string>>> databases;
                        if (!targets.TryGetValue(b.DataSource, out databases))
                            targets[b.DataSource] = databases = new Dictionary<string, KeyValuePair<string, List<string>>>(StringComparer.OrdinalIgnoreCase);
                        if (!databases.ContainsKey(b.InitialCatalog))
                            databases[b.InitialCatalog] = new KeyValuePair<string, List<string>>(b.ConnectionString, new List<string>());
                        databases[b.InitialCatalog].Value.Add(name);
                    }
                }
            }
            catch (Exception ex)
            {
                sql.Error = ex.Message;
                return;
            }
            if (targets.Count == 0) { sql.Error = "no usable connection strings in the registry"; return; }

            foreach (var instancePair in targets)
            {
                var instance = new SqlInstance { DataSource = instancePair.Key };
                sql.Instances.Add(instance);
                foreach (var dbPair in instancePair.Value.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var db = new SqlDatabase { Name = dbPair.Key, UsedBy = string.Join(", ", dbPair.Value.Value) };
                    instance.Databases.Add(db);
                    try
                    {
                        using (var connection = new SqlConnection(dbPair.Value.Key))
                        {
                            connection.Open();
                            if (instance.Version.Length == 0) ReadInstance(connection, instance);
                            ReadDatabase(connection, db);
                        }
                    }
                    catch (Exception ex)
                    {
                        db.Error = ex.Message;
                    }
                }
                if (instance.Version.Length == 0 && instance.Databases.All(d => d.Error != null))
                    instance.Error = instance.Databases[0].Error;
            }
        }

        static void ReadInstance(SqlConnection connection, SqlInstance instance)
        {
            using (var cmd = new SqlCommand(
                "SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64)), " +
                "CAST(SERVERPROPERTY('ProductLevel') AS nvarchar(64)), " +
                "CAST(SERVERPROPERTY('Edition') AS nvarchar(128))", connection))
            using (var reader = cmd.ExecuteReader())
            {
                if (!reader.Read()) return;
                instance.Version = reader.IsDBNull(0) ? "" : reader.GetString(0);
                instance.Level = reader.IsDBNull(1) ? "" : reader.GetString(1);
                instance.Edition = reader.IsDBNull(2) ? "" : reader.GetString(2);
            }
        }

        static void ReadDatabase(SqlConnection connection, SqlDatabase db)
        {
            // size is in 8 KB pages
            using (var cmd = new SqlCommand(
                "SELECT type_desc, SUM(CAST(size AS bigint)) * 8 / 1024 FROM sys.database_files GROUP BY type_desc", connection))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    string type = reader.GetString(0);
                    long mb = reader.IsDBNull(1) ? 0 : Convert.ToInt64(reader.GetValue(1));
                    if (type.Equals("LOG", StringComparison.OrdinalIgnoreCase)) db.LogMb += mb;
                    else db.DataMb += mb;
                }
            }

            try
            {
                using (var cmd = new SqlCommand(
                    "SELECT MAX(backup_finish_date) FROM msdb.dbo.backupset WHERE database_name = DB_NAME() AND type = 'D'", connection))
                {
                    object value = cmd.ExecuteScalar();
                    db.BackupKnown = true;
                    if (value != null && value != DBNull.Value) db.LastFullBackup = (DateTime)value;
                }
            }
            catch
            {
                // no rights on msdb: the report says "unknown", not "never"
            }
        }
    }
}
