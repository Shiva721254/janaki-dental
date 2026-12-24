param(
    [Parameter(Mandatory=$true)][string]$RepositoryRoot,
    [Parameter(Mandatory=$true)][string]$ServerCommit,
    [Parameter(Mandatory=$true)][string]$ClientCommit
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $RepositoryRoot).Path
function Read-CommitFile([string]$Commit,[string]$Path) {
    $result = & git -C $repo show "${Commit}:$Path"
    if ($LASTEXITCODE -ne 0) { throw "Unable to read $Path at $Commit" }
    return ($result -join "`n")
}
function Confirm-ExactCommit([string]$Commit) {
    if ($Commit -notmatch '^[a-f0-9]{40}$') { throw 'Supply a complete immutable commit SHA.' }
    & git -C $repo cat-file -e "${Commit}^{commit}"
    if ($LASTEXITCODE -ne 0) { throw "Commit not available locally: $Commit" }
}
Confirm-ExactCommit $ServerCommit
Confirm-ExactCommit $ClientCommit
$root = Join-Path ([System.IO.Path]::GetTempPath()) ("janaki-wp07-review-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path "$root/server", "$root/client" -Force | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot/Program.cs", "$PSScriptRoot/Review.csproj" -Destination $root
$files = & git -C $repo ls-tree -r --name-only $ServerCommit
if ($LASTEXITCODE -ne 0) { throw 'Cannot list server commit tree.' }
foreach ($path in ($files | Where-Object { $_ -like 'src/Janaki.Contracts/*.cs' })) {
    Read-CommitFile $ServerCommit $path | Set-Content -Encoding utf8 -LiteralPath (Join-Path "$root/server" ([IO.Path]::GetFileName($path)))
}
Read-CommitFile $ServerCommit 'src/Janaki.Clinic.Api/Application/SyncHttpRequestParser.cs' | Set-Content "$root/server/SyncHttpRequestParser.cs" -Encoding utf8
$auth = Read-CommitFile $ServerCommit 'src/Janaki.Clinic.Api/Controllers/AuthController.cs'
$dto = [regex]::Match($auth, 'public sealed record AuthMeResponse\([\s\S]*?\);').Value
if (!$dto) { throw 'Cannot locate exact AuthMeResponse record; update review harness.' }
"using Janaki.Contracts;`nnamespace Janaki.Clinic.Api.Controllers;`n$dto" | Set-Content "$root/server/AuthMeResponse.cs" -Encoding utf8
foreach ($file in @('ApiClinicUiServices.cs','ClinicApiTransport.cs','ClinicUiContracts.cs')) {
    Read-CommitFile $ClientCommit "src/Janaki.Clinic.UI/Services/$file" | Set-Content "$root/client/$file" -Encoding utf8
}
Read-CommitFile $ServerCommit 'tests/Janaki.Unit.Tests/Offline/receipt-wire-dotnet-fixture.json' | Set-Content "$root/wire-fixture.json" -Encoding utf8
Write-Output "Review workspace: $root"
Push-Location $root
try {
    $env:DOTNET_CLI_HOME = "$root/.dotnet-home"
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    dotnet run --configuration Release --property:NuGetAudit=false --property:RestoreIgnoreFailedSources=true
    $code = $LASTEXITCODE
} finally { Pop-Location }
exit $code
