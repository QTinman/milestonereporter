using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using XProtectCameraAudit.Health;
using XProtectCameraAudit.Model;

namespace XProtectCameraAudit.Report
{
    /// <summary>
    /// The "Server health" part of the report. With --redact the licence code and the
    /// accounts the services run as are left out; the rest is the state of the system.
    /// </summary>
    static class HealthSection
    {
        const int MaxEventRows = 12;
        const int MaxShortCameras = 20;

        public static void Append(StringBuilder sb, SiteAudit site, AuditOptions options)
        {
            var health = site.Health;
            if (health == null) return;
            sb.AppendLine("<section class=\"recorder health\"><h1>Server health</h1>");
            Management(sb, health.Management, options);
            License(sb, health.License, options);
            Storage(sb, health);
            RecordingLength(sb, site, options);
            foreach (var host in health.Hosts) Host(sb, host, options);
            Sql(sb, health.Sql);
            sb.AppendLine("</section>");
        }

        static void Management(StringBuilder sb, ManagementInfo m, AuditOptions options)
        {
            sb.AppendLine("<h2>Management server</h2>");
            if (m.Error != null) { NotRead(sb, m.Error); return; }
            sb.AppendLine("<table class=\"sysinfo\">");
            Row(sb, "Computer", m.DomainName.Length > 0 ? m.ComputerName + " (" + m.DomainName + ")" : m.ComputerName);
            Row(sb, "XProtect version", m.Version);
            Row(sb, "Platform", m.Platform);
            if (m.Processors > 0) Row(sb, "Processors", m.Processors.ToString());
            if (m.MemoryMb > 0) Row(sb, "Memory", Size(m.MemoryMb));
            if (!options.Redact) Row(sb, "Service account", m.ServiceAccount);
            Row(sb, "Time zone", m.TimeZone);
            sb.AppendLine("</table>");
        }

