# Execute only the production preference function against disposable files.
$ErrorActionPreference='Stop'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot '..\desktop\controller\launcher.ps1'),[ref]$tokens,[ref]$errors)
$definition=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Save-RoutineLaunchPreference'},$true)
. ([scriptblock]::Create($definition.Extent.Text))
$fixture=Join-Path ([IO.Path]::GetTempPath()) ('Routine-preferences-test-'+[Guid]::NewGuid().ToString('N'))
$runtime=Join-Path $fixture '.runtime'
try {
    $file=Join-Path $runtime 'launcher-preferences.json'
    $script:launchMode='desktop'
    Save-RoutineLaunchPreference
    if((Get-Content -LiteralPath $file -Raw|ConvertFrom-Json).mode -ne 'desktop'){throw 'Initial choice was not persisted'}
    # Deliberately non-canonical whitespace proves that identical choices did not
    # rewrite the file, without relying on filesystem timestamp resolution.
    $unchanged=' { "mode" : "desktop" } '
    [IO.File]::WriteAllText($file,$unchanged)
    1..20|ForEach-Object { Save-RoutineLaunchPreference }
    if([IO.File]::ReadAllText($file) -cne $unchanged){throw 'Repeated choice rewrote preferences'}
    $script:launchMode='phone'
    Save-RoutineLaunchPreference
    if((Get-Content -LiteralPath $file -Raw|ConvertFrom-Json).mode -ne 'phone'){throw 'Changed choice was not persisted'}
    [IO.File]::WriteAllText($file,'invalid fixture')
    Save-RoutineLaunchPreference
    if((Get-Content -LiteralPath $file -Raw|ConvertFrom-Json).mode -ne 'phone'){throw 'Invalid preferences were not recovered'}
    'PASS: launch preferences write only for a new/changed choice or invalid recovery.'
} finally {
    $resolved=[IO.Path]::GetFullPath($fixture)
    $tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if([IO.Path]::GetDirectoryName($resolved) -eq $tempRoot -and [IO.Path]::GetFileName($resolved) -match '^Routine-preferences-test-[a-f0-9]{32}$' -and (Test-Path -LiteralPath $resolved)) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
