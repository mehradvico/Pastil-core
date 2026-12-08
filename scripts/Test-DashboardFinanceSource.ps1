$ErrorActionPreference = 'Stop'
$taskBackendRoot = Split-Path -Parent $PSScriptRoot
# Parse source only. No compilation, emit, restore, project evaluation, server or database access.
# PowerShell may already load Roslyn for its own Add-Type command; reuse that version.
if (-not ('Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree' -as [type])) {
    $taskSdkRoot = Join-Path ${env:ProgramFiles} 'dotnet/sdk'
    $taskSdk = Get-ChildItem -LiteralPath $taskSdkRoot -Directory |
        Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll') } |
        Sort-Object { [version]($_.Name -replace '-.*$', '') } -Descending | Select-Object -First 1
    if (-not $taskSdk) { throw 'Roslyn syntax parser is not installed.' }
    [void][System.Reflection.Assembly]::LoadFrom((Join-Path $taskSdk.FullName 'Roslyn/bincore/Microsoft.CodeAnalysis.dll'))
    [void][System.Reflection.Assembly]::LoadFrom((Join-Path $taskSdk.FullName 'Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll'))
}
$taskFiles = @(
    'Application/Services/FinanceSrvs/FinanceReportSrv/CompletedRevenueQueries.cs'
    'Application/Services/FinanceSrvs/FinanceReportSrv/FinanceCompletedRevenueService.cs'
    'Application.Tests/CompletedRevenueQueriesTests.cs'
    'Api/Areas/Admin/Controllers/Finance/FinanceReportController.cs'
    'Api/Areas/Admin/Controllers/Orders/ProductOrderController.cs'
    'Api/Areas/Admin/Controllers/Reporting/DashboardController.cs'
    'Application/Common/Dto/Result/DashboardDto.cs'
    'Utility/Reflection/AdminPermissionCatalog.cs'
    'Application/Configures/ConfigureServices.cs'
    'Api/Program.cs'
    'Api/Areas/Admin/Controllers/Providers/ProviderOnboardingController.cs'
    'Api/Areas/EndUser/Controllers/Providers/ProviderOnboardingController.cs'
    'Api/BackgroundJobs/Notifications/ProviderOnboardingNoticeJob.cs'
    'Application/Services/Setting/NoticeSrv/ProviderOnboardingAdminNotice.cs'
    'Application/Services/Setting/NoticeSrv/NoticeNavigationResolver.cs'
)
$taskSyntaxErrors = @(foreach ($taskFile in $taskFiles) {
    $taskPath = Join-Path $taskBackendRoot $taskFile
    $taskSource = [System.IO.File]::ReadAllText($taskPath)
    $taskTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        $taskSource, [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default,
        $taskPath, [System.Text.Encoding]::UTF8, [System.Threading.CancellationToken]::None)
    $taskTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' } |
        ForEach-Object { $_.ToString() }
})
if ($taskSyntaxErrors.Count) { throw ($taskSyntaxErrors -join [Environment]::NewLine) }
Write-Output "PASS: Roslyn syntax parsed $($taskFiles.Count) scoped C# source files; no compilation."

# Same catalog-coverage check as AdminPermissionCatalogCoverageTests, without building the test project.
$taskCatalog = [System.IO.File]::ReadAllText((Join-Path $taskBackendRoot 'Utility/Reflection/AdminPermissionCatalog.cs'))
$taskCatalogNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
[regex]::Matches($taskCatalog, '"(?<name>[A-Za-z0-9_]+)"') | ForEach-Object { [void]$taskCatalogNames.Add($_.Groups['name'].Value) }
$taskExcluded = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$taskProject = [System.IO.File]::ReadAllText((Join-Path $taskBackendRoot 'Api/Api.csproj'))
[regex]::Matches($taskProject, '<Compile Remove="(?<path>[^"]+)"') | ForEach-Object {
    [void]$taskExcluded.Add([System.IO.Path]::GetFullPath((Join-Path (Join-Path $taskBackendRoot 'Api') $_.Groups['path'].Value)))
}
$taskMissing = @(Get-ChildItem -LiteralPath (Join-Path $taskBackendRoot 'Api/Areas/Admin/Controllers') -Filter '*Controller.cs' -Recurse |
    Where-Object { -not $taskExcluded.Contains($_.FullName) } | ForEach-Object {
        [regex]::Matches([System.IO.File]::ReadAllText($_.FullName), 'public\s+(?:sealed\s+)?class\s+(?<name>\w+)Controller\b') |
            ForEach-Object { if (-not $taskCatalogNames.Contains($_.Groups['name'].Value)) { $_.Groups['name'].Value } }
    })
if ($taskMissing.Count) { throw ('Missing admin permission catalog entries: ' + ($taskMissing -join ', ')) }
Write-Output 'PASS: admin controller permission catalog coverage, including Dashboard.'
