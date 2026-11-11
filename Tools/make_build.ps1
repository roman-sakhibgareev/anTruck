# Windows player build + zip with version auto-bump.
#   powershell -ExecutionPolicy Bypass -File Tools\make_build.ps1            # patch +1, build, zip
#   ... -Bump minor | major | none      # which part to bump (none = rebuild same version, zip gets a date suffix)
#   ... -BuildScene                     # run Tools > Truck Prototype > Build Scene before the player build
# Editor OPEN on the project: the script drives it through the `unity` CLI (menu items + eval), nothing is closed.
# Editor CLOSED: it runs Unity in batchmode instead. On a failed build the version is restored.
param(
    [ValidateSet('patch', 'minor', 'major', 'none')][string]$Bump = 'patch',
    [switch]$BuildScene
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
Set-Location $project

$unityExe = "C:\Program Files\Unity\Hub\Editor\6000.6.1f1\Editor\Unity.exe"
# the editor, not the `unity` CLI helper (also named unity.exe)
$editorOpen = [bool](Get-Process -Name Unity -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*\Hub\Editor\*' })
Write-Host ("Mode: " + $(if ($editorOpen) { 'open editor (unity CLI)' } else { 'batchmode (editor is closed)' }))
if ($editorOpen -and -not (Get-Command unity -ErrorAction SilentlyContinue)) { throw 'The `unity` CLI is not on PATH.' }
if (-not $editorOpen -and -not (Test-Path $unityExe)) { throw "Unity not found: $unityExe" }

# --- version ---
$settings = Join-Path $project 'ProjectSettings\ProjectSettings.asset'
$utf8 = New-Object System.Text.UTF8Encoding($false)
$text = [IO.File]::ReadAllText($settings)
if ($text -notmatch 'bundleVersion: (\d+)\.(\d+)\.(\d+)') { throw 'bundleVersion not found in ProjectSettings.asset' }
$old = "$($Matches[1]).$($Matches[2]).$($Matches[3])"
$maj = [int]$Matches[1]; $min = [int]$Matches[2]; $pat = [int]$Matches[3]
switch ($Bump) {
    'patch' { $pat++ }
    'minor' { $min++; $pat = 0 }
    'major' { $maj++; $min = 0; $pat = 0 }
}
$new = "$maj.$min.$pat"
$zip = "Builds\anTruck_v$new.zip"
if ($Bump -eq 'none') { $zip = "Builds\anTruck_v${new}_$(Get-Date -Format 'yyyy-MM-dd_HHmm').zip" }
if (Test-Path $zip) { throw "$zip already exists (never ship two different zips under one version)." }

function Set-Version([string]$v) {
    if ($editorOpen) {
        # set it inside the editor so it does not overwrite a file edit with its in-memory copy
        $f = Join-Path $env:TEMP 'make_build_version.cs'
        [IO.File]::WriteAllText($f, "UnityEditor.PlayerSettings.bundleVersion = `"$v`"; UnityEditor.AssetDatabase.SaveAssets(); return UnityEditor.PlayerSettings.bundleVersion;", $utf8)
        unity command eval_file $f --project-path $project | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'eval_file (set version) failed' }
    } else {
        [IO.File]::WriteAllText($settings, ($text -replace 'bundleVersion: \d+\.\d+\.\d+', "bundleVersion: $v"), $utf8)
    }
}
function Restore-Version { if ($new -ne $old) { try { Set-Version $old; Write-Host "Version restored to $old" } catch { Write-Warning "Could not restore version $old : $_" } } }

New-Item -ItemType Directory -Force -Path Builds | Out-Null
$buildStart = (Get-Date).ToUniversalTime()
try {
    if ($new -ne $old) { Set-Version $new }
    Write-Host "Version $old -> $new"

    if ($editorOpen) {
        if ($BuildScene) {
            Write-Host 'Build Scene ...'
            unity command menu --path 'Tools/Truck Prototype/Build Scene' --timeout 900 --project-path $project | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Build Scene failed (see the editor console)' }
        }
        Write-Host 'Player build (a few minutes) ...'
        unity command menu --path 'Tools/Truck Prototype/Build Windows Player' --detach --project-path $project | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not start the build menu item' }
        $done = $null
        $deadline = (Get-Date).AddMinutes(30)
        while (-not $done -and (Get-Date) -lt $deadline) {
            Start-Sleep -Seconds 10
            $raw = unity command console --result-only --project-path $project | Out-String
            try { $entries = ($raw | ConvertFrom-Json).entries } catch { continue }
            $done = $entries | Where-Object { $_.message -match '^\[(PlayerBuild|BuildGame)\]' -and [datetime]::Parse($_.timestampUtc).ToUniversalTime() -ge $buildStart } | Select-Object -Last 1
        }
        if (-not $done) { throw 'Timed out waiting for [PlayerBuild] in the editor console' }
        if ($done.message -notmatch 'Succeeded') { throw "Player build failed: $($done.message)" }
        Write-Host $done.message
    } else {
        function Invoke-Unity([string]$method, [string]$log) {
            Write-Host "Unity: $method ..."
            return (Start-Process -FilePath $unityExe -ArgumentList @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$project`"", '-executeMethod', $method, '-logFile', "`"$log`"") -Wait -PassThru).ExitCode
        }
        if ($BuildScene) {
            $c = Invoke-Unity 'PrototypeSceneBuilder.Build' "$project\Builds\build_scene.log"
            if ($c -ne 0) { throw "Build Scene failed (exit $c), see Builds\build_scene.log" }
        }
        $c = Invoke-Unity 'PlayerBuild.Build' "$project\Builds\player_build.log"
        $result = Select-String -Path "$project\Builds\player_build.log" -Pattern '\[PlayerBuild\]' | Select-Object -Last 1
        if ($c -ne 0 -or -not $result -or $result.Line -notmatch 'Succeeded') { throw "Player build failed (exit $c), see Builds\player_build.log. $($result.Line)" }
        Write-Host $result.Line
    }
} catch {
    Restore-Version
    throw
}

# --- zip (tar: Compress-Archive writes backslash entries) ---
Push-Location Builds
try {
    & (Join-Path $env:SystemRoot 'System32\tar.exe') -a -cf "..\$zip" --exclude "*_DoNotShip" --exclude "*BackUpThisFolder*" --exclude SessionLogs anTruck
    if ($LASTEXITCODE -ne 0) { throw 'tar failed' }
} finally { Pop-Location }
$mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Zip: $zip ($mb MB)"

# --- log ---
$line = "`n**v$new ($(Get-Date -Format 'yyyy-MM-dd')):** ``make_build.ps1`` build, ``$zip`` ($mb MB). Not smoke-tested. Built from the working tree."
Add-Content -Path "$project\Docs\Design\BUILD.md" -Value $line -Encoding UTF8
Write-Host "Logged in Docs\Design\BUILD.md. Remember to commit the version bump."
