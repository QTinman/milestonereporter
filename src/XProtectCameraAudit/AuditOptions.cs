using System;
using System.Collections.Generic;
using System.Text;

namespace XProtectCameraAudit
{
    public enum AuthMode
    {
        /// <summary>XProtect Basic user (internal IDP).</summary>
        Basic,
        /// <summary>Explicit Windows/AD credentials.</summary>
        Windows,
        /// <summary>Windows credentials of the account running the tool.</summary>
        WindowsCurrentUser
        // External IDP (Entra/Okta/Keycloak) is intentionally not supported in v1:
        // it needs LoginProviderInformation plus a browser/device-code flow (§2).
    }

    public sealed class AuditOptions
    {
        public Uri ServerUri;
        public AuthMode Auth = AuthMode.Basic;
        public string User;
        public string Password;
        public string Domain = "";

        public string OutputDirectory = ".";
        public string ReportBaseName = "camera-audit";
        /// <summary>Customer/company name — shown in the header and baked into the filename.</summary>
        public string Customer = "";
        public bool PagePerRecorder;
        /// <summary>
        /// Recording servers to report on, by name or host name; empty = all of them.
        /// </summary>
        public List<string> Recorders = new List<string>();

        /// <summary>Device groups to report on, by name or path; empty = all of them.</summary>
        public List<string> Locations = new List<string>();

        /// <summary>A report of its own per device group with cameras, rather than one for the site.</summary>
        public bool PerLocation;

        /// <summary>Switch exports (IP, port, MAC, VLAN, switch per line) to place each device.</summary>
        public List<string> SwitchPortFiles = new List<string>();

        /// <summary>Primary liveness criterion (§4/§7): a frame older than this is amber, not green.</summary>
        public int StalenessMinutes = 60;
        /// <summary>Bounded pool per recording server; >8 tends to trigger ImageServer back-pressure (§5).</summary>
        public int MaxConcurrentPerRecorder = 8;
        public bool SkipSnapshots;
        public int ThumbnailWidth = 320;

        public bool TrustAnyCertificate;
        public string TrustedCertThumbprint;

        /// <summary>Omit hardware address/username-style fields from the report and CSV.</summary>
        public bool Redact;

        /// <summary>
        /// Positions to put cameras on the Smart Map, by device address; instead of a report.
        /// </summary>
        public string MapFile;
        /// <summary>Write the map positions; without it --map-file only shows what it would do.</summary>
        public bool Apply;
        /// <summary>Replace a position a camera already has.</summary>
        public bool OverwriteMap;

        /// <summary>Include device passwords — the technician's copy, not the customer's.</summary>
        public bool IncludePasswords;

        /// <summary>Leave the "Server health" part (services, disks, storage, SQL, licences) out.</summary>
        public bool NoHealth;

        /// <summary>Also print the HTML report to PDF (Edge/Chrome headless).</summary>
        public bool Pdf;

        /// <summary>
        /// Where each camera's last good thumbnail is kept between runs; null = none.
        /// Defaults to "snapshots" beside the report.
        /// </summary>
        public string ArchiveDirectory;
        bool _noArchive;

        public static AuditOptions Parse(string[] args, out string error)
        {
            error = null;
            var o = new AuditOptions();
            string passwordEnv = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                string Next()
                {
                    if (i + 1 >= args.Length) throw new ArgumentException("missing value for " + a);
                    return args[++i];
                }

                try
                {
                    switch (a)
                    {
                        case "--server": o.ServerUri = new Uri(Next(), UriKind.Absolute); break;
                        case "--auth":
                            string mode = Next().ToLowerInvariant();
                            if (mode == "basic") o.Auth = AuthMode.Basic;
                            else if (mode == "windows") o.Auth = AuthMode.Windows;
                            else if (mode == "windows-current") o.Auth = AuthMode.WindowsCurrentUser;
                            else { error = "unknown --auth mode '" + mode + "' (basic | windows | windows-current)"; return null; }
                            break;
                        case "--user": o.User = Next(); break;
                        case "--password": o.Password = Next(); break;
                        case "--password-env": passwordEnv = Next(); break;
                        case "--domain": o.Domain = Next(); break;
                        case "--output": o.OutputDirectory = Next(); break;
                        case "--name": o.ReportBaseName = Next(); break;
                        case "--customer": o.Customer = Next(); break;
                        case "--page-per-recorder": o.PagePerRecorder = true; break;
                        case "--recorder": o.Recorders.Add(Next().Trim()); break;
                        case "--location": o.Locations.Add(Next().Trim()); break;
                        case "--per-location": o.PerLocation = true; break;
                        case "--switch-ports": o.SwitchPortFiles.Add(Next()); break;
                        case "--staleness-minutes": o.StalenessMinutes = int.Parse(Next()); break;
                        case "--max-concurrent": o.MaxConcurrentPerRecorder = int.Parse(Next()); break;
                        case "--skip-snapshots": o.SkipSnapshots = true; break;
                        case "--thumb-width": o.ThumbnailWidth = int.Parse(Next()); break;
                        case "--trust-any-cert": o.TrustAnyCertificate = true; break;
                        case "--trust-cert-thumbprint": o.TrustedCertThumbprint = Next().Replace(" ", "").ToUpperInvariant(); break;
                        case "--redact": o.Redact = true; break;
                        case "--passwords": o.IncludePasswords = true; break;
                        case "--pdf": o.Pdf = true; break;
                        case "--no-health": o.NoHealth = true; break;
                        case "--archive": o.ArchiveDirectory = Next(); break;
                        case "--no-archive": o._noArchive = true; break;
                        case "--map-file": o.MapFile = Next(); break;
                        case "--apply": o.Apply = true; break;
                        case "--overwrite-map": o.OverwriteMap = true; break;
                        case "--help":
                        case "-h": error = ""; return null;
                        default: error = "unknown argument '" + a + "'"; return null;
                    }
                }
                catch (Exception ex)
                {
                    error = "bad value for " + a + ": " + ex.Message;
                    return null;
                }
            }

