using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Management;
using System.Net;
using System.Security;
using XProtectCameraAudit.Model;

namespace XProtectCameraAudit.Health
{
    /// <summary>
    /// What Windows says of a host: system, disks, the Milestone and SQL services, and
    /// the errors in its event logs. Local machine: asked directly. Another machine:
    /// over WMI and the remote event log, which need Windows rights there (an
    /// administrator, as a rule) and the firewall to let them through.
    /// </summary>
    static class WindowsHealth
    {
        const int MaxEventsPerLog = 50000;

        public static bool IsLocal(string host)
        {
            if (string.IsNullOrEmpty(host)) return false;
            string shortName = host.Split('.')[0];
            if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1" || host == "::1" || host == ".")
                return true;
            if (shortName.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return true;
            try { return host.Equals(Dns.GetHostEntry("").HostName, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        public static void Read(HostHealth host, AuditOptions options)
        {
            ManagementScope scope;
            try
            {
                scope = Connect(host, options);
            }
            catch (Exception ex)
            {
                host.Error = ex.Message.Trim();
                return;
            }

            try
            {
                foreach (ManagementObject os in Query(scope,
                    "SELECT Caption, Version, LastBootUpTime, TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem"))
                {
                    host.OsCaption = Str(os["Caption"]);
                    host.OsVersion = Str(os["Version"]);
                    string boot = Str(os["LastBootUpTime"]);
                    if (boot.Length > 0) host.LastBootUtc = ManagementDateTimeConverter.ToDateTime(boot).ToUniversalTime();
                    host.TotalMemoryMb = Num(os["TotalVisibleMemorySize"]) / 1024;
                    host.FreeMemoryMb = Num(os["FreePhysicalMemory"]) / 1024;
                }

                foreach (ManagementObject d in Query(scope,
                    "SELECT DeviceID, VolumeName, Size, FreeSpace FROM Win32_LogicalDisk WHERE DriveType = 3"))
                {
                    if (Num(d["Size"]) <= 0) continue; // a drive letter with nothing in it
                    host.Disks.Add(new DiskInfo
                    {
                        Drive = Str(d["DeviceID"]),
                        Label = Str(d["VolumeName"]),
                        SizeBytes = Num(d["Size"]),
                        FreeBytes = Num(d["FreeSpace"])
                    });
                }
                host.Disks = host.Disks.OrderBy(d => d.Drive, StringComparer.OrdinalIgnoreCase).ToList();

                foreach (ManagementObject s in Query(scope,
                    "SELECT Name, DisplayName, State, StartMode, StartName FROM Win32_Service WHERE " +
                    "DisplayName LIKE 'Milestone%' OR Name LIKE 'VideoOS%' OR Name LIKE 'MSSQL%' OR Name = 'SQLSERVERAGENT' OR Name LIKE 'SQLAgent$%'"))
                {
                    host.Services.Add(new ServiceInfo
                    {
                        Name = Str(s["Name"]),
                        DisplayName = Str(s["DisplayName"]),
                        State = Str(s["State"]),
                        StartMode = Str(s["StartMode"]),
                        Account = Str(s["StartName"])
                    });
                }
                host.Services = host.Services.OrderBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
            }
            catch (Exception ex)
            {
                host.Error = ex.Message.Trim();
            }

            ReadEvents(host, options);
        }

        static ManagementScope Connect(HostHealth host, AuditOptions options)
        {
            var connection = new ConnectionOptions { Timeout = TimeSpan.FromSeconds(20) };
            string machine = ".";
            if (!host.IsLocal)
            {
                machine = host.Host;
                if (options.Auth == AuthMode.Windows && !string.IsNullOrEmpty(options.User))
                {
                    connection.Username = options.Domain.Length > 0 ? options.Domain + "\\" + options.User : options.User;
                    connection.Password = options.Password;
                }
            }
            var scope = new ManagementScope("\\\\" + machine + "\\root\\cimv2", connection);
            scope.Connect();
            return scope;
        }

        static ManagementObjectCollection Query(ManagementScope scope, string wql)
        {
            using (var searcher = new ManagementObjectSearcher(scope, new ObjectQuery(wql)))
                return searcher.Get();
        }

        /// <summary>
        /// Critical and error events of the last days in Application and System, counted
        /// per source: the pattern (one source failing hundreds of times) is what tells.
        /// </summary>
        static void ReadEvents(HostHealth host, AuditOptions options)
        {
            EventLogSession session = null;
            try
            {
                if (host.IsLocal) session = new EventLogSession();
                else if (options.Auth == AuthMode.Windows && !string.IsNullOrEmpty(options.User))
                {
                    var secret = new SecureString();
                    foreach (char c in options.Password ?? "") secret.AppendChar(c);
                    session = new EventLogSession(host.Host, options.Domain, options.User, secret, SessionAuthentication.Default);
                }
                else session = new EventLogSession(host.Host);

                long ms = (long)HealthCollector.EventDays * 24 * 60 * 60 * 1000;
                string xpath = "*[System[(Level=1 or Level=2) and TimeCreated[timediff(@SystemTime) <= " + ms + "]]]";
                var bySource = new Dictionary<string, EventSource>(StringComparer.OrdinalIgnoreCase);

                foreach (string log in new[] { "Application", "System" })
                {
                    var query = new EventLogQuery(log, PathType.LogName, xpath) { Session = session, ReverseDirection = true };
                    using (var reader = new EventLogReader(query))
                    {
                        for (int n = 0; n < MaxEventsPerLog; n++)
                        {
                            using (EventRecord record = reader.ReadEvent())
                            {
                                if (record == null) break;
                                if (n == MaxEventsPerLog - 1) host.EventsTruncated = true;
                                string source = record.ProviderName ?? "(unknown)";
                                string key = log + "|" + source;
                                EventSource entry;
                                if (!bySource.TryGetValue(key, out entry))
                                {
                                    // Newest first, so the first one seen is the latest.
                                    entry = new EventSource
                                    {
                                        Log = log,
                                        Source = source,
                                        LatestUtc = (record.TimeCreated ?? DateTime.Now).ToUniversalTime(),
                                        LatestEventId = record.Id
                                    };
                                    bySource[key] = entry;
                                }
                                entry.Count++;
                            }
                        }
                    }
                }
                host.Events = bySource.Values.OrderByDescending(e => e.Count).ThenBy(e => e.Source).ToList();
            }
            catch (Exception ex)
            {
                host.EventsError = ex.Message.Trim();
            }
            finally
            {
                if (session != null) session.Dispose();
            }
        }

        static string Str(object value)
        {
            return value == null ? "" : value.ToString().Trim();
        }

        static long Num(object value)
        {
            long n;
            return value != null && long.TryParse(value.ToString(), out n) ? n : 0;
        }
    }
}
