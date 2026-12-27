[CmdletBinding()]
param(
    [ValidateSet("Verify", "Unit", "Integration", "All", "Project", "Reset")]
    [string]$Mode = "Verify",
    [string]$Project,
    [string]$Filter,
    [ValidateNotNullOrEmpty()][string]$Configuration = "Debug",
    [ValidateRange(1, 64)][int]$BuildWorkers = 2,
    [switch]$ReuseContainers,
    [switch]$NoBuild,
    [switch]$DryRun
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$reuseEnabledVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_REUSE"
$reuseScopeVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_SCOPE"
$reuseSessionVariable = "BACKEND_TEMPLATE_TESTCONTAINERS_SESSION"
$managedEnvironmentVariables = @($reuseEnabledVariable, $reuseScopeVariable, $reuseSessionVariable)
$originalEnvironment = @{}
$originalLocation = Get-Location
$fullSuiteLock = $null
$reuseLock = $null
$reuseSessionStarted = $false
$reuseSessionSucceeded = $false
$statePath = $null
$scope = $null
$selectedProjects = @()
$session = $null
$results = [System.Collections.Generic.List[object]]::new()

function Invoke-NativeCommand {
    param(
        [Parameter(Mandatory = $true)][string]$Command,
        [Parameter(Mandatory = $true)][string[]]$Arguments,
        [Parameter(Mandatory = $true)][string]$FailureDescription
    )

    Write-Host "> $Command $($Arguments -join ' ')" -ForegroundColor DarkGray
    if ($DryRun) { return }

    & $Command @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "$FailureDescription (exit code $LASTEXITCODE)."
    }
}

function Open-ExclusiveLock {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][string]$Description
    )

    try {
        return [System.IO.File]::Open(
            $Path,
            [System.IO.FileMode]::OpenOrCreate,
            [System.IO.FileAccess]::ReadWrite,
            [System.IO.FileShare]::None)
    }
    catch [System.IO.IOException] {
        throw "Another $Description is already running for this checkout."
    }
}

function Get-CheckoutScope {
    param(
        [Parameter(Mandatory = $true)][string]$RepositoryRoot,
        [Parameter(Mandatory = $true)][string]$SolutionName
    )

    $scopeInput = "$([System.IO.Path]::GetFullPath($RepositoryRoot))|$SolutionName"
    if ($env:OS -eq "Windows_NT") {
        $scopeInput = $scopeInput.ToLowerInvariant()
    }

    $sha256 = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($scopeInput)
        $hash = $sha256.ComputeHash($bytes)
        return ([System.BitConverter]::ToString($hash).Replace("-", "").ToLowerInvariant()).Substring(0, 24)
    }
    finally {
        $sha256.Dispose()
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

            $shortName = $name -replace '^.+\.([^.]+)\.(UnitTests|IntegrationTests)$', '$1'
            [pscustomobject]@{
                Name = $name
                ShortName = $shortName
                Kind = $kind
                SortOrder = if ($kind -eq "Unit") { 0 } else { 1 }
                Path = [System.IO.Path]::GetFullPath((Join-Path $RepositoryRoot $relativePath))
            }
        }
    )

    if ($projects.Count -eq 0) {
        throw "No test projects were found in $SolutionPath."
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
    $exact = @($Projects | Where-Object {
        $_.Name -ieq $requested -or
        ($_.Name -replace '^.+?\.', '') -ieq $requested
    })
    if ($exact.Count -eq 1) { return $exact }

    $shortMatches = @($Projects | Where-Object { $_.ShortName -ieq $requested })
    if ($shortMatches.Count -eq 1) { return $shortMatches }
    if ($shortMatches.Count -gt 1) {
        $integrationMatch = @($shortMatches | Where-Object { $_.Kind -eq "Integration" })
        if ($integrationMatch.Count -eq 1) { return $integrationMatch }
    }

    $validNames = ($Projects | ForEach-Object { "$($_.ShortName).$($_.Kind)Tests" } | Sort-Object -Unique) -join ", "
    throw "Unknown or ambiguous test project '$RequestedProject'. Valid names: $validNames."
}

function Set-ReuseState {
    param(
        [Parameter(Mandatory = $true)][string]$StatePath,
        [Parameter(Mandatory = $true)][string]$Status,
        [Parameter(Mandatory = $true)][string]$Scope,
        [Parameter(Mandatory = $true)][string[]]$Projects,
        [Parameter(Mandatory = $true)][string]$Session
    )

    [ordered]@{
        status = $Status
        scope = $Scope
        session = $Session
        projects = $Projects
        updatedAtUtc = [DateTime]::UtcNow.ToString("O")
    } | ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $StatePath -Encoding UTF8
}

