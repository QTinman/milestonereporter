using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using VideoOS.Platform;
using VideoOS.Platform.ConfigurationItems;
using XProtectCameraAudit.Snapshot;

namespace XProtectCameraAudit.Enumeration
{
    /// <summary>
    /// Puts cameras on the Smart Map (--map-file): each line of the file gives a device
    /// address and where it stands, and every camera on the hardware at that address
    /// gets that position. Matching by address, not by name, because camera names on a
    /// site are rarely the names the customer's list uses.
    ///
    /// The one part of the tool that changes the site, so it writes nothing until
    /// --apply is given, and leaves a position already set alone unless --overwrite-map
    /// is given: a technician may have moved the camera to its exact spot by hand.
    /// </summary>
    public static class MapPlacer
    {
        sealed class Place
        {
            public string Label = "";
            public string Host = "";
            public double Lat;
            public double Lon;
            public int Line;
            public bool Found;
        }

        public static int Run(AuditOptions options)
        {
            var places = Load(options.MapFile);
            Console.WriteLine("Map file: {0} positions.", places.Count);
            var byHost = new Dictionary<string, Place>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in places)
            {
                if (byHost.ContainsKey(p.Host))
                    throw Bad(string.Format("--map-file line {0}: {1} is already on line {2}",
                        p.Line, p.Host, byHost[p.Host].Line));
                byHost[p.Host] = p;
            }

            var ms = new ManagementServer(EnvironmentManager.Instance.MasterSite);
            int set = 0, same = 0, kept = 0, failed = 0;
            Console.WriteLine();
            foreach (RecordingServer rs in ConfigEnumerator.SelectRecorders(ms.RecordingServerFolder.RecordingServers.ToList(), options.Recorders))
            {
                foreach (Hardware hw in rs.HardwareFolder.Hardwares)
                {
                    Place place;
                    if (!byHost.TryGetValue(HostOf(hw.Address), out place)) continue;
                    place.Found = true;
                    string wanted = ToWkt(place);

                    foreach (Camera cam in hw.CameraFolder.Cameras)
                    {
                        string now = (cam.GisPoint ?? "").Trim();
                        bool empty = now.Length == 0 || now.Equals("POINT EMPTY", StringComparison.OrdinalIgnoreCase);
                        string state;
                        if (SamePoint(now, place)) { state = "already there"; same++; }
                        else if (!empty && !options.OverwriteMap) { state = "kept " + now + " (--overwrite-map to replace)"; kept++; }
                        else if (!options.Apply) { state = (empty ? "would set " : "would move from " + now + " to ") + wanted; set++; }
                        else
                        {
                            try
                            {
                                cam.GisPoint = wanted;
                                cam.Save();
                                state = "set " + wanted;
                                set++;
                            }
                            catch (Exception ex)
                            {
                                state = "FAILED: " + ex.Message;
                                failed++;
                            }
                        }
                        Console.WriteLine("  {0,-28} {1,-40} {2}", Clip(place.Label, 28), Clip(cam.Name, 40), state);
                    }
                }
            }

            var missing = places.Where(p => !p.Found).ToList();
            Console.WriteLine();
            foreach (var p in missing)
                Console.WriteLine("  {0,-28} no hardware at {1}", Clip(p.Label, 28), p.Host);
            Console.WriteLine();
            Console.WriteLine("{0} cameras {1}, {2} already in place, {3} kept where they were, {4} failed; {5} of {6} addresses not found.",
                set, options.Apply ? "placed" : "to place", same, kept, failed, missing.Count, places.Count);
            if (!options.Apply && set > 0)
                Console.WriteLine("Nothing was changed. Run again with --apply to write these positions.");
            return failed > 0 || missing.Count > 0 ? 2 : 0;
        }

