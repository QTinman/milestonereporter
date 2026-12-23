using System;
using System.Collections.Generic;
using System.Linq;
using VideoOS.Platform;
using VideoOS.Platform.ConfigurationItems;
using XProtectCameraAudit.Model;

namespace XProtectCameraAudit.Health
{
    /// <summary>
    /// Reads the state of the servers; read-only throughout. XProtect's own part comes
    /// with the login the run already has. Windows and SQL are asked as the account
    /// running the tool (or the --auth windows credentials, for another machine), so
    /// they may be refused where XProtect is not: each part then reports its error.
    /// </summary>
    public static class HealthCollector
    {
        /// <summary>How far back the Windows event logs are read.</summary>
        public const int EventDays = 7;

        public static ServerHealth Collect(AuditOptions options)
        {
            var health = new ServerHealth();
            Console.WriteLine("Reading server health...");

            ManagementServer ms = null;
            try
            {
                ms = new ManagementServer(EnvironmentManager.Instance.MasterSite);
                var m = health.Management;
                m.ComputerName = Safe(() => ms.ComputerName, "");
                m.DomainName = Safe(() => ms.DomainName, "");
                m.Version = Safe(() => ms.Version, "");
                m.Platform = Known(Safe(() => ms.Platform, ""));
                m.Processors = Safe(() => ms.Processors, 0);
                m.MemoryMb = Safe(() => ms.PhysicalMemory, 0);
                m.ServiceAccount = AccountName(Safe(() => ms.ServiceAccount, ""));
                m.TimeZone = Safe(() => ms.TimeZone, "");
            }
            catch (Exception ex)
            {
                health.Management.Error = ex.Message;
            }

            if (ms != null)
            {
                ReadLicense(ms, health.License);
                ReadStorages(ms, health);
            }

            // One entry per machine, whatever it serves as.
            AddHost(health, HostOfManagement(health.Management, options), "Management server");
            foreach (var r in health.Recorders)
                AddHost(health, r.HostName, "Recording server");
            foreach (var host in health.Hosts)
            {
                Console.WriteLine("  Windows on {0}...", host.Host);
                WindowsHealth.Read(host, options);
                if (host.Error != null) Console.WriteLine("    not read: " + host.Error);
            }

            var managementHost = health.Hosts.FirstOrDefault(h => h.Roles.Contains("Management server"));
            if (managementHost != null && managementHost.IsLocal)
            {
                Console.WriteLine("  SQL Server...");
                SqlHealthReader.Read(health.Sql);
                if (health.Sql.Error != null) Console.WriteLine("    not read: " + health.Sql.Error);
            }
            return health;
        }

        static string HostOfManagement(ManagementInfo m, AuditOptions options)
        {
            return m.ComputerName.Length > 0 ? m.ComputerName : options.ServerUri.Host;
        }

        static void AddHost(ServerHealth health, string host, string role)
        {
            if (string.IsNullOrWhiteSpace(host)) return;
            var existing = health.Hosts.FirstOrDefault(h => SameMachine(h.Host, host));
            if (existing == null)
            {
                existing = new HostHealth { Host = host, IsLocal = WindowsHealth.IsLocal(host) };
                health.Hosts.Add(existing);
            }
            if (!existing.Roles.Contains(role)) existing.Roles.Add(role);
        }

        /// <summary>"SERVER" and "server.corp.local" are one machine.</summary>
        static bool SameMachine(string a, string b)
        {
            if (WindowsHealth.IsLocal(a) && WindowsHealth.IsLocal(b)) return true;
            return a.Split('.')[0].Equals(b.Split('.')[0], StringComparison.OrdinalIgnoreCase);
        }

        static void ReadLicense(ManagementServer ms, LicenseInfo license)
        {
            try
            {
                var info = ms.LicenseInformationFolder.LicenseInformations.FirstOrDefault();
                if (info == null) { license.Error = "no licence information on the site"; return; }
                license.Slc = Safe(() => info.Slc, "");
                license.Sku = Safe(() => info.Sku, "");
                license.CareLevel = Safe(() => info.CareLevel, "");
                license.CareId = Safe(() => info.CareId, "");

                // The folders are not filled in on the item as listed; each is read by its path.
                try
                {
                    foreach (var p in new LicenseInstalledProductFolder(ms.ServerId, info.Path + "/LicenseInstalledProductFolder")
                                         .LicenseInstalledProductChildItems)
                    {
                        license.Products.Add(new LicenseProduct
                        {
                            Name = Safe(() => p.ProductDisplayName, ""),
                            Slc = Safe(() => p.Slc, ""),
                            Expiration = Safe(() => p.ExpirationDate, ""),
                            CarePlus = Safe(() => p.CarePlus, ""),
                            CarePremium = Safe(() => p.CarePremium, "")
                        });
                    }

                    // "12 out of 25" per licence type; the detail list has the counts in trouble.
                    var overview = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var o in new LicenseOverviewAllFolder(ms.ServerId, info.Path + "/LicenseOverviewAllFolder")
                                          .LicenseOverviewAllChildItems)
                        overview[Safe(() => o.LicenseType, "")] = Safe(() => o.Activated, "");

                    foreach (var d in new LicenseDetailFolder(ms.ServerId, info.Path + "/LicenseDetailFolder").LicenseDetailChildItems)
                    {
                        var line = new LicenseLine
                        {
                            Type = Safe(() => d.LicenseType, ""),
                            Activated = Safe(() => d.Activated, ""),
                            ChangesWithoutActivation = Safe(() => d.ChangesWithoutActivation, ""),
                            InGrace = Safe(() => d.InGrace, 0),
                            GraceExpired = Safe(() => d.GraceExpired, ""),
                            NotLicensed = Safe(() => d.NotLicensed, ""),
                            Note = Safe(() => d.Note, "")
                        };
                        string used;
                        if (overview.TryGetValue(line.Type, out used) && used.Length > 0) line.Activated = used;
                        license.Lines.Add(line);
                    }
                }
                catch (Exception ex)
                {
                    license.DetailError = ex.Message;
                }
            }
            catch (Exception ex)
            {
                license.Error = ex.Message;
            }
        }

