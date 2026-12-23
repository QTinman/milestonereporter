using System;
using System.Collections.Generic;

namespace XProtectCameraAudit.Model
{
    /// <summary>
    /// The state of the servers behind the cameras: what XProtect says of itself
    /// (Configuration API), what Windows says of each host (WMI, event log) and what
    /// SQL Server says of the databases. Every part is best-effort: one that could not
    /// be read carries its error and the report says so, rather than the run failing.
    /// </summary>
    public sealed class ServerHealth
    {
        public ManagementInfo Management = new ManagementInfo();
        public LicenseInfo License = new LicenseInfo();
        public List<RecorderStorage> Recorders = new List<RecorderStorage>();
        public List<HostHealth> Hosts = new List<HostHealth>();
        public SqlHealth Sql = new SqlHealth();
    }

    public sealed class ManagementInfo
    {
        public string ComputerName = "";
        public string DomainName = "";
        public string Version = "";
        public string Platform = "";
        public int Processors;
        public int MemoryMb;
        public string ServiceAccount = "";
        public string TimeZone = "";
        public string Error;
    }

    public sealed class LicenseInfo
    {
        public string Slc = "";
        public string Sku = "";
        public string CareLevel = "";
        public string CareId = "";
        public List<LicenseProduct> Products = new List<LicenseProduct>();
        public List<LicenseLine> Lines = new List<LicenseLine>();
        public string Error;
        /// <summary>Why the products or the per-type counts could not be read, when they could not.</summary>
        public string DetailError;
    }

    public sealed class LicenseProduct
    {
        public string Name = "";
        public string Slc = "";
        public string Expiration = "";
        public string CarePlus = "";
        public string CarePremium = "";
    }

    public sealed class LicenseLine
    {
        public string Type = "";
        public string Activated = "";
        public string ChangesWithoutActivation = "";
        public int InGrace;
        public string GraceExpired = "";
        public string NotLicensed = "";
        public string Note = "";
    }

    public sealed class RecorderStorage
    {
        public string Name = "";
        public string HostName = "";
        public bool Enabled = true;
        public List<StorageInfo> Storages = new List<StorageInfo>();
        public string Error;
    }

    public sealed class StorageInfo
    {
        public string Name = "";
        public string Path = "";
        /// <summary>The storage's id; an archive carries the id of the storage it belongs to.</summary>
        public string StorageId = "";
        public bool IsArchive;
        public bool IsDefault;
        public int RetainMinutes;
        public long MaxSizeMb;
        /// <summary>Null when the recording server did not answer for it.</summary>
        public long? UsedMb;
        public string Encryption = "";
        public bool Signing;
    }

    public sealed class HostHealth
    {
        public string Host = "";
        /// <summary>"Management server", "Recording server" or both.</summary>
        public List<string> Roles = new List<string>();
        public bool IsLocal;
        /// <summary>Set when Windows on the host could not be asked at all.</summary>
        public string Error;

        public string OsCaption = "";
        public string OsVersion = "";
        public DateTime? LastBootUtc;
        public long TotalMemoryMb;
        public long FreeMemoryMb;
        public List<DiskInfo> Disks = new List<DiskInfo>();
        public List<ServiceInfo> Services = new List<ServiceInfo>();
        public List<EventSource> Events = new List<EventSource>();
        /// <summary>More errors than were read; the counts are of the newest ones.</summary>
        public bool EventsTruncated;
        public string EventsError;
    }

    public sealed class DiskInfo
    {
        public string Drive = "";
        public string Label = "";
        public long SizeBytes;
        public long FreeBytes;

        public double FreePercent
        {
            get { return SizeBytes > 0 ? 100.0 * FreeBytes / SizeBytes : 0; }
        }
    }

    public sealed class ServiceInfo
    {
        public string Name = "";
        public string DisplayName = "";
        public string State = "";
        public string StartMode = "";
        public string Account = "";

        /// <summary>Set to start with Windows, yet not running.</summary>
        public bool ShouldBeRunning
        {
            get
            {
                return StartMode.Equals("Auto", StringComparison.OrdinalIgnoreCase)
                    && !State.Equals("Running", StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>Errors of one source in one Windows log over the period looked at.</summary>
    public sealed class EventSource
    {
        public string Log = "";
        public string Source = "";
        public int Count;
        public DateTime LatestUtc;
        public int LatestEventId;
    }

    public sealed class SqlHealth
    {
        /// <summary>False when there was nowhere to look (management server is another machine).</summary>
        public bool Attempted;
        public string Error;
        public List<SqlInstance> Instances = new List<SqlInstance>();
    }

    public sealed class SqlInstance
    {
        public string DataSource = "";
        public string Version = "";
        public string Level = "";
        public string Edition = "";
        public string Error;
        public List<SqlDatabase> Databases = new List<SqlDatabase>();

        public bool IsExpress
        {
            get { return Edition.IndexOf("Express", StringComparison.OrdinalIgnoreCase) >= 0; }
        }
    }

    public sealed class SqlDatabase
    {
        public string Name = "";
        /// <summary>What uses it: the names of the connection strings pointing at it.</summary>
        public string UsedBy = "";
        public long DataMb;
        public long LogMb;
        public DateTime? LastFullBackup;
        public bool BackupKnown;
        public string Error;
    }
}
