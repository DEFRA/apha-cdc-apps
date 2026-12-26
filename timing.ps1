<#
.SYNOPSIS
    Reports how long a stored report regeneration run took, in total and per report, from its saved log.

.EXAMPLE
    dotnet run --project src/CDC.Web -- StoredReportRegeneration:Mode=Regenerate StoredReportRegeneration:ActingUserId=<user id> 2>&1 | Tee-Object regenerate.log
    .\timing.ps1 regenerate.log
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Log
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Log)) {
    throw "Log file '$Log' not found."
}

$Started = 9600
$Finished = 9601
# 9607 to regenerate (dry run), 9608 regenerated, 9609 store refused, 9610 failed.
$PerReport = 9607, 9608, 9609, 9610

$events = foreach ($line in Get-Content -LiteralPath $Log) {
    if (-not $line.StartsWith('{')) { continue }
    try { $entry = $line | ConvertFrom-Json } catch { continue }
    if ($entry.EventId.Id -in (@($Started, $Finished) + $PerReport)) { $entry }
}

$startEvent = $events | Where-Object { $_.EventId.Id -eq $Started } | Select-Object -First 1
if (-not $startEvent) {
    throw "No start event ($Started) in '$Log'. Was the run's output saved with 2>&1 | Tee-Object?"
}

$start = [datetimeoffset]$startEvent.'@t'
$finishEvent = $events | Where-Object { $_.EventId.Id -eq $Finished } | Select-Object -Last 1

# Each report's time is the gap since the previous event; the first is measured from the start.
$previous = $start
$reports = foreach ($entry in $events | Where-Object { $_.EventId.Id -in $PerReport }) {
    $at = [datetimeoffset]$entry.'@t'
    [pscustomobject]@{
        Event     = $entry.EventId.Id
        Report    = $entry.ReportName
        VersionId = $entry.ProfileVersionId
        Seconds   = [math]::Round(($at - $previous).TotalSeconds, 1)
    }
    $previous = $at
}

$reports | Format-Table -AutoSize

if ($reports) {
    $stats = $reports | Measure-Object Seconds -Average -Maximum -Sum
    "Reports: {0}  Average: {1:N1} s  Slowest: {2:N1} s" -f $stats.Count, $stats.Average, $stats.Maximum
    ''
    $reports | Group-Object Report | Sort-Object Name | ForEach-Object {
        "{0,-28} count {1,5}  average {2,6:N1} s" -f $_.Name, $_.Count, ($_.Group | Measure-Object Seconds -Average).Average
    }
    ''
}
else {
    'No reports were regenerated or listed.'
}

if ($finishEvent) {
    "Job total: {0:N1} min" -f (([datetimeoffset]$finishEvent.'@t') - $start).TotalMinutes
    $summary = [regex]::Replace($finishEvent.'@mt', '\{(\w+)\}', { param($m) $finishEvent.($m.Groups[1].Value) })
    "Summary:   $summary"
}
else {
    "No finish event ($Finished): the run stopped before it ended. Time so far: {0:N1} min" -f ($previous - $start).TotalMinutes
}
