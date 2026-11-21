# Camera report: technician's guide

The report tool logs in to a Milestone XProtect system and lists every camera with
its snapshot, IP, MAC, login and, if you give it a switch export, its switch and port.
It only reads; it changes nothing in XProtect or on the cameras.

**`Run-TechnicianReport.cmd` makes the technician's copy, which holds device passwords
in cleartext. Do not hand it to the customer.** For a copy you can hand over, see
[Scenario 10](#10-a-copy-for-the-customer-no-passwords).

## Before you start

1. Copy the **whole** folder to the machine. The tool needs all its files, even where
   Milestone is already installed.
2. The machine needs the Visual C++ 2015-2022 x64 runtime, and Edge or Chrome for PDFs.
3. Open PowerShell in the folder and run the commands from there.
4. Log in to Windows as a user with access to XProtect, or use `-Auth` (Scenario 9).
   To see device passwords, the user needs the View Hardware Password permission.

Reports go in a `reports` folder beside the script, unless you set `-Output`.

## Which command do I need?

| I want | Scenario |
|---|---|
| One report covering everything | [1](#1-one-report-for-the-whole-system) |
| A separate report for each location | [2](#2-a-separate-report-for-each-location) |
| Switch and port for each camera | [3](#3-add-switch-and-port) |
| Only some locations | [4](#4-only-some-locations) |
| Only some recording servers | [5](#5-only-some-recording-servers) |
| A quick list without pictures | [6](#6-a-quick-check-without-snapshots) |
| A faster run without PDFs, or a different folder | [7](#7-no-pdf-another-folder-open-when-done) |
| Different rules for stale cameras or fetching | [8](#8-change-how-snapshots-are-fetched) |
| A system on another server, or another login | [9](#9-another-server-or-another-login) |
| A copy for the customer | [10](#10-a-copy-for-the-customer-no-passwords) |
| Cameras on the Smart Map from a list of addresses | [11](#11-put-cameras-on-the-smart-map) |

## Scenarios

### 1. One report for the whole system

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik"
```

Every recording server on this machine's Management Server, in one report.

### 2. A separate report for each location

A location is a **device group** in the Management Client that has cameras in it.
Use this when several locations share a recording server.

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -PerLocation
```

- Each location gets its own HTML, PDF and CSV, named after its group, e.g.
  `reykjavik-site-20261105-fellaskóli-technician.pdf`.
- An `-index.html` file links them all and lists every camera that needs attention.
- A group with no cameras gets no report, and neither does a folder that only holds
  subfolders.
- A camera in two groups is in both reports.
- Cameras in no group go in a "No device group" report, along with any recording
  server that could not be read.

### 3. Add switch and port

Works with any of the other scenarios.

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -PerLocation -SwitchPorts "VLAN 110.csv"
```

Put the file name in quotes if it has a space in it. If the file is in another folder,
give the full path. For several files, put commas inside the quotes:

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -SwitchPorts "VLAN 110.csv,VLAN 120.csv"
```

The file needs one address per line, separated by tabs, semicolons or commas:

```
Internet  ;10.110.26.107  ;Gi1/0/13;d443.0e9b.f130  ;ARPA   ;Vlan110;0102-s02 - 19005635;
```

MAC, IP, port and VLAN are recognised by what they look like, so their order does not
matter. The port must look like `Gi1/0/13`, with slashes; a plain `13` is not read as a
port. The switch name must be the last other text column, and it needs another text
column before it, like `Internet` above, or it is not read as the switch.

Check the line in the console after the run:

```
Switch ports: 39 addresses read (0 lines skipped); 37 of 39 devices placed.
```

### 4. Only some locations

```
.\Run-TechnicianReport.cmd -Customer "Árbæjarlaug" -Location "Árbæjarlaug"
.\Run-TechnicianReport.cmd -Customer "Sundlaugar" -Location "Árbæjarlaug,Klébergslaug"
.\Run-TechnicianReport.cmd -Customer "Skólar" -Location "Grunnskólar" -PerLocation
```

These give one location, then two locations in one report, then a separate report
for each group under `Grunnskólar`. Names ignore upper and lower case. If two groups
share a name, use the full path: `"Grunnskólar / Fellaskóli"`.

### 5. Only some recording servers

```
.\Run-TechnicianReport.cmd -Customer "Sundhöllin" -Recorder RS-CCTVISUN-02.rvk.borg
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -Recorder "RS-A,RS-B"
```

Use the server's name, its full host name or its short host name.

### 6. A quick check without snapshots

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -PerLocation -SkipSnapshots -NoPdf
```

Much faster. Good for checking the locations and switch ports before a full run.
No camera is checked for a picture, so "every camera gave a picture" means nothing here.

### 7. No PDF, another folder, open when done

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" -NoPdf -Output "D:\Reports\Reykjavik" -Open
```

With `-PerLocation`, `-Open` opens the index.

### 8. Change how snapshots are fetched

```
.\Run-TechnicianReport.cmd -Customer "Reykjavik" --staleness-minutes 120 --max-concurrent 4
```

- `--staleness-minutes`: a frame older than this shows as stale. Default 60.
- `--max-concurrent`: snapshots fetched at once per recording server. Default 8. Lower
  it if a recording server is under load.

### 9. Another server or another login

```
.\Run-TechnicianReport.cmd -Server http://mgmt.example.local -Customer "Acme"
.\Run-TechnicianReport.cmd -Server https://mgmt.example.local -Customer "Acme" -Auth basic -User tech
.\Run-TechnicianReport.cmd -Server http://mgmt.example.local -Customer "Acme" -Auth windows -User "DOMAIN\tech"
```

With `-Auth basic` or `-Auth windows` the script asks for the password. Never put it
on the command line. Use `https://` with `-Auth basic` where you can. If the server has a self-signed
certificate, add `-TrustCertThumbprint <thumbprint>`.

A location on a different Management Server needs its own run.

### 10. A copy for the customer (no passwords)

The script always includes passwords, so run the tool itself:

```
.\XProtectCameraAudit.exe --server http://localhost --auth windows-current --customer "Reykjavik" --pdf --output reports
```

This still shows IP addresses and usernames. To leave those out as well, add `--redact`.
The tool's options for locations also work here: `--per-location`, `--location "Name"`
and `--switch-ports "VLAN 110.csv"`. Repeat `--location` or `--switch-ports` for several.

### 11. Put cameras on the Smart Map

You need a list with each device's IP address and where it stands, for example:

```
Stöð;IP;Geo coordinates (Milestone)
Óðinsgata;157.157.248.226;64.143615, -21.932905
```

Separate `Lat` and `Lon` columns (or `Breidd` and `Lengd`) work too. First see what it would do;
nothing is changed:

```
.\XProtectCameraAudit.exe --server http://localhost --auth windows-current --map-file "stations.csv"
```

Every camera on the hardware at that address is listed with "would set". Addresses not found on
the system are listed at the end. When it looks right, write it:

```
.\XProtectCameraAudit.exe --server http://localhost --auth windows-current --map-file "stations.csv" --apply
```

A camera that already has a position is left where it is, since someone may have dragged it to its
exact spot. Add `--overwrite-map` to move those too. Add `--recorder` to limit it to one recording
server. The login needs rights to change camera settings.

## Reading the result

| In the report | Meaning | What to do |
|---|---|---|
| **fresh** (green) | Recent recorded frame | Nothing |
| **stale** (amber) | A frame exists, but it is old | Check whether the camera records on motion only |
| **no frame / error** (red) | No picture | Listed under **Needs attention**; check the camera |
| **disabled** | Turned off in XProtect | Not a fault; listed last |
| **Last known view** | The picture from an earlier run | Shows where a broken camera points |
| **Switch: not found** | Camera is not in the switch file | Check the file covers that VLAN, or check the MAC |

Pictures for "Last known view" are kept in `reports\snapshots`. Keep that folder
between runs.

| Exit code | Console says | Meaning |
|---|---|---|
| 0 | Done: every camera gave a picture | All good |
| 2 | Done, with cameras that gave no picture | The report is fine; see Needs attention |
| 1 | The report failed | See the messages above it |

Running again on the same day with the same `-Customer` overwrites that day's reports.

## When something goes wrong

| Message | Cause and fix |
|---|---|
| `...is not digitally signed` | You ran the `.ps1`. Run the `.cmd` instead. |
| `Cannot find path ...` | The switch file is not there, or the name has a space and no quotes. Use `-SwitchPorts "VLAN 110.csv"`. |
| `Unexpected '...'` | A name with a space has no quotes. |
| `no device group matches --location` | Typing error. The message lists the groups on the system. |
| `no recording server matches --recorder` | Typing error. The message lists the servers. |
| A group name contains a comma | The script splits on commas. Use scenario 10's `--location "Name, with comma"` on the tool itself. |
| Password shows `(unavailable)` | The user lacks the View Hardware Password permission. |
| `PDF not written` | Edge or Chrome is missing or too slow. The HTML report is still fine. |
| Tool does not start | Check the whole folder was copied and the Visual C++ runtime is installed. |
| Few or no cameras in a location | Check the group in the Management Client. Only cameras directly in a group count for that group. |

`--page-per-recorder` cannot be combined with `-PerLocation`.
