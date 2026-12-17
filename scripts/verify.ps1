$ErrorActionPreference = 'Stop'
if (-not $env:RESEARCHDESK_TEST_CONNECTION) { throw 'Set RESEARCHDESK_TEST_CONNECTION to a dedicated PostgreSQL database ending in _tests.' }
$taskRoot = Split-Path -Parent $PSScriptRoot
dotnet test (Join-Path $taskRoot 'backend.tests/ResearchDesk.Tests.csproj') --nologo
if ($LASTEXITCODE -ne 0) { throw 'Backend integration tests failed.' }
Push-Location (Join-Path $taskRoot 'frontend')
try {
    npm.cmd test
    if ($LASTEXITCODE -ne 0) { throw 'Frontend tests failed.' }
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
    npm.cmd exec playwright test
    if ($LASTEXITCODE -ne 0) { throw 'Browser tests failed; start the app on port 5189 first.' }
} finally { Pop-Location }