        /// <summary>
        /// A header line names the columns: the address in "IP", "Address" or "Hardware";
        /// the position in "Lat"/"Latitude"/"Breidd" and "Lon"/"Longitude"/"Lengd", or in
        /// one "lat, lon" column ("Geo coordinates", "Coordinates", "Hnit"). An optional
        /// "Name"/"Stöð" column labels the output. Separated by ; or tabs or commas.
        /// </summary>
        static List<Place> Load(string file)
        {
            var lines = File.ReadAllLines(file, Encoding.UTF8);
            if (lines.Length == 0) throw Bad("--map-file is empty");
            char sep = lines[0].Contains(";") ? ';' : lines[0].Contains("\t") ? '\t' : ',';
            var header = SplitLine(lines[0], sep).Select(h => h.Trim().ToLowerInvariant()).ToList();

            int ip = Column(header, "ip", "address", "hardware", "heimilisfang");
            int lat = Column(header, "lat", "latitude", "breidd");
            int lon = Column(header, "lon", "lng", "longitude", "lengd");
            int both = Column(header, "geo coordinates", "geo coordinates (milestone)", "coordinates", "hnit");
            int name = Column(header, "name", "nafn", "stöð", "stod", "location");
            if (ip < 0) throw Bad("--map-file: no IP/Address column in the header line");
            if ((lat < 0 || lon < 0) && both < 0)
                throw Bad("--map-file: no Lat and Lon columns, nor a 'lat, lon' column, in the header line");

            var places = new List<Place>();
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0) continue;
                var f = SplitLine(lines[i], sep);
                string Get(int c) => c >= 0 && c < f.Count ? f[c].Trim() : "";

                var p = new Place { Line = i + 1, Host = HostOf(Get(ip)) };
                p.Label = name >= 0 ? Get(name) : p.Host;
                string latText = Get(lat), lonText = Get(lon);
                if ((latText.Length == 0 || lonText.Length == 0) && both >= 0)
                {
                    var parts = Get(both).Split(',');
                    if (parts.Length == 2) { latText = parts[0]; lonText = parts[1]; }
                }
                if (p.Host.Length == 0)
                    throw Bad(string.Format("--map-file line {0}: no address", p.Line));
                if (!double.TryParse(latText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out p.Lat) ||
                    !double.TryParse(lonText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out p.Lon) ||
                    Math.Abs(p.Lat) > 90 || Math.Abs(p.Lon) > 180)
                    throw Bad(string.Format("--map-file line {0}: '{1}', '{2}' is not a latitude and longitude",
                        p.Line, latText, lonText));
                places.Add(p);
            }
            return places;
        }

        static AuditFatalException Bad(string message)
        {
            return new AuditFatalException(message, null);
        }

        static int Column(List<string> header, params string[] names)
        {
            foreach (var n in names)
            {
                int i = header.IndexOf(n);
                if (i >= 0) return i;
            }
            return -1;
        }

        /// <summary>Splits on the separator, keeping a quoted field (which may hold it) whole.</summary>
        static List<string> SplitLine(string line, char sep)
        {
            var fields = new List<string>();
            var sb = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (c == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (c == sep && !quoted) { fields.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            fields.Add(sb.ToString());
            return fields;
        }

        /// <summary>"http://157.157.248.226/", "157.157.248.226:80" and "157.157.248.226" are one device.</summary>
        static string HostOf(string address)
        {
            string a = (address ?? "").Trim();
            if (a.Length == 0) return "";
            Uri uri;
            if (!a.Contains("://")) a = "http://" + a;
            return Uri.TryCreate(a, UriKind.Absolute, out uri) ? uri.Host : "";
        }

        // XProtect keeps the position as WKT, longitude first.
        static string ToWkt(Place p)
        {
            return string.Format(CultureInfo.InvariantCulture, "POINT ({0:0.######} {1:0.######})", p.Lon, p.Lat);
        }

        static bool SamePoint(string wkt, Place p)
        {
            var parts = wkt.Replace("POINT", "").Trim().Trim('(', ')').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double lon, lat;
            return parts.Length == 2 &&
                   double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out lon) &&
                   double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out lat) &&
                   Math.Abs(lon - p.Lon) < 1e-6 && Math.Abs(lat - p.Lat) < 1e-6;
        }

        static string Clip(string s, int width)
        {
            s = s ?? "";
            return s.Length <= width ? s : s.Substring(0, width - 1) + "…";
        }
    }
}
