# Generate a backend project

Start from a fresh standalone clone before adding local settings. Avoid generating from a linked Git worktree. Its .git pointer is a file and can be copied into the output, linking Git operations back to the source checkout. Generation copies files from the working tree. Git ignore rules alone do not exclude private files. Choose an output directory outside the template.

Install the template from the repository root:

```powershell
dotnet new install .
```

Create a new solution:

```powershell
dotnet new backend-template --organizationAbbreviation CN --clientName Acme --clientProjectName Ordering -o ../CN.Acme.Ordering
```

This creates a fresh project tree without the template repository's `.git` history.

The generated root name becomes `{OrganizationAbbreviation}.{ClientName}.{ClientProjectName}` and is applied to the solution, projects, folders, and namespaces. The organization abbreviation is intended for short forms such as `CN` and should be at most 3 characters.

If you want an interactive prompt instead of typing the parameters yourself, run:

```powershell
.\scripts\New-BackendProject.ps1
```

The script prompts for organization abbreviation, client name, and client project name, then installs the local template and creates the solution for you. If you leave organization blank, it defaults to `CN`.
When `git` is available on `PATH`, the script also initializes a new repository in the generated project directory.

There is also a bash version:

```bash
bash scripts/New-BackendProject.sh
```

It supports the same inputs and generated naming convention.
When `git` is available on `PATH`, it also initializes a new repository in the generated project directory.

## Parameters and output

The organization abbreviation defaults to CN in the helper scripts and is limited to three characters. Provide client and project segments without dots. The scripts accept explicit output paths.

```powershell
.\scripts\New-BackendProject.ps1 -OrganizationAbbreviation CN -ClientName Acme -ClientProjectName Ordering -OutputDirectory ../CN.Acme.Ordering
```

```bash
bash scripts/New-BackendProject.sh --organization-abbreviation CN --client-name Acme --client-project-name Ordering --output-directory ../CN.Acme.Ordering
```

Use one generation method. The generated tree includes the README, guides and test runner. The generator scripts, template metadata and template Git workflow script remain in the source repository. In the new folder, follow [local setup](local-development.md) with your own package access. Verify project names, telemetry service names and deployment ownership before publishing.

[Documentation index](../README.md#documentation)
