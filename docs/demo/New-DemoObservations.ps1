#Requires -Version 7.5

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ShowDate,

    [Parameter(Mandatory)]
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
$culture = [Globalization.CultureInfo]::InvariantCulture
$showDay = [DateTime]::ParseExact($ShowDate, 'yyyy-MM-dd', $culture)
$sourcePath = Join-Path $PSScriptRoot 'observations-2026-12-05.json'
$journal = Get-Content -Raw -Encoding utf8 -LiteralPath $sourcePath | ConvertFrom-Json -AsHashtable -DateKind String

$observedTimes = foreach ($observation in $journal.observations) {
    [DateTimeOffset]::ParseExact($observation.observedAt, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", $culture)
}
$latest = $observedTimes | Sort-Object -Property Date -Descending | Select-Object -First 1
$baseDay = $latest.Date.AddDays(1)
$daysToShift = ($showDay - $baseDay).Days

for ($index = 0; $index -lt $journal.observations.Count; $index++) {
    $journal.observations[$index].observedAt = $observedTimes[$index].AddDays($daysToShift).ToString('O', $culture)
}

$journal | ConvertTo-Json -Depth 8 | Out-File -LiteralPath $OutputPath -Encoding utf8 -NoClobber
(Get-Item -LiteralPath $OutputPath).FullName
