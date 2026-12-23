using System;
using System.Collections.Generic;
using System.Linq;
using VideoOS.Platform.ConfigurationItems;
using XProtectCameraAudit.Model;
using XProtectCameraAudit.Snapshot;

namespace XProtectCameraAudit.Enumeration
{
    /// <summary>
    /// The camera device groups of the Management Client, which is how a site names
    /// its locations; several locations can share one recording server. A location is
    /// a group with cameras directly in it, named by that group alone ("Fellaskóli"),
    /// or by its path ("Grunnskólar / Fellaskóli") when the name is not unique. Groups
    /// without cameras are no location. A camera can be in several.
    /// </summary>
    public sealed class DeviceGroups
    {
        public const string Separator = " / ";
        /// <summary>The report of cameras in no group, so none silently goes missing.</summary>
        public const string NoGroup = "No device group";

        readonly Dictionary<Guid, List<string>> _pathsByCamera = new Dictionary<Guid, List<string>>();
        readonly Dictionary<string, string> _locationByPath = new Dictionary<string, string>();
        readonly List<string> _paths = new List<string>();

        public static DeviceGroups Read(ManagementServer ms)
        {
            var groups = new DeviceGroups();
            try
            {
                groups.Walk(ms.CameraGroupFolder.CameraGroups, "");
            }
            catch (Exception ex)
            {
                Console.WriteLine("  device groups could not be read: {0}: {1}", ex.GetType().Name, ex.Message);
            }
            groups.NameLocations();
            return groups;
        }

        void Walk(IEnumerable<CameraGroup> level, string parent)
        {
            foreach (CameraGroup group in level)
            {
                string path = parent + group.Name;
                _paths.Add(path);
                try
                {
                    foreach (Camera cam in group.CameraFolder.Cameras)
                    {
                        Guid id;
                        if (!Guid.TryParse(cam.Id, out id)) continue;
                        List<string> paths;
                        if (!_pathsByCamera.TryGetValue(id, out paths))
                            _pathsByCamera[id] = paths = new List<string>();
                        if (!paths.Contains(path)) paths.Add(path);
                    }
                    Walk(group.CameraGroupFolder.CameraGroups, path + Separator);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("  device group '{0}' could not be read: {1}: {2}", path, ex.GetType().Name, ex.Message);
                }
            }
        }

        void NameLocations()
        {
            var withCameras = _pathsByCamera.Values.SelectMany(p => p).Distinct().ToList();
            foreach (var sameName in withCameras.GroupBy(LastPart, StringComparer.OrdinalIgnoreCase))
                foreach (var path in sameName)
                    _locationByPath[path] = sameName.Count() == 1 ? LastPart(path) : path;
        }

        static string LastPart(string path)
        {
            return path.Split(new[] { Separator }, StringSplitOptions.None).Last();
        }

        /// <summary>The locations the camera is in; none when it is in no group.</summary>
        public List<string> LocationsOf(Guid camera)
        {
            List<string> paths;
            if (!_pathsByCamera.TryGetValue(camera, out paths)) return new List<string>();
            return paths.Select(p => _locationByPath[p]).ToList();
        }

        public bool InScope(Guid camera, List<string> wanted)
        {
            List<string> paths;
            return _pathsByCamera.TryGetValue(camera, out paths) && paths.Any(p => wanted.Any(w => Matches(p, w)));
        }

        /// <summary>
        /// A name that matches nothing stops the run: a typo should not produce a report
        /// that looks complete but is missing a location.
        /// </summary>
        public void RequireAll(List<string> wanted)
        {
            var unknown = wanted.Where(w => !_paths.Any(p => Matches(p, w))).ToList();
            if (unknown.Count == 0) return;
            throw new AuditFatalException(
                "no device group matches --location " + string.Join(", ", unknown.Select(u => "'" + u + "'")) +
                ". The site has: " + (_paths.Count > 0 ? string.Join(", ", _paths) : "(no device groups)"), null);
        }

        /// <summary>
        /// The whole path, or any group along it, ignoring case: "Fellaskóli" finds that
        /// school and "Grunnskólar" every school under it.
        /// </summary>
        public static bool Matches(string path, string wanted)
        {
            if (path.Equals(wanted, StringComparison.OrdinalIgnoreCase)) return true;
            if (path.StartsWith(wanted + Separator, StringComparison.OrdinalIgnoreCase)) return true;
            return path.Split(new[] { Separator }, StringSplitOptions.None)
                .Any(part => part.Equals(wanted, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// One view of the site per location (--per-location), each a site of its own to
        /// report on. The cameras are shared with the site, not fetched again. What belongs
        /// to no location (a camera in no group, an unreachable recording server, hardware
        /// without cameras) goes under NoGroup.
        /// </summary>
        public List<SiteAudit> SplitByLocation(SiteAudit site, List<string> wanted)
        {
            // Only locations asked for: a chosen camera can also be in a group that was not.
            var locations = _locationByPath
                .Where(l => wanted.Count == 0 || wanted.Any(w => Matches(l.Key, w)))
                .Select(l => l.Value)
                .OrderBy(l => l, StringComparer.CurrentCultureIgnoreCase);

            var views = new List<SiteAudit>();
            foreach (var location in locations)
            {
                var view = View(site, location, r => false, h => false, c => c.Locations.Contains(location));
                // A group whose cameras are all on recording servers left out by --recorder.
                if (view.Recorders.Count > 0) views.Add(view);
            }

            var none = View(site, NoGroup, r => !r.Reachable, h => h.Cameras.Count == 0, c => c.Locations.Count == 0);
            if (none.Recorders.Count > 0) views.Add(none);
            return views;
        }

        static SiteAudit View(SiteAudit site, string location, Func<RecorderAudit, bool> keepRecorder,
            Func<HardwareAudit, bool> keepHardware, Func<CameraAudit, bool> keepCamera)
        {
            var view = site.WithRecorders(new List<RecorderAudit>());
            view.Location = location;
            foreach (var recorder in site.Recorders)
            {
                var hardwares = new List<HardwareAudit>();
                foreach (var hw in recorder.Hardwares)
                {
                    var cameras = hw.Cameras.Where(keepCamera).ToList();
                    if (cameras.Count > 0 || keepHardware(hw)) hardwares.Add(hw.WithCameras(cameras));
                }
                if (hardwares.Count > 0 || keepRecorder(recorder)) view.Recorders.Add(recorder.WithHardwares(hardwares));
            }
            return view;
        }
    }
}
