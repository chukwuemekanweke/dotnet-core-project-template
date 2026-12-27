[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw $Message }
}

function Invoke-Runner {
    param(
        [string[]]$Arguments,
        [switch]$ExpectFailure
    )

    $global:LASTEXITCODE = 0
    $failed = $false
    try {
        $output = @(& (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File $script:Runner @Arguments 2>&1 | Out-String)
        $failed = $LASTEXITCODE -ne 0
    }
    catch {
        $failed = $true
        $output = @($_ | Out-String)
    }
    if ($ExpectFailure -and -not $failed) { throw "Expected runner failure for: $($Arguments -join ' ')" }
    if (-not $ExpectFailure -and $failed) { throw "Runner failed for '$($Arguments -join ' ')': $output" }
    return $output -join ""
}

function Read-Commands {
    if (-not (Test-Path -LiteralPath $script:CommandLog)) { return @() }
    return @(Get-Content -LiteralPath $script:CommandLog)
}

function Clear-Commands {
    if (Test-Path -LiteralPath $script:CommandLog) {
        Remove-Item -LiteralPath $script:CommandLog -Force
    }
}

$temporaryRoot = Join-Path ([System.IO.Path]::GetTempPath()) "backend-template-runner-$([Guid]::NewGuid().ToString("N"))"
$sourceRunner = Join-Path $PSScriptRoot "test-local.ps1"
$originalPath = $env:PATH
$process = $null
$waitFile = $null

try {
    $scriptsDirectory = Join-Path $temporaryRoot "scripts"
    $binDirectory = Join-Path $temporaryRoot "bin"
    New-Item -ItemType Directory -Path $scriptsDirectory, $binDirectory -Force | Out-Null
    $script:Runner = Join-Path $scriptsDirectory "test-local.ps1"
    Copy-Item -LiteralPath $sourceRunner -Destination $script:Runner

    $projectPaths = @(
        "tests/unit/CN.Acme.Billing.Application.UnitTests/CN.Acme.Billing.Application.UnitTests.csproj",
        "tests/unit/CN.Acme.Billing.WebAPI.UnitTests/CN.Acme.Billing.WebAPI.UnitTests.csproj",
        "tests/integration/CN.Acme.Billing.WebAPI.IntegrationTests/CN.Acme.Billing.WebAPI.IntegrationTests.csproj",
        "tests/integration/CN.Acme.Billing.Consumer.IntegrationTests/CN.Acme.Billing.Consumer.IntegrationTests.csproj",
        "tests/integration/CN.Acme.Billing.Jobs.IntegrationTests/CN.Acme.Billing.Jobs.IntegrationTests.csproj",
        "tests/integration/CN.Acme.Billing.DatabaseMigrator.IntegrationTests/CN.Acme.Billing.DatabaseMigrator.IntegrationTests.csproj",
        "tests/integration/CN.Acme.Billing.Observability.IntegrationTests/CN.Acme.Billing.Observability.IntegrationTests.csproj"
    )
    foreach ($projectPath in $projectPaths) {
        $fullPath = Join-Path $temporaryRoot $projectPath
        New-Item -ItemType Directory -Path (Split-Path -Parent $fullPath) -Force | Out-Null
        Set-Content -LiteralPath $fullPath -Value '<Project Sdk="Microsoft.NET.Sdk" />'
    }

    $solutionProjects = $projectPaths | ForEach-Object { "  <Project Path=`"$($_ -replace '/', '\')`" />" }
    Set-Content -LiteralPath (Join-Path $temporaryRoot "CN.Acme.Billing.slnx") -Value @(
        "<Solution>", $solutionProjects, "</Solution>"
    )

    $script:CommandLog = Join-Path $temporaryRoot "commands.log"
    $dotnetStub = Join-Path $binDirectory "dotnet.cmd"
    Set-Content -LiteralPath $dotnetStub -Value @'
@echo off
echo %*>>"%TEST_LOCAL_COMMAND_LOG%"
if "%TEST_LOCAL_FAIL%"=="1" exit /b 17
if not "%TEST_LOCAL_WAIT_FILE%"=="" powershell.exe -NoProfile -Command "while (Test-Path -LiteralPath $env:TEST_LOCAL_WAIT_FILE) { Start-Sleep -Milliseconds 50 }"
exit /b 0
'@

    $env:PATH = "$binDirectory$([System.IO.Path]::PathSeparator)$originalPath"
    $env:TEST_LOCAL_COMMAND_LOG = $script:CommandLog

    $dryRunOutput = Invoke-Runner -Arguments @("-Mode", "Verify", "-DryRun")
    Assert-True ($dryRunOutput -match "No tests were executed") "DryRun did not identify simulated execution."
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $temporaryRoot ".test-local"))) "DryRun created persistent runner state."
    Assert-True (@(Read-Commands).Count -eq 0) "DryRun executed a native command."

    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "Verify", "-BuildWorkers", "3") | Out-Null
    $commands = @(Read-Commands)
    Assert-True ($commands.Count -eq 9) "Verify must run format, one build, and seven test projects."
    Assert-True ($commands[0] -match '^format ') "Verify did not start with formatting."
    Assert-True ($commands[1] -match '^build .* -m:3$') "Verify did not apply the configured build worker limit."
    Assert-True ((@($commands | Where-Object { $_ -match '^test ' })).Count -eq 7) "Verify did not run every test project."
    Assert-True ((@($commands | Where-Object { $_ -match '^test .*--no-build' })).Count -eq 7) "Verify tests did not reuse the solution build."

    foreach ($modeExpectation in @(@("Unit", 2), @("Integration", 5), @("All", 7))) {
        Clear-Commands
        Invoke-Runner -Arguments @("-Mode", $modeExpectation[0]) | Out-Null
        Assert-True (@(Read-Commands).Count -eq $modeExpectation[1]) "$($modeExpectation[0]) selected the wrong project count."
    }

    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "WebAPI.IntegrationTests", "-Filter", "FullyQualifiedName~Scenario", "-BuildWorkers", "4") | Out-Null
    $commands = @(Read-Commands)
    Assert-True ($commands.Count -eq 1 -and $commands[0] -match 'WebAPI\.IntegrationTests.*-m:4.*--filter FullyQualifiedName~Scenario') "Project selection, filter, or BuildWorkers propagation failed."

    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "Consumer", "-NoBuild") | Out-Null
    $commands = @(Read-Commands)
    Assert-True ($commands.Count -eq 1 -and $commands[0] -match 'Consumer\.IntegrationTests.*--no-build' -and $commands[0] -notmatch '-m:') "Short alias or NoBuild behavior failed."

    $invalidOutput = Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "Unknown") -ExpectFailure
    Assert-True ($invalidOutput -match "Valid options") "Invalid project output did not list valid options."
    Invoke-Runner -Arguments @("-Mode", "Reset") -ExpectFailure | Out-Null
    Invoke-Runner -Arguments @("-ReuseContainers") -ExpectFailure | Out-Null

    New-Item -ItemType Directory -Path (Join-Path $temporaryRoot ".test-local") -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $temporaryRoot ".test-local/execution.lock") -Value "unlocked"
    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "Application") | Out-Null
    Assert-True (@(Read-Commands).Count -eq 1) "An unlocked lock file prevented execution."

    $env:TEST_LOCAL_FAIL = "1"
    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "All") -ExpectFailure | Out-Null
    $env:TEST_LOCAL_FAIL = $null
    Clear-Commands
    Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "Application") | Out-Null
    Assert-True (@(Read-Commands).Count -eq 1) "A failed execution did not release the lock."

    $waitFile = Join-Path $temporaryRoot "hold-runner"
    Set-Content -LiteralPath $waitFile -Value "hold"
    $env:TEST_LOCAL_WAIT_FILE = $waitFile
    $process = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$script:Runner`"", "-Mode", "Project", "-Project", "Application"
    ) -WindowStyle Hidden -PassThru
    $lockPath = Join-Path $temporaryRoot ".test-local/execution.lock"
    $deadline = [DateTime]::UtcNow.AddSeconds(10)
    do {
        try {
            $probe = [System.IO.File]::Open($lockPath, "Open", "ReadWrite", "None")
            $probe.Dispose()
            $locked = $false
        }
        catch [System.IO.IOException] {
            $locked = Test-Path -LiteralPath $lockPath
        }
        if (-not $locked) { Start-Sleep -Milliseconds 50 }
    } while (-not $locked -and [DateTime]::UtcNow -lt $deadline)
    Assert-True $locked "The first runner did not acquire the checkout lock."
    $secondOutput = Invoke-Runner -Arguments @("-Mode", "Project", "-Project", "Application") -ExpectFailure
    Assert-True ($secondOutput -match "already executing") "A concurrent invocation did not fail with the lock message."
    Remove-Item -LiteralPath $waitFile -Force
    $process.WaitForExit(10000) | Out-Null
    Assert-True ($process.ExitCode -eq 0) "The lock-holding runner did not finish successfully."
    $env:TEST_LOCAL_WAIT_FILE = $null

    Write-Host "Local runner regression tests passed." -ForegroundColor Green
}
finally {
    $env:TEST_LOCAL_FAIL = $null
    $env:TEST_LOCAL_WAIT_FILE = $null
    $env:PATH = $originalPath
    if ($waitFile -and (Test-Path -LiteralPath $waitFile)) {
        Remove-Item -LiteralPath $waitFile -Force
    }
    if ($process -and -not $process.HasExited) {
        $process.Kill($true)
        $process.WaitForExit()
    }
    if (Test-Path -LiteralPath $temporaryRoot) {
        Remove-Item -LiteralPath $temporaryRoot -Recurse -Force
    }
}