            if (o.ServerUri == null) { error = "--server is required"; return null; }
            if (o.Redact && o.IncludePasswords) { error = "--redact and --passwords exclude each other"; return null; }
            if (o.PerLocation && o.PagePerRecorder) { error = "--per-location and --page-per-recorder exclude each other"; return null; }
            if (o.MapFile != null && !System.IO.File.Exists(o.MapFile)) { error = "--map-file: no such file '" + o.MapFile + "'"; return null; }
            if ((o.Apply || o.OverwriteMap) && o.MapFile == null) { error = "--apply and --overwrite-map go with --map-file"; return null; }
            foreach (var file in o.SwitchPortFiles)
                if (!System.IO.File.Exists(file)) { error = "--switch-ports: no such file '" + file + "'"; return null; }

            if (o._noArchive) o.ArchiveDirectory = null;
            else if (string.IsNullOrEmpty(o.ArchiveDirectory))
                o.ArchiveDirectory = System.IO.Path.Combine(o.OutputDirectory, "snapshots");

            if (o.Password == null && passwordEnv != null)
                o.Password = Environment.GetEnvironmentVariable(passwordEnv);

            if (o.Auth != AuthMode.WindowsCurrentUser)
            {
                if (string.IsNullOrEmpty(o.User)) { error = "--user is required for --auth " + o.Auth; return null; }
                if (o.Password == null)
                    o.Password = PromptForPassword(o.User);
            }

            // Windows users may pass DOMAIN\user in one token.
            if (o.Auth == AuthMode.Windows && o.User != null && o.User.Contains("\\") && o.Domain.Length == 0)
            {
                var parts = o.User.Split(new[] { '\\' }, 2);
                o.Domain = parts[0];
                o.User = parts[1];
            }

            return o;
        }

        static string PromptForPassword(string user)
        {
            Console.Write("Password for {0}: ", user);
            var sb = new StringBuilder();
            while (true)
            {
                var key = Console.ReadKey(intercept: true);
                if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return sb.ToString(); }
                if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
                if (key.KeyChar != '\0') sb.Append(key.KeyChar);
            }
        }

        public static string Usage()
        {
            return string.Join(Environment.NewLine, new List<string>
            {
                "XProtectCameraAudit — read-only camera inventory + snapshot report for Milestone XProtect",
                "",
                "usage: XProtectCameraAudit --server https://mgmt-server [options]",
                "       XProtectCameraAudit                (no arguments: opens the window)",
                "",
                "auth:",
                "  --auth basic|windows|windows-current   site auth mode (default: basic)",
                "  --user <name>                          user name (or DOMAIN\\user for windows)",
                "  --password <pass>                      password (omit to be prompted)",
                "  --password-env <VAR>                   read password from environment variable",
                "  --domain <domain>                      Windows domain (if not given via DOMAIN\\user)",
                "",
                "certificates (self-signed servers — explicit opt-in only, never silent):",
                "  --trust-cert-thumbprint <sha1-hex>     trust exactly this server certificate",
                "  --trust-any-cert                       trust any certificate (logs each one; test only)",
                "",
                "scope:",
                "  --recorder <name|host>                 only this recording server, by name or host name;",
                "                                         repeat for several (default: all of them)",
                "  --location <name>                      only this device group, by name or path; a parent group",
                "                                         takes all under it; repeat for several (default: all)",
                "",
                "  --switch-ports <file>                  switch export (IP, port, MAC, VLAN, switch per line);",
                "                                         shows each device's switch and port. Repeat for several",
                "",
                "snapshots:",
                "  --staleness-minutes <n>                frame older than this = stale/amber (default: 60)",
                "  --max-concurrent <n>                   parallel fetches per recording server (default: 8)",
                "  --thumb-width <px>                     thumbnail width (default: 320)",
                "  --skip-snapshots                       inventory only, no frames",
                "  --archive <dir>                        keep each camera's last good snapshot here between runs,",
                "                                         shown when a camera later has none (default: <output>\\snapshots)",
                "  --no-archive                           do not read or keep the archive",
                "",
                "output:",
                "  --output <dir>                         output directory (default: current)",
                "  --customer <name>                      customer/company; shown in header, baked into filename",
                "  --name <base>                          report base name when --customer is not set (default: camera-audit)",
                "  --page-per-recorder                    one HTML page per recording server + index (500+ cams)",
                "  --per-location                         a separate report (HTML, PDF, CSV) per device group with",
                "                                         cameras, named after that group, + index",
                "  --redact                               omit hardware addresses/usernames from output",
                "  --pdf                                  also write the report as PDF (uses Edge or Chrome)",
                "  --no-health                            leave out \"Server health\": Milestone services, disks, recording",
                "                                         storage and retention, licences, SQL Server, event log errors.",
                "                                         Windows and SQL are read as the account running the tool",
                "  --passwords                            include device passwords (technician copy; needs the",
                "                                         View Hardware Password permission)",
                "",
                "smart map (changes the site; no report is made):",
                "  --map-file <csv>                       put cameras on the Smart Map: a header line, then per line",
                "                                         a device address (IP column) and Lat and Lon (or one",
                "                                         'lat, lon' column). Every camera on that hardware gets",
                "                                         the position. Shows what it would do and changes nothing",
                "  --apply                                write the positions",
                "  --overwrite-map                        also move cameras that already have a position",
                "                                         (default: leave those where they are)",
            });
        }
    }
}
