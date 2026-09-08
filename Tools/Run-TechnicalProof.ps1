param([ValidateSet('offline','lan')][string]$Mode = 'lan', [ValidateSet('technical','stabilization','airlock-disconnect','expedition')][string]$Suite = 'technical', [switch]$Rendered)
$ErrorActionPreference = 'Stop'
$projectDirectory = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$playerExecutable = Join-Path $projectDirectory 'Builds\TechnicalDive\TechnicalDive.exe'
$proofDirectory = Join-Path $projectDirectory ('Logs\TechnicalDive\' + $Suite + $(if ($Rendered) { '-rendered' } else { '' }))
if (-not (Test-Path -LiteralPath $playerExecutable)) { throw 'Build the player first: Unity menu Submarine > Build Windows technical player.' }
New-Item -ItemType Directory -Path $proofDirectory -Force | Out-Null
$roles = if ($Mode -eq 'lan') { @('host', 'client') } else { @('offline') }
$proofProcesses = @()
try {
    foreach ($role in $roles) {
        $reportPath = Join-Path $proofDirectory ($role + '-player.txt')
        $logPath = Join-Path $proofDirectory ($role + '-player.log')
        [System.IO.File]::WriteAllText($reportPath, 'STARTING')
        $arguments = @('-batchmode', '-proofRole', $role, '-proofSuite', $Suite, '-proofReport', ('"' + $reportPath + '"'), '-logFile', ('"' + $logPath + '"'))
        if (-not $Rendered) { $arguments += '-nographics' }
        else { $arguments += @('-screen-width', '640', '-screen-height', '360', '-windowed') }
        $proofProcesses += Start-Process -FilePath $playerExecutable -ArgumentList $arguments -WorkingDirectory $projectDirectory -WindowStyle Hidden -PassThru
    }
    $deadline = [DateTime]::UtcNow.AddSeconds(330)
    foreach ($proofProcess in $proofProcesses) {
        while (-not $proofProcess.HasExited) {
            if ([DateTime]::UtcNow -gt $deadline) { throw 'Technical proof timed out. Inspect Logs/TechnicalDive.' }
            Start-Sleep -Milliseconds 500
            $proofProcess.Refresh()
        }
    }
    foreach ($role in $roles) {
        $report = [System.IO.File]::ReadAllText((Join-Path $proofDirectory ($role + '-player.txt')))
        Write-Output $report
        if (-not $report.StartsWith("PASS`n")) { throw ('Proof failed: ' + $role) }
    }
} finally {
    foreach ($proofProcess in $proofProcesses) {
        if (-not $proofProcess.HasExited) { Stop-Process -Id $proofProcess.Id }
    }
}
