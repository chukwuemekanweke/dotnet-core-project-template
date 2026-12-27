[CmdletBinding()]
param(
    [ValidateSet("Verify", "Unit", "Integration", "All", "Project")]
    [string]$Mode = "Verify",
    [string]$Project,
    [string]$Filter,
    [ValidateNotNullOrEmpty()][string]$Configuration = "Debug",
    [ValidateRange(1, 64)][int]$BuildWorkers = 2,
    [switch]$NoBuild,
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$originalLocation = Get-Location
$executionLock = $null
$results = [System.Collections.Generic.List[object]]::new()

function Invoke-NativeCommand {
    param(
        [Parameter(Mandatory = $true)][string]$Command,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$FailureDescription
    )

    Write-Host "> $Command $($Arguments -join ' ')" -ForegroundColor DarkGray
    if ($DryRun) { return }

    $global:LASTEXITCODE = 0
    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FailureDescription (exit code $LASTEXITCODE)."
    }
}

function Open-ExclusiveLock {
    param([Parameter(Mandatory = $true)][string]$Path)

    try {
        return [System.IO.File]::Open(
            $Path,
            [System.IO.FileMode]::OpenOrCreate,
            [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None)
    }
    catch [System.IO.IOException] {
        throw "Another local test runner is already executing for this checkout. Wait for it to finish before retrying."
    }
}

function Get-TestProjects {
    param(
        [Parameter(Mandatory = $true)][string]$SolutionPath,
        [Parameter(Mandatory = $true)][string]$RepositoryRoot
    )

    [xml]$solution = Get-Content -LiteralPath $SolutionPath -Raw
    $projects = @(
        $solution.SelectNodes("//Project") | ForEach-Object {
            $relativePath = $_.GetAttribute("Path")
            if ($relativePath -notmatch '(?i)(UnitTests|IntegrationTests)\.csproj$') { return }

            $name = [System.IO.Path]::GetFileNameWithoutExtension($relativePath)
            $kind = if ($name.EndsWith(".UnitTests", [System.StringComparison]::OrdinalIgnoreCase)) {
                "Unit"
            }
            elseif ($name.EndsWith(".IntegrationTests", [System.StringComparison]::OrdinalIgnoreCase)) {
                "Integration"
            }
            else { return }

            $suffix = ".$($kind)Tests"
            $withoutKind = $name.Substring(0, $name.Length - $suffix.Length)
            $shortName = $withoutKind.Substring($withoutKind.LastIndexOf('.') + 1)
            [pscustomobject]@{
                Name = $name
                Alias = "$shortName$suffix"
                ShortName = $shortName
                Kind = $kind
                SortOrder = if ($kind -eq "Unit") { 0 } else { 1 }
                Path = [System.IO.Path]::GetFullPath((Join-Path $RepositoryRoot $relativePath))
            }
        }
    )

    if ($projects.Count -eq 0) {
        throw "No test projects were found in $SolutionPath. Restore the solution and confirm its test projects follow the *.UnitTests or *.IntegrationTests naming convention."
    }

    return @($projects | Sort-Object SortOrder, Name)
}

function Resolve-ProjectSelection {
    param(
        [Parameter(Mandatory = $true)][object[]]$Projects,
        [Parameter(Mandatory = $true)][string]$RequestedProject
    )

    if ([string]::IsNullOrWhiteSpace($RequestedProject)) {
        throw "-Project is required when -Mode Project is used."
    }

    $requested = $RequestedProject.Trim()
    $exact = @($Projects | Where-Object { $_.Name -ieq $requested -or $_.Alias -ieq $requested })
    if ($exact.Count -eq 1) { return $exact }

    $shortMatches = @($Projects | Where-Object { $_.ShortName -ieq $requested })
    if ($shortMatches.Count -eq 1) { return $shortMatches }
    if ($shortMatches.Count -gt 1) {
        $integrationMatch = @($shortMatches | Where-Object { $_.Kind -eq "Integration" })
        if ($integrationMatch.Count -eq 1) { return $integrationMatch }
    }

    $validNames = ($Projects | ForEach-Object { "$($_.Alias) (or $($_.Name))" } | Sort-Object -Unique) -join ", "
    throw "Unknown or ambiguous test project '$RequestedProject'. Valid options: $validNames."
}

try {
    $repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
    Set-Location -LiteralPath $repositoryRoot

    if ($Mode -ne "Project" -and -not [string]::IsNullOrWhiteSpace($Project)) {
        throw "-Project can only be used with -Mode Project."
    }
    if ($Mode -eq "Verify" -and ($NoBuild -or -not [string]::IsNullOrWhiteSpace($Filter))) {
        throw "Verify always formats, builds, and runs the complete unfiltered test suite; it does not accept -NoBuild or -Filter."
    }

    $solutionPaths = @(Get-ChildItem -LiteralPath $repositoryRoot -Filter "*.slnx" -File)
    if ($solutionPaths.Count -ne 1) {
        throw "Expected exactly one .slnx file at the repository root; found $($solutionPaths.Count)."
    }

    $solutionPath = $solutionPaths[0].FullName
    $allProjects = @(Get-TestProjects -SolutionPath $solutionPath -RepositoryRoot $repositoryRoot)
    $selectedProjects = @(switch ($Mode) {
        "Unit" { $allProjects | Where-Object { $_.Kind -eq "Unit" } }
        "Integration" { $allProjects | Where-Object { $_.Kind -eq "Integration" } }
        "All" { $allProjects }
        "Project" { Resolve-ProjectSelection -Projects $allProjects -RequestedProject $Project }
        "Verify" { $allProjects }
    })
    if ($selectedProjects.Count -eq 0) { throw "Mode '$Mode' selected no test projects." }

    if ($DryRun) {
        Write-Host "DRY RUN - no commands will be executed." -ForegroundColor Yellow
    }
    else {
        $stateDirectory = Join-Path $repositoryRoot ".test-local"
        [System.IO.Directory]::CreateDirectory($stateDirectory) | Out-Null
        $executionLock = Open-ExclusiveLock -Path (Join-Path $stateDirectory "execution.lock")
    }

    Write-Host "Selected projects:"
    $selectedProjects | ForEach-Object { Write-Host "- $($_.Alias)" }
    Write-Host "Planned commands:"

    if ($Mode -eq "Verify") {
        Invoke-NativeCommand -Command "dotnet" -Arguments @("format", $solutionPath, "style", "--no-restore", "--verify-no-changes", "--diagnostics", "IDE0005") -FailureDescription "Formatting verification failed"
        Invoke-NativeCommand -Command "dotnet" -Arguments @("build", $solutionPath, "--no-restore", "-c", $Configuration, "-m:$BuildWorkers") -FailureDescription "Solution build failed"
    }

    foreach ($testProject in $selectedProjects) {
        $testArguments = @("test", $testProject.Path, "--no-restore", "-c", $Configuration)
        if ($Mode -eq "Verify" -or $NoBuild) {
            $testArguments += "--no-build"
        }
        else {
            $testArguments += "-m:$BuildWorkers"
        }
        if (-not [string]::IsNullOrWhiteSpace($Filter)) { $testArguments += @("--filter", $Filter) }

        try {
            Invoke-NativeCommand -Command "dotnet" -Arguments $testArguments -FailureDescription "Tests failed for $($testProject.Name)"
            if (-not $DryRun) {
                $results.Add([pscustomobject]@{ Project = $testProject.Alias; Result = "Passed" })
            }
        }
        catch {
            $results.Add([pscustomobject]@{ Project = $testProject.Alias; Result = "Failed" })
            throw
        }
    }

    if ($DryRun) {
        Write-Host "Dry run completed. No tests were executed." -ForegroundColor Yellow
    }
    else {
        Write-Host "Local test summary:" -ForegroundColor Cyan
        $results | Format-Table -AutoSize
        Write-Host "Completed $($results.Count) project(s) successfully."
    }
}
catch {
    if ($results.Count -gt 0) {
        Write-Host "Local test summary:" -ForegroundColor Cyan
        $results | Format-Table -AutoSize
    }
    throw
}
finally {
    if ($executionLock) { $executionLock.Dispose() }
    Set-Location -LiteralPath $originalLocation
}