        static void License(StringBuilder sb, LicenseInfo l, AuditOptions options)
        {
            sb.AppendLine("<h2>Licences</h2>");
            if (l.Error != null) { NotRead(sb, l.Error); return; }
            sb.AppendLine("<table class=\"sysinfo\">");
            if (!options.Redact) Row(sb, "Software licence code", l.Slc);
            Row(sb, "Product (SKU)", l.Sku);
            Row(sb, "Care level", l.CareLevel);
            if (!options.Redact) Row(sb, "Care ID", l.CareId);
            sb.AppendLine("</table>");
            if (l.DetailError != null) NotRead(sb, "licence counts: " + l.DetailError);

            if (l.Products.Count > 0)
            {
                sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Installed product</th><th>Expires</th><th>Care Plus</th><th>Care Premium</th></tr></thead><tbody>");
                foreach (var p in l.Products)
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}</td></tr>\n",
                        H(p.Name), Expiry(p.Expiration), Expiry(p.CarePlus), Expiry(p.CarePremium));
                sb.AppendLine("</tbody></table>");
            }
            if (l.Lines.Count > 0)
            {
                sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Licence type</th><th>Activated</th><th>Changes without activation</th>" +
                              "<th>In grace period</th><th>Grace expired</th><th>Without licence</th><th>Note</th></tr></thead><tbody>");
                foreach (var line in l.Lines)
                {
                    // A licence type the site neither has nor uses says nothing.
                    if (line.Activated.StartsWith("0 out of N/A", StringComparison.OrdinalIgnoreCase) && line.InGrace == 0
                        && !Positive(line.GraceExpired) && !Positive(line.NotLicensed)) continue;
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}</td><td>{4}</td><td>{5}</td><td>{6}</td></tr>\n",
                        H(line.Type), H(Dash(line.Activated)), H(Dash(line.ChangesWithoutActivation)),
                        line.InGrace > 0 ? Pill("warn", line.InGrace.ToString()) : "0",
                        Positive(line.GraceExpired) ? Pill("bad", line.GraceExpired) : H(Dash(line.GraceExpired)),
                        Positive(line.NotLicensed) ? Pill("bad", line.NotLicensed) : H(Dash(line.NotLicensed)),
                        H(line.Note));
                }
                sb.AppendLine("</tbody></table>");
            }
        }

        static void Storage(StringBuilder sb, ServerHealth health)
        {
            sb.AppendLine("<h2>Recording storage</h2>");
            if (health.Recorders.Count == 0) { sb.AppendLine("<p class=\"muted\">No recording servers.</p>"); return; }
            sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Recording server</th><th>Storage</th><th>Path</th>" +
                          "<th>Retention</th><th>Max size</th><th>Used</th><th>Encryption</th></tr></thead><tbody>");
            foreach (var r in health.Recorders)
            {
                string name = H(r.Name) + (r.Enabled ? "" : " " + Pill("muted-pill", "disabled"));
                if (r.Error != null || r.Storages.Count == 0)
                {
                    sb.AppendFormat("<tr><td>{0}</td><td colspan=\"6\">{1}</td></tr>\n", name,
                        r.Error != null ? Pill("bad", "not read") + " " + H(r.Error) : "<span class=\"muted\">no storage</span>");
                    continue;
                }
                foreach (var s in r.Storages)
                {
                    string used = "<span class=\"muted\">not answered</span>";
                    if (s.UsedMb.HasValue)
                    {
                        used = H(Size(s.UsedMb.Value));
                        if (s.MaxSizeMb > 0)
                        {
                            double pct = 100.0 * s.UsedMb.Value / s.MaxSizeMb;
                            used += " (" + pct.ToString("0", CultureInfo.InvariantCulture) + "%)";
                            // At its size limit the oldest video is deleted to make room,
                            // so the retention configured may not be what is kept.
                            if (pct >= 98) used += " " + Pill("warn", "at max size");
                        }
                    }
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}{2}</td><td>{3}</td><td>{4}</td><td>{5}</td><td>{6}</td><td>{7}</td></tr>\n",
                        name, H(s.Name),
                        s.IsArchive ? " <span class=\"muted\">archive</span>" : (s.IsDefault ? " <span class=\"muted\">default</span>" : ""),
                        H(s.Path), H(Retention(s.RetainMinutes)), H(s.MaxSizeMb > 0 ? Size(s.MaxSizeMb) : "—"), used,
                        s.IsArchive ? "" : H(EncryptionText(s)));
                    name = ""; // the server's name once, on its first row
                }
            }
            sb.AppendLine("</tbody></table>");
        }

        /// <summary>
        /// How far back each recording server's video really goes, from the oldest frame of
        /// every camera, beside the retention configured: the two differ when a storage
        /// fills before its time, and that shows nowhere in the configuration.
        /// </summary>
        static void RecordingLength(StringBuilder sb, SiteAudit site, AuditOptions options)
        {
            sb.AppendLine("<h2>Recording length</h2>");
            if (options.SkipSnapshots)
            {
                sb.AppendLine("<p class=\"muted\">Not measured: the run skipped the snapshots, and the oldest recording is read with them.</p>");
                return;
            }

            sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Recording server</th><th>Cameras recording</th><th>Shortest</th>" +
                          "<th>Median</th><th>Longest</th><th>Configured for them</th></tr></thead><tbody>");
            var behind = new System.Collections.Generic.List<string>();
            foreach (var recorder in site.Recorders)
            {
                var enabled = recorder.Hardwares.SelectMany(h => h.Cameras).Where(c => c.Enabled).ToList();
                // What a camera's video is kept for: the longest step of its own storage and
                // that storage's archives. Other storages on the server (metadata, say) do not count.
                var storages = site.Health.Recorders.Where(r => r.Name == recorder.Name).SelectMany(r => r.Storages).ToList();
                Func<CameraAudit, int> configuredFor = c => storages
                    .Where(s => s.StorageId.Length > 0 && s.StorageId.Equals(c.StorageId, StringComparison.OrdinalIgnoreCase))
                    .Select(s => s.RetainMinutes).DefaultIfEmpty(0).Max();

                var measured = enabled.Where(c => c.Snapshot.OldestFrameUtc.HasValue)
                    .Select(c => new { c.Name, Days = (site.GeneratedAtUtc - c.Snapshot.OldestFrameUtc.Value).TotalDays, Configured = configuredFor(c) })
                    .OrderBy(c => c.Days).ToList();

                var retentions = enabled.Select(configuredFor).Where(m => m > 0).Distinct().OrderBy(m => m).ToList();
                string configuredText = retentions.Count == 0 ? "—"
                    : retentions.Count == 1 ? Retention(retentions[0])
                    : Retention(retentions[0]) + " to " + Retention(retentions[retentions.Count - 1]);

                if (measured.Count == 0)
                {
                    sb.AppendFormat("<tr><td>{0}</td><td>0 of {1}</td><td colspan=\"3\"><span class=\"muted\">no recordings found</span></td><td>{2}</td></tr>\n",
                        H(recorder.Name), enabled.Count, H(configuredText));
                    continue;
                }
                sb.AppendFormat("<tr><td>{0}</td><td>{1} of {2}</td><td>{3}</td><td>{4}</td><td>{5}</td><td>{6}</td></tr>\n",
                    H(recorder.Name), measured.Count, enabled.Count, Days(measured[0].Days), Days(measured[measured.Count / 2].Days),
                    Days(measured[measured.Count - 1].Days), H(configuredText));

                behind.AddRange(measured.Where(c => c.Configured > 0 && c.Days < 0.8 * c.Configured / 1440.0)
                    .Select(c => H(c.Name) + " <span class=\"muted\">" + Days(c.Days) + " of " + Retention(c.Configured) + "</span>"));
            }
            sb.AppendLine("</tbody></table>");

            if (behind.Count > 0)
            {
                sb.AppendFormat("<p class=\"muted\">{0} cameras have less video than 80% of the retention configured for them " +
                    "(a camera added lately, one that records on motion only, or video deleted early at a full storage):</p>\n", behind.Count);
                sb.AppendLine("<p>" + string.Join(", ", behind.Take(MaxShortCameras)) +
                    (behind.Count > MaxShortCameras ? " <span class=\"muted\">and " + (behind.Count - MaxShortCameras) + " more; each camera's card and the CSV have its date.</span>" : "") + "</p>");
            }
        }

        static string Days(double days)
        {
            if (days < 1) return (days * 24).ToString("0", CultureInfo.InvariantCulture) + " h";
            return days.ToString(days < 10 ? "0.#" : "0", CultureInfo.InvariantCulture) + " days";
        }

        static void Host(StringBuilder sb, HostHealth host, AuditOptions options)
        {
            sb.AppendFormat("<h2>Windows: {0} <span class=\"muted\">{1}</span></h2>\n", H(host.Host), H(string.Join(", ", host.Roles)));
            if (host.Error != null && host.OsCaption.Length == 0)
            {
                NotRead(sb, host.Error + (host.IsLocal ? "" :
                    " (another machine: needs Windows administrator rights there, and WMI through its firewall)"));
                return;
            }

            sb.AppendLine("<table class=\"sysinfo\">");
            Row(sb, "Operating system", host.OsCaption + (host.OsVersion.Length > 0 ? " (" + host.OsVersion + ")" : ""));
            if (host.LastBootUtc.HasValue)
            {
                var up = DateTime.UtcNow - host.LastBootUtc.Value;
                Row(sb, "Running since", host.LastBootUtc.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "Z (" +
                    (up.TotalDays >= 2 ? (int)up.TotalDays + " days" : (int)up.TotalHours + " h") + ")");
            }
            if (host.TotalMemoryMb > 0)
                Row(sb, "Memory", Size(host.TotalMemoryMb) + ", " + Size(host.FreeMemoryMb) + " free");
            sb.AppendLine("</table>");
            if (host.Error != null) NotRead(sb, host.Error);

            if (host.Disks.Count > 0)
            {
                sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Disk</th><th>Label</th><th>Size</th><th>Free</th><th></th></tr></thead><tbody>");
                foreach (var d in host.Disks)
                {
                    string pill = d.FreePercent < 5 ? Pill("bad", "nearly full") : d.FreePercent < 15 ? Pill("warn", "low") : "";
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3} ({4}%)</td><td>{5}</td></tr>\n",
                        H(d.Drive), H(d.Label), H(Size(d.SizeBytes / 1048576)), H(Size(d.FreeBytes / 1048576)),
                        d.FreePercent.ToString("0", CultureInfo.InvariantCulture), pill);
                }
                sb.AppendLine("</tbody></table>");
            }

            if (host.Services.Count > 0)
            {
                sb.AppendFormat("<table class=\"worklist\"><thead><tr><th>Service</th><th>State</th><th>Start</th>{0}</tr></thead><tbody>\n",
                    options.Redact ? "" : "<th>Runs as</th>");
                foreach (var s in host.Services)
                {
                    bool running = s.State.Equals("Running", StringComparison.OrdinalIgnoreCase);
                    string state = running ? Pill("ok", s.State) : s.ShouldBeRunning ? Pill("bad", s.State) : Pill("muted-pill", s.State);
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td>{3}</tr>\n",
                        H(s.DisplayName), state, H(s.StartMode), options.Redact ? "" : "<td>" + H(s.Account) + "</td>");
                }
                sb.AppendLine("</tbody></table>");
            }

            if (host.EventsError != null)
                NotRead(sb, "event logs: " + host.EventsError);
            else if (host.Events.Count == 0)
                sb.AppendFormat("<p class=\"muted\">No errors in the Application and System logs in the last {0} days.</p>\n", HealthCollector.EventDays);
            else
            {
                sb.AppendFormat("<p class=\"muted\">Errors in the Windows event logs, last {0} days: {1} from {2} sources.</p>\n",
                    HealthCollector.EventDays, host.Events.Sum(e => e.Count) + (host.EventsTruncated ? "+ (the newest counted)" : ""), host.Events.Count);
                sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Source</th><th>Log</th><th>Errors</th><th>Latest</th><th>Event ID</th></tr></thead><tbody>");
                foreach (var e in host.Events.Take(MaxEventRows))
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}Z</td><td>{4}</td></tr>\n",
                        H(e.Source), H(e.Log), e.Count,
                        e.LatestUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), e.LatestEventId);
                sb.AppendLine("</tbody></table>");
                if (host.Events.Count > MaxEventRows)
                    sb.AppendFormat("<p class=\"muted\">and {0} more sources with fewer errors.</p>\n", host.Events.Count - MaxEventRows);
            }
        }

        static void Sql(StringBuilder sb, SqlHealth sql)
        {
            sb.AppendLine("<h2>SQL Server</h2>");
            if (!sql.Attempted)
            {
                sb.AppendLine("<p class=\"muted\">Not read: the tool was not run on the management server, where the connection settings are.</p>");
                return;
            }
            if (sql.Error != null) { NotRead(sb, sql.Error); return; }

            foreach (var instance in sql.Instances)
            {
                sb.AppendLine("<table class=\"sysinfo\">");
                Row(sb, "Instance", instance.DataSource);
                if (instance.Version.Length > 0)
                {
                    Row(sb, "Version", instance.Version + (instance.Level.Length > 0 ? " " + instance.Level : ""));
                    Row(sb, "Edition", instance.Edition);
                }
                sb.AppendLine("</table>");
                if (instance.Error != null) { NotRead(sb, instance.Error); continue; }

                sb.AppendLine("<table class=\"worklist\"><thead><tr><th>Database</th><th>Used by</th><th>Data</th><th>Log</th><th>Last full backup</th></tr></thead><tbody>");
                foreach (var db in instance.Databases)
                {
                    if (db.Error != null)
                    {
                        sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td colspan=\"3\">{2} {3}</td></tr>\n",
                            H(db.Name), H(db.UsedBy), Pill("bad", "not read"), H(db.Error));
                        continue;
                    }
                    string data = H(Size(db.DataMb));
                    if (instance.IsExpress)
                    {
                        // Express stops a database at 10 GB of data.
                        double pct = 100.0 * db.DataMb / 10240;
                        data += " of 10 GB";
                        if (pct >= 95) data += " " + Pill("bad", "Express limit");
                        else if (pct >= 80) data += " " + Pill("warn", "near Express limit");
                    }
                    string backup;
                    if (!db.BackupKnown) backup = "<span class=\"muted\">unknown (no rights to read it)</span>";
                    else if (!db.LastFullBackup.HasValue) backup = Pill("warn", "none recorded");
                    else
                    {
                        backup = H(db.LastFullBackup.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                        if ((DateTime.Now - db.LastFullBackup.Value).TotalDays > 30) backup += " " + Pill("warn", "over 30 days");
                    }
                    sb.AppendFormat("<tr><td>{0}</td><td>{1}</td><td>{2}</td><td>{3}</td><td>{4}</td></tr>\n",
                        H(db.Name), H(db.UsedBy), data, H(Size(db.LogMb)), backup);
                }
                sb.AppendLine("</tbody></table>");
            }
        }

        // ---- small helpers ----

        static string EncryptionText(StorageInfo s)
        {
            string e = string.IsNullOrEmpty(s.Encryption) || s.Encryption.Equals("None", StringComparison.OrdinalIgnoreCase) ? "none" : s.Encryption;
            return s.Signing ? e + ", signed" : e;
        }

        static string Retention(int minutes)
        {
            if (minutes <= 0) return "—";
            if (minutes % 1440 == 0) return (minutes / 1440) + " days";
            if (minutes < 1440) return (minutes / 60.0).ToString("0.#", CultureInfo.InvariantCulture) + " h";
            return (minutes / 1440.0).ToString("0.#", CultureInfo.InvariantCulture) + " days";
        }

        static string Size(long mb)
        {
            if (mb >= 1048576) return (mb / 1048576.0).ToString("0.##", CultureInfo.InvariantCulture) + " TB";
            if (mb >= 1024) return (mb / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
            return mb + " MB";
        }

        /// <summary>A date the server gives as ISO text, with a pill when it is near or past; other text as it is.</summary>
        static string Expiry(string value)
        {
            DateTime when;
            if (string.IsNullOrEmpty(value)) return "—";
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out when)) return H(value);
            string text = H(when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            double days = (when - DateTime.UtcNow).TotalDays;
            if (days < 0) return text + " " + Pill("bad", "expired");
            if (days < 60) return text + " " + Pill("warn", (int)days + " days left");
            return text;
        }

        static bool Positive(string number)
        {
            int n;
            return int.TryParse(number, out n) && n > 0;
        }

        static string Dash(string s)
        {
            return string.IsNullOrEmpty(s) ? "—" : s;
        }

        static string Pill(string kind, string text)
        {
            return "<span class=\"pill " + kind + "\">" + H(text) + "</span>";
        }

        static void NotRead(StringBuilder sb, string why)
        {
            sb.AppendFormat("<p>{0} <span class=\"muted\">{1}</span></p>\n", Pill("muted-pill", "not read"), H(why));
        }

        static void Row(StringBuilder sb, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            sb.AppendFormat("<tr><td>{0}</td><td>{1}</td></tr>\n", H(label), H(value));
        }

        static string H(string s)
        {
            return WebUtility.HtmlEncode(s ?? "");
        }
    }
}