function Assert-ReuseStateIsClean {
    param([Parameter(Mandatory = $true)][string]$StatePath)

    if (-not (Test-Path -LiteralPath $StatePath)) { return }
    try {
        $state = Get-Content -LiteralPath $StatePath -Raw | ConvertFrom-Json
    }
    catch {
        throw "Reusable test state is unreadable. Run '.\scripts\test-local.ps1 -Mode Reset' before enabling reuse again."
    }

    if ($state.status -ne "clean") {
        throw "Reusable test infrastructure may be dirty after a failed or interrupted run. Run '.\scripts\test-local.ps1 -Mode Reset' before enabling reuse again."
    }
}

function Remove-ReusableContainers {
    param([Parameter(Mandatory = $true)][string]$Scope)

    if (-not (Get-Command docker -ErrorAction SilentlyContinue)) {
        throw "Docker is required to reset reusable test infrastructure."
    }

    $ids = @(& docker ps -aq --filter "label=com.backend-template.test-reuse=true" --filter "label=com.backend-template.test-reuse.scope=$Scope")
    if ($LASTEXITCODE -ne 0) {
        throw "Unable to discover reusable test containers (exit code $LASTEXITCODE)."
    }

    $ids = @($ids | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($ids.Count -eq 0) {
        Write-Host "No reusable test containers belong to this checkout."
        return
    }

    foreach ($id in $ids) {
        $labels = & docker inspect --format '{{ index .Config.Labels "com.backend-template.test-reuse" }}|{{ index .Config.Labels "com.backend-template.test-reuse.scope" }}' $id
        if ($LASTEXITCODE -ne 0 -or $labels -ne "true|$Scope") {
            throw "Container ownership verification failed for '$id'; no resources were removed."
        }
    }

    Invoke-NativeCommand -Command "docker" -Arguments (@("rm", "-f", "-v") + $ids) -FailureDescription "Reusable container reset failed"
    Write-Host "Removed $($ids.Count) reusable test container(s) owned by this checkout."
}

foreach ($name in $managedEnvironmentVariables) {
    $originalEnvironment[$name] = [System.Environment]::GetEnvironmentVariable($name, "Process")
}

try {
    $repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
    Set-Location -LiteralPath $repositoryRoot

    $solutionPaths = @(Get-ChildItem -LiteralPath $repositoryRoot -Filter "*.slnx" -File)
    if ($solutionPaths.Count -ne 1) {
        throw "Expected exactly one .slnx file at the repository root; found $($solutionPaths.Count)."
    }

    $solutionPath = $solutionPaths[0].FullName
    $stateDirectory = Join-Path $repositoryRoot ".test-local"
    [System.IO.Directory]::CreateDirectory($stateDirectory) | Out-Null
    $statePath = Join-Path $stateDirectory "reuse-state.json"
    $reuseLockPath = Join-Path $stateDirectory "reuse.lock"
    $fullSuiteLockPath = Join-Path $stateDirectory "full-suite.lock"
    $scope = Get-CheckoutScope -RepositoryRoot $repositoryRoot -SolutionName $solutionPaths[0].Name

    if ($Mode -eq "Reset") {
        if ($ReuseContainers -or $NoBuild -or -not [string]::IsNullOrWhiteSpace($Project) -or -not [string]::IsNullOrWhiteSpace($Filter)) {
            throw "Reset does not accept project, filter, build, or reuse options."
        }

        $reuseLock = Open-ExclusiveLock -Path $reuseLockPath -Description "reuse-enabled test or reset operation"
        Remove-ReusableContainers -Scope $scope
        if (-not $DryRun -and (Test-Path -LiteralPath $statePath)) {
            Remove-Item -LiteralPath $statePath -Force
        }
        Write-Host "Reusable test state reset completed."
        return
    }

    if ($Mode -ne "Project" -and -not [string]::IsNullOrWhiteSpace($Project)) {
        throw "-Project can only be used with -Mode Project."
    }
    if ($Mode -eq "Verify" -and ($NoBuild -or $ReuseContainers -or -not [string]::IsNullOrWhiteSpace($Filter))) {
        throw "Verify always formats, builds, and runs the unfiltered fresh-container suite."
    }

    $allProjects = @(Get-TestProjects -SolutionPath $solutionPath -RepositoryRoot $repositoryRoot)
    switch ($Mode) {
        "Unit" { $selectedProjects = @($allProjects | Where-Object { $_.Kind -eq "Unit" }) }
        "Integration" { $selectedProjects = @($allProjects | Where-Object { $_.Kind -eq "Integration" }) }
        "All" { $selectedProjects = $allProjects }
        "Project" { $selectedProjects = @(Resolve-ProjectSelection -Projects $allProjects -RequestedProject $Project) }
        "Verify" { $selectedProjects = $allProjects }
    }
    if ($selectedProjects.Count -eq 0) { throw "Mode '$Mode' selected no test projects." }

    if ($Mode -in @("Verify", "All", "Integration")) {
        $fullSuiteLock = Open-ExclusiveLock -Path $fullSuiteLockPath -Description "full-suite local test run"
    }

    if ($ReuseContainers) {
        $ineligible = @($selectedProjects | Where-Object {
            $_.Kind -ne "Integration" -or $_.ShortName -notin @("WebAPI", "Consumer", "Jobs")
        })
        if ($Mode -eq "Project" -and $ineligible.Count -gt 0) {
            throw "Container reuse is supported only by the WebAPI, Consumer, and Jobs integration projects."
        }
        if (-not [string]::IsNullOrWhiteSpace($env:CI)) {
            throw "Reusable Testcontainers are local-only and cannot be enabled when CI is set."
        }

        $reuseLock = Open-ExclusiveLock -Path $reuseLockPath -Description "reuse-enabled test or reset operation"
        Assert-ReuseStateIsClean -StatePath $statePath
        $session = [Guid]::NewGuid().ToString("N")
        Set-ReuseState -StatePath $statePath -Status "active" -Scope $scope -Projects @($selectedProjects.Name) -Session $session
        $reuseSessionStarted = $true
        [System.Environment]::SetEnvironmentVariable($reuseEnabledVariable, "true", "Process")
        [System.Environment]::SetEnvironmentVariable($reuseScopeVariable, $scope, "Process")
        [System.Environment]::SetEnvironmentVariable($reuseSessionVariable, $session, "Process")
    }
    else {
        foreach ($name in $managedEnvironmentVariables) {
            [System.Environment]::SetEnvironmentVariable($name, $null, "Process")
        }
    }

    Write-Host "Selected $($selectedProjects.Count) test project(s):"
    $selectedProjects | ForEach-Object { Write-Host "  - $($_.Name)" }

    if ($Mode -eq "Verify") {
        Invoke-NativeCommand -Command "dotnet" -Arguments @("format", $solutionPath, "style", "--no-restore", "--verify-no-changes", "--diagnostics", "IDE0005") -FailureDescription "Formatting verification failed"
        Invoke-NativeCommand -Command "dotnet" -Arguments @("build", $solutionPath, "--no-restore", "-c", $Configuration, "-m:$BuildWorkers") -FailureDescription "Solution build failed"
    }

    foreach ($testProject in $selectedProjects) {
        $testArguments = @("test", $testProject.Path, "--no-restore", "-c", $Configuration)
        if ($Mode -eq "Verify" -or $NoBuild) { $testArguments += "--no-build" }
        if (-not [string]::IsNullOrWhiteSpace($Filter)) { $testArguments += @("--filter", $Filter) }

        try {
            Invoke-NativeCommand -Command "dotnet" -Arguments $testArguments -FailureDescription "Tests failed for $($testProject.Name)"
            $results.Add([pscustomobject]@{ Project = $testProject.Name; Result = "Passed" })
        }
        catch {
            $results.Add([pscustomobject]@{ Project = $testProject.Name; Result = "Failed" })
            throw
        }
    }

    if ($ReuseContainers) {
        Set-ReuseState -StatePath $statePath -Status "clean" -Scope $scope -Projects @($selectedProjects.Name) -Session $session
        $reuseSessionSucceeded = $true
    }

    Write-Host "Local test summary:" -ForegroundColor Cyan
    $results | Format-Table -AutoSize
    Write-Host "Completed $($results.Count) project(s) successfully."
}
catch {
    if ($reuseSessionStarted -and -not $reuseSessionSucceeded -and $statePath -and $scope -and $session) {
        try {
            Set-ReuseState -StatePath $statePath -Status "dirty" -Scope $scope -Projects @($selectedProjects.Name) -Session $session
        }
        catch {
            Write-Warning "The failed reuse session could not update its dirty-state marker. Run Reset before reusing containers."
        }
    }

    if ($results.Count -gt 0) {
        Write-Host "Local test summary:" -ForegroundColor Cyan
        $results | Format-Table -AutoSize
    }

    throw
}
finally {
    if ($reuseLock) { $reuseLock.Dispose() }
    if ($fullSuiteLock) { $fullSuiteLock.Dispose() }
    foreach ($name in $managedEnvironmentVariables) {
        [System.Environment]::SetEnvironmentVariable($name, $originalEnvironment[$name], "Process")
    }
    Set-Location -LiteralPath $originalLocation
}
