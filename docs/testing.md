# Testing

[Unit projects](../tests/unit) mirror Application, Consumer, DatabaseMigrator, Domain, Infrastructure, Jobs and WebAPI. Use xUnit, NSubstitute and Shouldly. Put a scenario in its feature folder and name the class `When_Action_WithCondition_Should`. Put the expected result in the test name.

[Integration projects](../tests/integration) cover WebAPI requests, Consumer deliveries, Jobs iterations, migration exit codes and collector sampling. Start Docker with Linux containers. Fixtures provision disposable Testcontainers dependencies. No local application stack is required. Keep shared setup in the fixture. Each test seeds prerequisites in InitializeAsync and removes its own records and resets doubles in DisposeAsync. Do not reuse containers across runs.

## Local commands

Run from the root in PowerShell with package access configured. Pick one targeted command at a time.

```powershell
.\scripts\test-local.ps1 -Mode Unit
.\scripts\test-local.ps1 -Mode Project -Project Application.UnitTests -Filter "FullyQualifiedName~Payments"
.\scripts\test-local.ps1 -Mode Project -Project Jobs.IntegrationTests
.\scripts\test-local.ps1 -Mode Integration
```

Before delivery run the full check.

```powershell
.\scripts\test-local.ps1 -Mode Verify
```

[The runner](../scripts/test-local.ps1) checks formatting, builds with two MSBuild workers by default and invokes dotnet test one project at a time. Integration classes sharing an xUnit collection use the same fixture serially. Avoid overlapping runs. Use `-DryRun` to inspect the plan or `-BuildWorkers 1` for limited memory. A missing Docker daemon is a failure. Migration scenarios can take several minutes because they launch the migrator repeatedly.

[Documentation index](../README.md#documentation)