        static void ReadStorages(ManagementServer ms, ServerHealth health)
        {
            List<RecordingServer> recorders;
            try { recorders = ms.RecordingServerFolder.RecordingServers.ToList(); }
            catch (Exception ex)
            {
                health.Recorders.Add(new RecorderStorage { Name = "(recording servers)", Error = ex.Message });
                return;
            }

            foreach (var rs in recorders.OrderBy(r => Safe(() => r.Name, ""), StringComparer.OrdinalIgnoreCase))
            {
                var recorder = new RecorderStorage
                {
                    Name = Safe(() => rs.Name, "(unnamed recorder)"),
                    HostName = Safe(() => rs.HostName, ""),
                    Enabled = Safe(() => rs.Enabled, true)
                };
                health.Recorders.Add(recorder);
                try
                {
                    foreach (var st in rs.StorageFolder.Storages)
                    {
                        var storage = st;
                        recorder.Storages.Add(new StorageInfo
                        {
                            Name = Safe(() => storage.Name, ""),
                            StorageId = Safe(() => storage.Id, ""),
                            Path = Safe(() => storage.DiskPath, ""),
                            IsDefault = Safe(() => storage.IsDefault, false),
                            RetainMinutes = Safe(() => storage.RetainMinutes, 0),
                            MaxSizeMb = Safe(() => storage.MaxSize, 0),
                            UsedMb = UsedSpace(() => storage.ReadStorageInformation()),
                            Encryption = Safe(() => storage.EncryptionMethod, ""),
                            Signing = Safe(() => storage.Signing, false)
                        });
                        foreach (var ar in Safe(() => storage.ArchiveStorageFolder.ArchiveStorages.ToList(), new List<ArchiveStorage>()))
                        {
                            var archive = ar;
                            recorder.Storages.Add(new StorageInfo
                            {
                                Name = Safe(() => archive.Name, ""),
                                StorageId = Safe(() => storage.Id, ""),
                                Path = Safe(() => archive.DiskPath, ""),
                                IsArchive = true,
                                RetainMinutes = Safe(() => archive.RetainMinutes, 0),
                                MaxSizeMb = Safe(() => archive.MaxSize, 0),
                                UsedMb = UsedSpace(() => archive.ReadArchiveStorageInformation())
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    recorder.Error = ex.Message;
                }
            }
        }

        /// <summary>
        /// The space a storage uses, in MB, asked of its recording server through a
        /// server task; null when that server does not answer (stopped, unreachable).
        /// </summary>
        static long? UsedSpace(Func<ServerTask> start)
        {
            try
            {
                ServerTask task = start();
                for (int i = 0; i < 100 && task.State == StateEnum.InProgress; i++)
                {
                    System.Threading.Thread.Sleep(100);
                    task.UpdateState();
                }
                if (task.State != StateEnum.Success) return null;
                long used;
                return long.TryParse(task.GetProperty("UsedSpace"), out used) ? used : (long?)null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>The server's placeholder for a value it has none for is no value.</summary>
        static string Known(string value)
        {
            return value != null && value.StartsWith("[Not ", StringComparison.OrdinalIgnoreCase) ? "" : value ?? "";
        }

        /// <summary>The service account comes as a SID for the built-in accounts: "S-1-5-20" is NETWORK SERVICE.</summary>
        static string AccountName(string account)
        {
            if (account == null || !account.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) return account ?? "";
            try
            {
                return new System.Security.Principal.SecurityIdentifier(account)
                    .Translate(typeof(System.Security.Principal.NTAccount)).Value;
            }
            catch { return account; }
        }

        static T Safe<T>(Func<T> get, T fallback)
        {
            try { return get(); }
            catch { return fallback; }
        }
    }
}
