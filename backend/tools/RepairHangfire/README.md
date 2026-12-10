# Restore missing Hangfire version metadata

This LocalDB-only maintenance tool addresses an empty `[HangFire].[Schema]` table when the job tables already exist. It creates a temporary reference database with the application's exact Hangfire package, compares the tables, columns, indexes, defaults, foreign keys, and check constraints, and refuses changes unless the schemas match. The reference database is removed afterward.

From the repository root:

```powershell
dotnet restore backend/tools/RepairHangfire/RepairHangfire.csproj --configfile backend/NuGet.Config
# Inspect only:
dotnet run --project backend/tools/RepairHangfire/RepairHangfire.csproj -c Release --no-restore
# Repeat the checks, then restore one missing version row:
dotnet run --project backend/tools/RepairHangfire/RepairHangfire.csproj -c Release --no-restore -- --apply
```

The default database is `localleadai_db` on `MSSQLLocalDB`. An alternate LocalDB connection can be supplied in `REPAIR_CONNECTION_STRING`. SQL Server instances outside LocalDB are rejected. A repair record is saved under the gitignored `.local-agent/repairs/` directory. Existing metadata is left unchanged. No job tables, jobs, businesses, leads, or users are deleted.

After deploying the demo-audit guard and restarting the application, this command requeues up to 100 scheduled and 100 failed jobs for unchanged known demo fixtures only:

```powershell
dotnet run --project backend/tools/RepairHangfire/RepairHangfire.csproj -c Release --no-restore -- --retry-demo-jobs
```

The updated worker skips those fixtures without crawling their fictional domains. Job history is retained. Edited fixture websites and other businesses remain eligible for normal audits.

Repair verified on 2026-12-09: the existing schema matched version 9; the missing row was restored; all five original jobs remained; the two scheduled demo audits completed successfully after requeue; the backend and agent restarted without the duplicate-table warning.
