[CmdletBinding()]
param(
    [string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $RepositoryRoot).Path
$violations = [System.Collections.Generic.List[string]]::new()

function Add-Violation {
    param([string]$Message)

    $violations.Add($Message)
}

$expectedProjects = @(
    'src/GSS.Api/GSS.Api.csproj',
    'src/GSS.Business/GSS.Business.csproj',
    'src/GSS.Core/GSS.Core.csproj',
    'src/GSS.Infrastructure/GSS.Infrastructure.csproj',
    'src/GSS.Util/GSS.Util.csproj',
    'tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj',
    'tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj',
    'tests/GSS.UnitTests/GSS.UnitTests.csproj'
)

$solutionPath = Join-Path $root 'GSS.slnx'
if (-not (Test-Path $solutionPath -PathType Leaf)) {
    Add-Violation 'Missing GSS.slnx.'
}
else {
    [xml]$solution = Get-Content $solutionPath -Raw
    $actualProjects = @(
        $solution.SelectNodes('//Project') |
            ForEach-Object { $_.GetAttribute('Path').Replace('\', '/') } |
            Sort-Object
    )
    $projectDifference = Compare-Object ($expectedProjects | Sort-Object) $actualProjects
    if ($projectDifference) {
        Add-Violation "GSS.slnx project inventory differs: $($projectDifference | Out-String)"
    }
}

$trackedFiles = @(& git -C $root ls-files)
if ($LASTEXITCODE -ne 0) {
    Add-Violation 'Unable to inspect tracked files with git ls-files.'
}

$generatedPathPattern = '(^|/)(bin|obj|TestResults)(/|$)|(^|/)\.DS_Store$'
foreach ($path in $trackedFiles | Where-Object { $_ -match $generatedPathPattern }) {
    Add-Violation "Generated or machine-local artifact is tracked: $path"
}

$repositoryFiles = @(
    Get-ChildItem -Path $root -Recurse -File -Force |
        ForEach-Object { [System.IO.Path]::GetRelativePath($root, $_.FullName).Replace('\', '/') } |
        Where-Object {
            $_ -notmatch '(^|/)(\.git|\.superpowers|\.worktrees)(/|$)' -and
            $_ -notmatch $generatedPathPattern
        }
)

foreach ($path in $repositoryFiles | Where-Object { $_ -match '(?i)webshop' }) {
    Add-Violation "Source-template name remains in a repository path: $path"
}

$commercePathPattern = '(?i)(^|/)(Create|Update|I)?(Address|Article|Color|Customer|Label|Order|OrderPosition|Product|Size|Stock)(Controller|Dto|Repository|Service|Validator|Tests?)?\.(cs|sql)$'
foreach ($path in $repositoryFiles | Where-Object { $_ -match '^(src|tests)/' -and $_ -match $commercePathPattern }) {
    Add-Violation "Commerce artifact remains in a production/test path: $path"
}

# The one generic infrastructure script the scaffold ships (Idempotency-Key storage); any other is a feature artifact.
$allowedSqlArtifacts = @(
    'src/GSS.Infrastructure/DbUp/Migrations/20261119-140000-GSS-001-Idempotency-Key.sql',
    # Production survey schema copy.
    'src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql',
    'src/GSS.Infrastructure/DbUp/Migrations/20261121-100100-GSS-003-Survey-View-Functions.sql',
    'src/GSS.Infrastructure/DbUp/Migrations/20261121-100200-GSS-004-Survey-Procedures.sql',
    # Survey reference-data seeds, one per environment.
    'src/GSS.Infrastructure/DbUp/Seeds/Development/20261121-110000-GSS-005-Survey-Reference-Data.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/QA/20261121-110000-GSS-005-Survey-Reference-Data.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/UAT/20261121-110000-GSS-005-Survey-Reference-Data.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/Production/20261121-110000-GSS-005-Survey-Reference-Data.sql',
    # Survey question layout column.
    'src/GSS.Infrastructure/DbUp/Migrations/20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql',
    # Survey schedule, owner and coverage indexes.
    'src/GSS.Infrastructure/DbUp/Migrations/20261126-150000-GSS-007-Survey-Report-Step-Indexes.sql',
    # Survey assignment indexes.
    'src/GSS.Infrastructure/DbUp/Migrations/20261126-180000-GSS-008-Survey-Assignment-Indexes.sql',
    # Field rule on/off column.
    'src/GSS.Infrastructure/DbUp/Migrations/20261128-100000-GSS-009-SurveyFieldRule-IsActive.sql',
    # Survey layout column: one section at a time.
    'src/GSS.Infrastructure/DbUp/Migrations/20261128-140000-GSS-010-Survey-ShowSectionsAsSteps.sql',
    # Survey design: themes and each survey's design.
    'src/GSS.Infrastructure/DbUp/Migrations/20261128-180000-GSS-011-Survey-Design.sql',
    # Survey design images, and one theme name per department.
    'src/GSS.Infrastructure/DbUp/Migrations/20261129-090000-GSS-012-Design-Assets.sql',
    # Survey design history: one row per Design step save.
    'src/GSS.Infrastructure/DbUp/Migrations/20261130-090000-GSS-013-Survey-Design-Versions.sql',
    # Legacy survey entry: survey launches and the completion outbox.
    'src/GSS.Infrastructure/DbUp/Migrations/20261130-120000-GSS-014-Survey-Launch-And-Completion-Outbox.sql',
    # Survey layout column: each question's text beside its answer.
    'src/GSS.Infrastructure/DbUp/Migrations/20261206-140000-GSS-015-Survey-ShowQuestionsSideBySide.sql',
    # Options of a question's type (decimal places, currency, consent terms).
    'src/GSS.Infrastructure/DbUp/Migrations/20261206-150000-GSS-016-Question-Settings.sql',
    # Report text of Signature answers.
    'src/GSS.Infrastructure/DbUp/Migrations/20261206-150100-GSS-017-Report-Values-For-New-Question-Types.sql',
    # The formatted question types, in every environment.
    'src/GSS.Infrastructure/DbUp/Seeds/Development/20261206-150200-GSS-018-Question-Types.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/QA/20261206-150200-GSS-018-Question-Types.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/UAT/20261206-150200-GSS-018-Question-Types.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/Production/20261206-150200-GSS-018-Question-Types.sql',
    # The Ranking question type: report counts by its name, and its type row in every environment.
    'src/GSS.Infrastructure/DbUp/Migrations/20261207-100000-GSS-019-Ranking-Question-Type.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/Development/20261207-100100-GSS-020-Ranking-Question-Type.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/QA/20261207-100100-GSS-020-Ranking-Question-Type.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/UAT/20261207-100100-GSS-020-Ranking-Question-Type.sql',
    'src/GSS.Infrastructure/DbUp/Seeds/Production/20261207-100100-GSS-020-Ranking-Question-Type.sql',
    # Field rule branches: show or hide a section, go to a section, end the survey.
    'src/GSS.Infrastructure/DbUp/Migrations/20261207-120000-GSS-021-SurveyFieldRule-Branches.sql',
    # Field rule effects: require, enable, disable or set the answer of a question.
    'src/GSS.Infrastructure/DbUp/Migrations/20261207-140000-GSS-022-SurveyFieldRule-Effects.sql',
    # Survey response exports prepared in the background.
    'src/GSS.Infrastructure/DbUp/Migrations/20261208-100000-GSS-023-Survey-Response-Export.sql',
    # Survey share links: public and signed-in links to a survey.
    'src/GSS.Infrastructure/DbUp/Migrations/20261211-100000-GSS-024-Survey-Share-Links.sql',
    # The share link index on dbo.SurveyResponse, built online and resumable.
    'src/GSS.Infrastructure/DbUp/Migrations/20261211-110000-GSS-025-SurveyResponse-ShareLink-Index-NoTransaction.sql'
)
$sqlArtifacts = $trackedFiles | Where-Object {
    $_ -match '^src/GSS\.Infrastructure/DbUp/(Migrations|Seeds)/.+\.sql$' -and $_ -notin $allowedSqlArtifacts
}
foreach ($path in $sqlArtifacts) {
    Add-Violation "Scaffold must start without committed migrations or seeds: $path"
}

$credentialFields = @(
    @{ Section = 'MisService'; Name = 'AuthAppId' },
    @{ Section = 'MisService'; Name = 'AuthAppSecret' },
    @{ Section = 'AsmService'; Name = 'AuthAppId' },
    @{ Section = 'AsmService'; Name = 'AuthAppSecret' }
)
$historyRevisions = @(& git -C $root rev-list --all)
foreach ($revision in $historyRevisions) {
    $settingsJson = & git -C $root show "${revision}:src/GSS.Api/appsettings.json" 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $settingsJson) {
        continue
    }

    try {
        $settings = $settingsJson | ConvertFrom-Json
    }
    catch {
        Add-Violation "Unable to parse src/GSS.Api/appsettings.json from reachable commit $revision."
        continue
    }

    foreach ($field in $credentialFields) {
        $value = $settings.($field.Section).Headers.($field.Name)
        if (-not [string]::IsNullOrWhiteSpace($value) -and $value -ne 'set-via-environment') {
            Add-Violation "Non-placeholder $($field.Section):Headers:$($field.Name) is reachable in commit $revision."
        }
    }
}

$textExtensions = @(
    '.cs', '.csproj', '.config', '.example', '.json', '.md', '.props', '.ps1',
    '.runsettings', '.slnx', '.sql', '.xml', '.yaml', '.yml'
)
$commerceIdentifierPattern = '(?i)\b(Create|Update|I)?(Address|Article|Color|Customer|Label|Order|OrderPosition|Product|Size|Stock)(Controller|Dto|Repository|Service|Validator|MappingConfig|ApiIntegrationTests|RepositoryTests|ServiceTests|ControllerTests)\b|\b(product catalog|customer management|order processing|shopping cart|web shop)\b|\[Description\("(CUST|PROD|ORD|ADDR|ART|STOCK|SIZE|COLOR|LABEL)"\)\]'

foreach ($relativePath in $repositoryFiles) {
    if ($relativePath -like 'docs/superpowers/*' -or $relativePath -eq 'scripts/verify-scaffold.ps1') {
        continue
    }

    $extension = [System.IO.Path]::GetExtension($relativePath)
    if ($textExtensions -notcontains $extension -and $extension -ne '') {
        continue
    }

    $path = Join-Path $root $relativePath
    if (-not (Test-Path $path -PathType Leaf)) {
        continue
    }

    $matches = Select-String -Path $path -Pattern '(?i)webshop' -AllMatches
    foreach ($match in $matches) {
        Add-Violation "Source-template name remains in ${relativePath}:$($match.LineNumber)"
    }

    if ($relativePath -match '^(src|tests|\.docs)/' -or $relativePath -in @('README.md', 'CLAUDE.md')) {
        $commerceMatches = Select-String -Path $path -Pattern $commerceIdentifierPattern -AllMatches
        foreach ($match in $commerceMatches) {
            Add-Violation "Commerce-specific identifier remains in ${relativePath}:$($match.LineNumber)"
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Error ("GSS scaffold verification failed with {0} violation(s):`n- {1}" -f $violations.Count, ($violations -join "`n- "))
    exit 1
}

Write-Host 'GSS scaffold verification passed.'
