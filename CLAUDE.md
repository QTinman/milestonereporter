# CLAUDE.md - Milestone Reporter (XProtectCameraAudit)

## Markmið verkefnisins (project goal)

Verkfæri sem les Milestone XProtect-kerfi (aðeins lestur) og býr til skýrslur fyrir tæknimenn og viðskiptavini.
Í dag: myndavélaskýrsla (`XProtectCameraAudit`, HTML + CSV + PDF). Stefnan er að það verði eins og systurverkefnið
`C:\Users\sadmin\source\repos\DahuaNVRreport` (grafískt viðmót, ástand tækisins og "findings"), nánar:

1. **GUI** - Windows-viðmót yfir núverandi valkosti (þjónn, innskráning, viðskiptavinur, möppur, skýrslutegundir, keyra, log).
2. **Ástand þjónsins** - nýr hluti í skýrslunni: Milestone-þjónustur, diskar og laust pláss, upptökudiskar og varðveislutími,
   SQL, leyfi, útgáfur, atburðaskrár, fjöldi myndavéla eftir ástandi.
3. **Niðurstöður (findings) og skýrslur sem stilling** - alvarleiki, innri skýrsla á móti samantekt fyrir viðskiptavin
   (viðskiptavinatexti er sérstakt val, innri smáatriði eiga ekki að leka út).

Forgangur: 1 (viðmót) fyrst, því það sést strax og truflar ekkert sem virkar. Ákvarðanir sem enn vantar: sjá "Opið" neðst.

## Hvað er til í dag

- C#, **.NET Framework 4.8**, x64, MIP SDK (`MilestoneSystems.VideoOS.Platform.SDK` 23.2.1). Lausn: `XProtectCameraAudit.sln`.
- Aðeins lestur. Eina undantekningin er `--map-file ... --apply` (skrifar staðsetningar á Smart Map).
- Notandaleiðbeiningar: `README.md` (valkostir, útkoma, dreifing) og `scripts/TECHNICIAN-GUIDE.md` (skipanir eftir aðstæðum,
  nýjasta útgáfan; til er eldri afrit utan repo sem vantar Scenario 11, ekki nota það). Hönnun: `docs/BUILD-SPEC.md`.
- Keyrsla fyrir tæknimenn: `scripts/Run-TechnicianReport.cmd` (keyrir `.ps1` óháð execution policy). Skráir lykilorð tækja í
  skýrsluna (technician copy). Afrit fyrir viðskiptavin: keyra `XProtectCameraAudit.exe` beint, með `--redact` eftir þörfum.

### Uppbygging frumkóða (`src/XProtectCameraAudit/`)

| Skrá/mappa | Hlutverk |
|---|---|
| `Program.cs`, `AuditOptions.cs` | inngangur og valkostir (`--server`, `--auth`, `--customer`, `--recorder`, `--location`, `--per-location`, `--switch-ports`, `--redact`, `--passwords`, `--pdf`, `--map-file` o.fl.) |
| `Gui/GuiLauncher.cs`, `Gui/MainForm.cs` | WinForms-gluggi sem opnast þegar engin rök eru gefin; smíðar sömu rök og skipanalínan, kallar á `AuditOptions.Parse` og `Program.Run` á bakgrunnsþræði, og sýnir console-úttak í log. Man reiti (ekki lykilorð) í `%APPDATA%\XProtectCameraAudit\gui.txt` |
| `Auth/LoginManager.cs` | MIP SDK innskráning (basic, windows, windows-current); endurinnskráning einu sinni við `NotAuthorized` |
| `Enumeration/ConfigEnumerator.cs` | Configuration Items: ManagementServer > RecordingServer > Hardware > Camera |
| `Enumeration/DeviceGroups.cs`, `SwitchPortMap.cs`, `MacAddressResolver.cs`, `MapPlacer.cs` | staðsetningar (device groups), rofi og port, MAC, Smart Map |
| `Snapshot/SnapshotFetcher.cs`, `SnapshotArchive.cs` | mynd úr upptökuþjóni (`JPEGVideoSource`), geymsla síðustu góðu myndar |
| `Report/AuditReportGenerator.cs`, `CsvReportWriter.cs`, `PdfWriter.cs` | HTML, CSV, PDF (Edge/Chrome headless) |
| `Model/AuditModels.cs`, `Imaging/ImageHelper.cs` | gagnalíkan, myndvinnsla |

Skýrsla er búin til beint úr líkaninu í `AuditReportGenerator.cs` (engin stilling á borð við `reports.json` í Dahua-verkefninu enn).

## Skipanir

```
dotnet build XProtectCameraAudit.sln -c Release          # úttak: src\XProtectCameraAudit\bin\x64\Release\net48\
.\XProtectCameraAudit.exe --server http://localhost --auth windows-current --customer "Nafn" --pdf --output reports
```

Engin sjálfvirk próf eru til. Staðfestu breytingar með því að keyra á raunverulegu kerfi og lesa skýrsluna.

## Reglur og atriði sem þarf að muna

- **Dreifing:** heil byggingarmappa fer á vélina, `.exe` eitt og sér dugar ekki (MIP SDK hleður ~60 DLL úr möppunni). Vélin þarf
  Visual C++ 2015-2022 x64 runtime, og Edge eða Chrome fyrir PDF. Upptökuþjónar þurfa að vera aðgengilegir á port 7563, Management Server á 443/80.
- **Þráðun:** hver `JPEGVideoSource` er búin til, notuð og lokað á sama þræði (hörð regla í MIP SDK). Samtímis sótt er bundið við
  upptökuþjón (sjálfgefið 8).
- **Viðkvæmt:** lykilorð tækja (`--passwords`) fara í skýrslu og CSV sem skal meðhöndla sem leyndarmál. Engin lykilorð, skýrslur
  eða gögn viðskiptavina mega fara í git (`reports/`, `snapshots/` og úttak eru utan repo).
- Ekki setja lykilorð á skipanalínu (notaðu `--password-env` eða spurningu).
- **Milestone-þjónn með .NET 4.7.2:** þar sem forritið miðar á net48 kemur villa þegar vélin hefur bara 4.7.2. Ekki er mælt með að setja
  upp annað .NET á Milestone-þjóna. Kanna hvort `TargetFramework` megi vera `net472` með MIP SDK 23.2.1 (óprófað) í stað þess að breyta `.exe.config`.
- Notendatexti á að vera á íslensku nema annað sé sagt (eigandi verkefnisins skrifar íslensku); núverandi skýrsla og leiðbeiningar eru á ensku.

## Opið (ákveða áður en byrjað er)

- (Ákveðið 2026-12-23) GUI er WinForms í sama verkefni og sama `.exe`: engin rök = gluggi, einhver rök = CLI eins og áður.
  Forritið er áfram console-forrit (`OutputType=Exe`) svo úttak og exit-kóðar CLI haldist; CLI og `scripts/` mega ekki brotna.
  Smart Map (`--map-file`) er ekki með eigin reiti í glugganum, aðeins í gegnum "Aukavalkostir".
- Gagnaöflun fyrir ástand þjónsins: Configuration API, WMI/Windows og SQL (aðeins lestur). Hvaða réttindi þarf notandinn?
- Á skýrslan á íslensku, og á samantekt fyrir viðskiptavin að vera sérstök skýrsla eins og í Dahua-verkefninu?
