using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using XProtectCameraAudit.Auth;
using XProtectCameraAudit.Enumeration;
using XProtectCameraAudit.Model;
using XProtectCameraAudit.Report;
using XProtectCameraAudit.Snapshot;

namespace XProtectCameraAudit
{
    /// <summary>
    /// Read-only XProtect camera audit: one process, one login, config enumeration via
    /// the Configuration Items API, recorded-primary snapshots via JPEGVideoSource,
    /// single self-contained HTML report + companion CSV.
    /// Exit codes: 0 = all cameras produced a frame, 2 = completed with gaps, 1 = fatal.
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            // No arguments: the window. Any argument: the command line, as before.
            if (args.Length == 0) return Gui.GuiLauncher.Run();

            string parseError;
            var options = AuditOptions.Parse(args, out parseError);
            if (options == null)
            {
                if (!string.IsNullOrEmpty(parseError)) Console.Error.WriteLine("error: " + parseError + Environment.NewLine);
                Console.WriteLine(AuditOptions.Usage());
                return string.IsNullOrEmpty(parseError) ? 0 : 1;
            }
            return Run(options);
        }

        /// <summary>
        /// One run, from login to logout; shared by the command line and the window.
        /// <paramref name="writtenFiles"/>, when given, receives the full paths written.
        /// </summary>
        public static int Run(AuditOptions options, List<string> writtenFiles = null)
        {
            var login = new LoginManager(options);
            try
            {
                login.InstallCertificatePolicy();
                login.Initialize();
                login.Login();

                if (options.MapFile != null)
                    return MapPlacer.Run(options);

                Console.WriteLine("Enumerating configuration...");
                var site = ConfigEnumerator.Enumerate(options);
                int cameraCount = site.Recorders.SelectMany(r => r.Hardwares).Sum(h => h.Cameras.Count);
                if (site.RecordersOnSite > site.Recorders.Count)
                    Console.WriteLine("Reporting on {0} of {1} recording servers: {2}; {3} cameras.",
                        site.Recorders.Count, site.RecordersOnSite,
                        string.Join(", ", site.Recorders.Select(r => r.Name)), cameraCount);
                else
                    Console.WriteLine("Found {0} recording servers, {1} cameras.", site.Recorders.Count, cameraCount);
                var inGroups = site.Recorders.SelectMany(r => r.Hardwares).SelectMany(h => h.Cameras).Where(c => c.Locations.Count > 0).ToList();
                Console.WriteLine("Locations (device groups with cameras): {0}; {1} cameras in none.",
                    inGroups.SelectMany(c => c.Locations).Distinct().Count(), cameraCount - inGroups.Count);

                if (!options.NoHealth)
                    site.Health = Health.HealthCollector.Collect(options);

                if (options.SwitchPortFiles.Count > 0)
                {
                    var switchPorts = SwitchPortMap.Load(options.SwitchPortFiles);
                    int placed = switchPorts.Apply(site);
                    int devices = site.Recorders.Sum(r => r.Hardwares.Count);
                    Console.WriteLine("Switch ports: {0} addresses read ({1} lines skipped); {2} of {3} devices placed.",
                        switchPorts.Lines, switchPorts.Skipped, placed, devices);
                }

                if (options.IncludePasswords)
                    Console.WriteLine("NOTE: report and CSV include device IP, username and PASSWORD in cleartext - " +
                                      "a technician's copy; do not hand it to the customer.");
                else if (!options.Redact)
                    Console.WriteLine("NOTE: report and CSV include device IP and username (no passwords). " +
                                      "Run with --redact to omit them.");

                if (!options.SkipSnapshots && cameraCount > 0)
                    new SnapshotFetcher(options, login).FetchAll(site);
                if (options.ArchiveDirectory != null)
                    new SnapshotArchive(options.ArchiveDirectory).Apply(site);

                Directory.CreateDirectory(options.OutputDirectory);
                string baseName = BuildBaseName(options, site);
                var written = new List<string>();

                if (options.PerLocation)
                {
                    var reports = new List<KeyValuePair<SiteAudit, string>>();
                    var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var view in site.Groups.SplitByLocation(site, options.Locations))
                    {
                        // Two group names can make the same file name ("A/B" and "A B").
                        view.Health = null; // the site's, shown on the index; not each location's
                        string stem = BuildBaseName(options, view), unique = stem;
                        for (int n = 2; !used.Add(unique); n++) unique = stem + "-" + n;

                        string html = unique + ".html";
                        File.WriteAllText(Path.Combine(options.OutputDirectory, html),
                            AuditReportGenerator.GenerateCameraAudit(view, options), Encoding.UTF8);
                        written.Add(html);
                        WritePdf(options, html, written);
                        CsvReportWriter.Write(view, options, Path.Combine(options.OutputDirectory, unique + ".csv"));
                        written.Add(unique + ".csv");
                        reports.Add(new KeyValuePair<SiteAudit, string>(view, html));
                    }
                    string index = baseName + "-index.html";
                    File.WriteAllText(Path.Combine(options.OutputDirectory, index),
                        AuditReportGenerator.GenerateLocationIndex(site, options, reports), Encoding.UTF8);
                    written.Insert(0, index);
                    Console.WriteLine();
                    Console.WriteLine("{0} location reports.", reports.Count);
                }
                else if (options.PagePerRecorder)
                {
                    var pages = new List<KeyValuePair<RecorderAudit, string>>();
                    int page = 0;
                    foreach (var recorder in site.Recorders)
                    {
                        // page counter keeps filenames unique for duplicate/empty recorder names
                        string file = string.Format("{0}-{1:D2}-{2}.html", baseName, ++page, Slug(recorder.Name));
                        File.WriteAllText(Path.Combine(options.OutputDirectory, file),
                            AuditReportGenerator.GenerateRecorderPage(site, recorder, options), Encoding.UTF8);
                        pages.Add(new KeyValuePair<RecorderAudit, string>(recorder, file));
                        written.Add(file);
                    }
                    string index = baseName + ".html";
                    File.WriteAllText(Path.Combine(options.OutputDirectory, index),
                        AuditReportGenerator.GenerateIndex(site, options, pages), Encoding.UTF8);
                    written.Insert(0, index);
                }
                else
                {
                    string html = baseName + ".html";
                    File.WriteAllText(Path.Combine(options.OutputDirectory, html),
                        AuditReportGenerator.GenerateCameraAudit(site, options), Encoding.UTF8);
                    written.Add(html);
                }

                if (!options.PerLocation)
                {
                    // Each HTML page written gets its PDF beside it.
                    foreach (var page in written.ToList())
                        WritePdf(options, page, written);

                    string csv = baseName + ".csv";
                    CsvReportWriter.Write(site, options, Path.Combine(options.OutputDirectory, csv));
                    written.Add(csv);
                }

                Console.WriteLine();
                foreach (var file in written)
                    Console.WriteLine("Wrote " + Path.Combine(options.OutputDirectory, file));
                if (writtenFiles != null)
                    writtenFiles.AddRange(written.Select(f => Path.GetFullPath(Path.Combine(options.OutputDirectory, f))));

                var cams = site.Recorders.SelectMany(r => r.Hardwares).SelectMany(h => h.Cameras).ToList();
                bool gaps = cams.Any(c => c.Snapshot.HasNoFrame);
                return gaps ? 2 : 0;
            }
            catch (AuditFatalException ex)
            {
                Console.Error.WriteLine("FATAL: " + ex.Message);
                return 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FATAL: " + ex.Message);
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
            finally
            {
                login.Logout();
            }
        }

        static void WritePdf(AuditOptions options, string page, List<string> written)
        {
            if (!options.Pdf) return;
            string pdf = Path.ChangeExtension(page, ".pdf");
            if (PdfWriter.Write(Path.Combine(options.OutputDirectory, page),
                                Path.Combine(options.OutputDirectory, pdf)))
                written.Add(pdf);
        }

        /// <summary>
        /// Self-identifying file stem. With --customer: "customer-site-yyyyMMdd"
        /// (e.g. acme-northgate-20260703) so files sort and read as records. A same-day
        /// re-run overwrites the day's file by design; drop --customer to fall back to a
        /// timestamped "base-yyyyMMdd-HHmmss" name that never collides.
        /// </summary>
        static string BuildBaseName(AuditOptions options, SiteAudit site)
        {
            if (!string.IsNullOrEmpty(options.Customer))
            {
                string stem = Slug(options.Customer);
                string sitePart = Slug(site.SiteName);
                if (sitePart.Length > 0 && sitePart != stem) stem += "-" + sitePart;
                return stem + "-" + site.GeneratedAtUtc.ToString("yyyyMMdd") + ScopeSuffix(options, site) + CopySuffix(options);
            }
            return options.ReportBaseName + "-" + site.GeneratedAtUtc.ToString("yyyyMMdd-HHmmss") + ScopeSuffix(options, site) + CopySuffix(options);
        }

        /// <summary>
        /// A report on some of the recording servers names them, so it reads as partial
        /// and a same-day run never overwrites the whole site's report.
        /// </summary>
        static string ScopeSuffix(AuditOptions options, SiteAudit site)
        {
            if (site.Location.Length > 0) return "-" + Slug(site.Location);
            if (options.Locations.Count > 0) return "-" + string.Join("-", options.Locations.Select(Slug));
            if (site.RecordersOnSite <= site.Recorders.Count) return "";
            return "-" + string.Join("-", site.Recorders.Select(r => Slug(r.Name)).Where(s => s.Length > 0));
        }

        /// <summary>The copy with passwords says so in its name, and never overwrites the customer's.</summary>
        static string CopySuffix(AuditOptions options)
        {
            return options.IncludePasswords ? "-technician" : "";
        }

        static string Slug(string name)
        {
            var sb = new StringBuilder();
            char prev = '-';
            foreach (char c in (name ?? "").ToLowerInvariant())
            {
                char m = char.IsLetterOrDigit(c) ? c : '-';
                if (m == '-' && prev == '-') continue; // collapse runs of separators
                sb.Append(m);
                prev = m;
            }
            return sb.ToString().Trim('-');
        }
    }
}
