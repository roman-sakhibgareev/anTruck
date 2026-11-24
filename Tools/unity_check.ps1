# Read-only Unity health report. Does not compile, enter Play Mode, or clear logs.
[CmdletBinding()]
param(
    [switch]$Json,
    [ValidateRange(1, 10)][int]$MaxErrors = 3,
    [long]$Since = -1,
    [string]$SinceSession
)

$ErrorActionPreference = 'Stop'
$projectPath = Split-Path -Parent $PSScriptRoot

function Invoke-UnityCheckCommand([string]$Name, [string[]]$Parameters = @()) {
    $cliArgs = @('command', $Name) + $Parameters + @('--project-path', $projectPath, '--timeout', '15', '--json')
    $raw = & unity @cliArgs
    $commandExit = $LASTEXITCODE
    try { $envelope = ($raw -join "`n") | ConvertFrom-Json }
    catch { throw "Unity $Name returned invalid JSON (exit $commandExit)." }
    if ($commandExit -ne 0 -or -not $envelope.success) {
        $detail = ($envelope.errors | Select-Object -First 1 | ForEach-Object { "$($_.code): $($_.message)" }) -join ''
        throw "Unity $Name failed (exit $commandExit). $detail"
    }
    $result = $envelope.data.result
    if ($result -is [string]) { $result = $result | ConvertFrom-Json }
    if ($null -eq $result) { throw "Unity $Name returned no result." }
    return $result
}

try {
    if (-not (Get-Command unity -ErrorAction SilentlyContinue)) { throw 'Unity CLI is not on PATH.' }
    if ($SinceSession -and $Since -lt 0) { throw '-SinceSession requires a non-negative -Since cursor.' }

    $editor = Invoke-UnityCheckCommand 'editor_status'
    if ([IO.Path]::GetFullPath($editor.projectPath).TrimEnd('\', '/') -ne [IO.Path]::GetFullPath($projectPath).TrimEnd('\', '/')) {
        throw 'Unity answered for a different project.'
    }
    $compile = Invoke-UnityCheckCommand 'recompile_status'
    $consoleArgs = @('--level', 'error', '--tail', '100', '--since', "$Since")
    if ($SinceSession) { $consoleArgs += @('--since_session', $SinceSession) }
    $console = Invoke-UnityCheckCommand 'console' $consoleArgs

    # Older errors can survive successful compiles. Keep console history separate from compile status.
    $compileFailed = [bool]($compile.failed -or $compile.compilationFailed -or $console.groundTruth.compilationFailed)
    $busy = [bool]($editor.compiling -or $editor.domainReloadInProgress -or $console.groundTruth.compiling)
    $entries = @($console.entries | Where-Object { $null -ne $_ })
    $messages = @($entries | Group-Object message | Sort-Object { $_.Group[-1].seq } -Descending |
        Select-Object -First $MaxErrors | ForEach-Object {
            $message = ($_.Name -replace '\s+', ' ').Trim()
            if ($message.Length -gt 300) { $message = $message.Substring(0, 297) + '...' }
            [ordered]@{ message = $message; occurrencesInSample = $_.Count; lastSeenUtc = $_.Group[-1].timestampUtc }
        })

    $state = 'ok'
    if ($busy) { $state = 'busy' }
    if ($compileFailed -or $entries.Count -gt 0) { $state = 'attention' }
    $report = [ordered]@{
        state = $state
        editor = $editor.status
        playMode = $editor.playMode
        compiling = $busy
        lastCompile = $compile.status
        compilationFailed = $compileFailed
        consoleScope = $(if ($Since -ge 0) { 'since cursor' } else { 'retained history; may include old errors' })
        editorConsoleErrors = $console.groundTruth.consoleErrors
        sampledErrors = $entries.Count
        sampleLimit = 100
        cursorReset = [bool]$console.reset
        entriesDropped = [bool]$console.dropped
        cursor = $console.cursor
        session = $console.session
        errors = $messages
    }

    if ($Json) { $report | ConvertTo-Json -Depth 5 -Compress }
    else {
        Write-Output ("Unity: {0} | editor {1} | Play Mode {2}" -f $state, $editor.status, $editor.playMode)
        Write-Output ("Compile: last {0} | failed {1} | busy {2}" -f $compile.status, $compileFailed, $busy)
        Write-Output ("Console: {0} | sampled errors {1}/100 | Editor errors {2}" -f $report.consoleScope, $entries.Count, $report.editorConsoleErrors)
        foreach ($message in $messages) { Write-Output ("- [{0}; sample x{1}] {2}" -f $message.lastSeenUtc, $message.occurrencesInSample, $message.message) }
        if ($report.cursorReset -or $report.entriesDropped) { Write-Output 'Console coverage incomplete: cursor reset or older entries dropped; inspect targeted logs.' }
        Write-Output ("Cursor: {0} | Session: {1}" -f $report.cursor, $report.session)
    }
    if ($state -eq 'attention') { exit 1 }
    if ($busy) { exit 2 }
    exit 0
}
catch {
    $message = ($_.Exception.Message -replace '\s+', ' ').Trim()
    if ($message.Length -gt 600) { $message = $message.Substring(0, 597) + '...' }
    if ($Json) { [ordered]@{ state = 'unavailable'; message = $message } | ConvertTo-Json -Compress }
    else { Write-Output "Unity: unavailable | $message" }
    exit 2
}
